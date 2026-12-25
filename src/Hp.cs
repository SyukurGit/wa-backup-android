using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace WaBackup
{
    /// <summary>Masalah yang pesannya layak dibaca pemilik HP apa adanya.</summary>
    class Gangguan : Exception
    {
        public Gangguan(string pesan) : base(pesan) { }
    }

    enum Sambungan { Mencari, TidakAda, BelumDiizinkan, Bermasalah, LebihDariSatu, Siap }

    enum Masuk { TidakTahu, Belum, Sudah }

    class FileHp
    {
        public string Jalur;   // relatif terhadap folder WhatsApp, pemisah '/'
        public long Ukuran;
        public long Waktu;     // detik unix

        public string Folder { get { int i = Jalur.LastIndexOf('/'); return i < 0 ? "" : Jalur.Substring(0, i); } }
        public string Nama { get { return Jalur.Substring(Jalur.LastIndexOf('/') + 1); } }
    }

    class Keluaran
    {
        public int Kode;
        public string Isi;
        public string Galat;
    }

    class InfoHp
    {
        public string Id = "";   // sidik nomor seri; nomor serinya sendiri tidak pernah disimpan
        public string Nama = "HP", Android = "?", Sistem = "", VersiWa = "", NyalaSejak = "";
        public int Baterai = -1;
        public int AkunWa; // akun yang tercatat di Android; 0 = pasti belum login, -1 = tidak terbaca. Angka lebih dari 0 bisa sisa login lama karena tidak ikut hilang saat Hapus data
        public long RuangKosong;
        public bool WaTerpasang, FolderAda, BackupAda;
    }

    /// <summary>Menjalankan adb.exe. Semua perintah ke HP lewat sini.</summary>
    static class Adb
    {
        const string Alamat = "https://dl.google.com/android/repository/platform-tools-latest-windows.zip";
        public const string Aturan = "https://developer.android.com/studio/releases/platform-tools";
        static readonly string[] IsiPaket = { "adb.exe", "AdbWinApi.dll", "AdbWinUsbApi.dll", "NOTICE.txt" };

        public static readonly string Exe = Path.Combine(Setelan.FolderKerja, "adb", "adb.exe");
        static bool serverKami;
        static volatile bool selesai;

        public static bool Ada { get { return File.Exists(Exe); } }

        /// <summary>Mengambil adb langsung dari Google, karena paketnya tidak boleh dibagikan ulang bersama app. Folder adb baru dibuat setelah semuanya lengkap.</summary>
        public static void Unduh(Action<double> lapor, CancellationToken batal)
        {
            string zip = Path.Combine(Setelan.FolderKerja, "adb.zip"), baru = Path.Combine(Setelan.FolderKerja, "adb.baru"), tujuan = Path.GetDirectoryName(Exe);
            Directory.CreateDirectory(Setelan.FolderKerja);
            try
            {
                var minta = (HttpWebRequest)WebRequest.Create(Alamat);
                minta.Timeout = minta.ReadWriteTimeout = 30000;
                using (batal.Register(minta.Abort))
                using (var jawab = minta.GetResponse())
                using (var masuk = jawab.GetResponseStream())
                using (var keluar = File.Create(zip))
                {
                    long total = jawab.ContentLength, sudah = 0;
                    var b = new byte[1 << 16];
                    for (int n; (n = masuk.Read(b, 0, b.Length)) > 0; )
                    {
                        keluar.Write(b, 0, n);
                        sudah += n;
                        if (total > 0) lapor((double)sudah / total);
                    }
                    if (total > 0 && sudah != total) throw new IOException("unduhan terpotong, " + sudah + " dari " + total);
                }
                if (Directory.Exists(baru)) Directory.Delete(baru, true);
                Directory.CreateDirectory(baru);
                using (var f = File.OpenRead(zip))
                using (var arsip = new ZipArchive(f))
                    foreach (var nama in IsiPaket)
                    {
                        var e = arsip.GetEntry("platform-tools/" + nama);
                        if (e == null) throw new InvalidDataException("tidak ada " + nama);
                        using (var dari = e.Open())
                        using (var ke = File.Create(Path.Combine(baru, nama))) dari.CopyTo(ke);
                    }
                if (Directory.Exists(tujuan)) Directory.Delete(tujuan, true);
                Directory.Move(baru, tujuan);
            }
            catch (Exception e)
            {
                batal.ThrowIfCancellationRequested();
                if (!(e is WebException || e is IOException || e is InvalidDataException)) throw;
                Log.Tulis("Unduh adb gagal: " + e.Message);
                throw new Gangguan("Unduhan adb gagal. Cek sambungan internet dan ruang kosong di laptop, lalu ulangi.");
            }
            finally { File.Delete(zip); }
        }

        public static void NyalakanServer()
        {
            if (!Ada) throw new Gangguan("adb belum diunduh. Buka app ini seperti biasa dan ikuti persiapannya sekali.");
            if (selesai) return;
            if (Process.GetProcessesByName("adb").Length == 0) serverKami = true;
            // Output sengaja tidak dialihkan: proses server mewarisi pipa dan pembacaan tidak akan pernah selesai.
            using (var p = Process.Start(new ProcessStartInfo(Exe, "start-server") { UseShellExecute = false, CreateNoWindow = true }))
                p.WaitForExit(20000);
        }

        /// <summary>
        /// Dipanggil saat app ditutup. Server adb yang dinyalakan app ini tidak boleh tertinggal: ia mengunci folder adb sehingga tidak bisa dihapus uninstaller,
        /// dan menahan pipa output sehingga program yang memanggil app ini lewat baris perintah menunggu tanpa akhir.
        /// </summary>
        public static void HentikanServer()
        {
            selesai = true;
            if (!serverKami) return;
            using (var p = Process.Start(new ProcessStartInfo(Exe, "kill-server") { UseShellExecute = false, CreateNoWindow = true }))
                p.WaitForExit(5000);
        }

        public static Keluaran Jalankan(IEnumerable<string> argumen, int batasDetik, CancellationToken batal)
        {
            batal.ThrowIfCancellationRequested();
            var isi = new StringBuilder();
            var galat = new StringBuilder();
            using (var p = new Process())
            {
                p.StartInfo = new ProcessStartInfo(Exe, string.Join(" ", argumen.Select(Kutip)))
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                p.OutputDataReceived += (s, e) => { if (e.Data != null) isi.Append(e.Data).Append('\n'); };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) galat.Append(e.Data).Append('\n'); };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                using (batal.Register(() => Matikan(p)))
                {
                    if (!p.WaitForExit(batasDetik * 1000))
                    {
                        Matikan(p);
                        throw new Gangguan("HP terlalu lama tidak menjawab. Coba cabut lalu colok lagi kabelnya.");
                    }
                    p.WaitForExit(); // menunggu sisa output terbaca
                }
                batal.ThrowIfCancellationRequested();
                return new Keluaran { Kode = p.ExitCode, Isi = isi.ToString(), Galat = galat.ToString() };
            }
        }

        static void Matikan(Process p)
        {
            try { p.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        // Aturan kutip baris perintah Windows (CommandLineToArgvW).
        static string Kutip(string a)
        {
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '\n', '"' }) < 0) return a;
            var b = new StringBuilder("\"");
            int garis = 0;
            foreach (char c in a)
            {
                if (c == '\\') { garis++; continue; }
                b.Append('\\', c == '"' ? garis * 2 + 1 : garis);
                garis = 0;
                b.Append(c);
            }
            return b.Append('\\', garis * 2).Append('"').ToString();
        }
    }

    /// <summary>Memberi kabar begitu HP dicolok atau dicabut, tanpa bertanya berulang-ulang.</summary>
    class Pemantau
    {
        readonly Action<Sambungan, string> kabari;
        readonly string hanya;

        /// <param name="hanya">Nomor seri khusus untuk pengujian; null berarti HP lewat kabel.</param>
        public Pemantau(string hanya, Action<Sambungan, string> kabari)
        {
            this.hanya = hanya;
            this.kabari = kabari;
            new Thread(Jalan) { IsBackground = true, Name = "pemantau-hp" }.Start();
        }

        void Jalan()
        {
            int gagal = 0;
            while (true)
            {
                try
                {
                    using (var soket = new TcpClient())
                    {
                        soket.Connect("127.0.0.1", 5037);
                        var s = soket.GetStream();
                        var minta = Encoding.ASCII.GetBytes("0012host:track-devices");
                        s.Write(minta, 0, minta.Length);
                        if (Baca(s, 4) != "OKAY") throw new IOException("server adb menolak");
                        while (true)
                        {
                            string id;
                            var keadaan = Terjemahkan(Baca(s, Convert.ToInt32(Baca(s, 4), 16)), hanya, out id);
                            gagal = 0;
                            kabari(keadaan, id);
                        }
                    }
                }
                catch (Exception e)
                {
                    if (!(e is SocketException || e is IOException || e is FormatException)) Log.Tulis("Pemantau: " + e);
                    if (++gagal > 2) kabari(Sambungan.Bermasalah, null);
                    try { Adb.NyalakanServer(); }
                    catch (Gangguan g) { Log.Tulis(g.Message); }
                    Thread.Sleep(1500);
                }
            }
        }

        static string Baca(Stream s, int n)
        {
            var b = new byte[n];
            for (int i = 0; i < n; )
            {
                int k = s.Read(b, i, n - i);
                if (k == 0) throw new IOException("server adb berhenti");
                i += k;
            }
            return Encoding.UTF8.GetString(b);
        }

        public static Sambungan Terjemahkan(string daftar, string hanya, out string id)
        {
            id = null;
            var hp = daftar.Split('\n')
                .Select(x => x.Trim().Split('\t'))
                .Where(x => x.Length == 2 && (hanya != null ? x[0] == hanya : !x[0].StartsWith("127.") && !x[0].StartsWith("emulator-")))
                .ToList();
            if (hp.Count == 0) return Sambungan.TidakAda;
            if (hp.Count > 1) return Sambungan.LebihDariSatu;
            switch (hp[0][1])
            {
                case "device": id = hp[0][0]; return Sambungan.Siap;
                case "unauthorized":
                case "authorizing": return Sambungan.BelumDiizinkan;
                default: return Sambungan.Bermasalah;
            }
        }
    }

    /// <summary>Satu HP yang tersambung. Tidak ada fungsi yang menghapus apa pun di HP.</summary>
    class Hp
    {
        public const string Paket = "com.whatsapp";
        public const string FolderAsli = "/storage/emulated/0/Android/media/com.whatsapp/WhatsApp";

        readonly string id;
        public readonly string Folder;

        public Hp(string id, string folder)
        {
            this.id = id;
            Folder = folder;
        }

        public static string Petik(string s) { return "'" + s.Replace("'", "'\\''") + "'"; }

        public Keluaran Perintah(IEnumerable<string> argumen, int batasDetik, CancellationToken batal)
        {
            return Adb.Jalankan(new[] { "-s", id }.Concat(argumen), batasDetik, batal);
        }

        public Keluaran Shell(string perintah, int batasDetik, CancellationToken batal)
        {
            return Perintah(new[] { "shell", perintah }, batasDetik, batal);
        }

        public bool Tersambung(CancellationToken batal)
        {
            return Perintah(new[] { "get-state" }, 20, batal).Isi.Trim() == "device";
        }

        /// <summary>Menunggu HP kembali kalau kabel sempat lepas.</summary>
        public void TungguTersambung(int detik, CancellationToken batal)
        {
            var jam = Stopwatch.StartNew();
            while (!Tersambung(batal))
            {
                if (jam.Elapsed.TotalSeconds > detik)
                    throw new Gangguan("HP terputus dan tidak tersambung lagi. Colok ulang kabelnya lalu mulai lagi; yang sudah tersalin tidak diulang.");
                batal.WaitHandle.WaitOne(1500);
                batal.ThrowIfCancellationRequested();
            }
        }

        public InfoHp Info(CancellationToken batal)
        {
            var k = Shell(
                "echo seri=$(getprop ro.serialno); echo aid=$(settings get secure android_id 2>/dev/null); echo nama=$(getprop ro.product.marketname); echo kode=$(getprop ro.product.brand) $(getprop ro.product.model); " +
                "echo android=$(getprop ro.build.version.release); echo sistem=$(getprop ro.mi.os.version.name); " +
                "echo baterai=$(dumpsys battery | grep -m1 ' level:'); echo nyala=$(uptime -s 2>/dev/null); " +
                "echo ruang=$(df -k /storage/emulated/0 | tail -n 1); " +
                "echo wa=$(dumpsys package " + Paket + " | grep -m1 versionName); " +
                "echo pasang=$(pm list packages --user 0 " + Paket + " | grep -x package:" + Paket + "); " +
                "[ -d " + Petik(Folder) + " ] && echo folder=1; " +
                "echo backup=$(ls " + Petik(Gabung("Databases")) + " 2>/dev/null | grep -c '^msgstore'); " +
                // Hanya jumlahnya: nama akun WhatsApp adalah nomor telepon.
                "echo akun=$(dumpsys account | sed -n '/UserInfo{0:/,/UserInfo{[1-9]/p' | grep -c 'type=" + Paket + "}'); echo akunada=$(dumpsys account | grep -c 'UserInfo{0:')",
                40, batal);
            var d = new Dictionary<string, string>();
            foreach (var baris in k.Isi.Split('\n'))
            {
                int i = baris.IndexOf('=');
                if (i > 0) d[baris.Substring(0, i)] = baris.Substring(i + 1).Trim();
            }
            if (!d.ContainsKey("android")) throw new Gangguan("HP tersambung tapi tidak mau menjawab. Buka kunci layar HP, lalu cabut dan colok lagi kabelnya.");
            var ruang = Ambil(d, "ruang").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var wa = Ambil(d, "wa");
            string seri = Ambil(d, "seri").Length > 0 ? Ambil(d, "seri") : id;
            // Sebagian HP murah memakai nomor seri contoh yang sama semua. Tanpa pembeda lain, dua HP akan dianggap satu dan backup-nya tercampur.
            if (SeriUmum.IsMatch(seri)) seri += "|" + Ambil(d, "kode") + "|" + Ambil(d, "aid");
            return new InfoHp
            {
                Id = Sidik(seri),
                Nama = Ambil(d, "nama").Length > 0 ? Ambil(d, "nama") : Ambil(d, "kode"),
                Android = Ambil(d, "android"),
                Sistem = Ambil(d, "sistem"),
                Baterai = (int)Angka(Ambil(d, "baterai").Replace("level:", ""), -1),
                NyalaSejak = Ambil(d, "nyala"),
                RuangKosong = ruang.Length >= 4 ? Angka(ruang[3], 0) * 1024 : 0,
                VersiWa = wa.Substring(wa.IndexOf('=') + 1),
                WaTerpasang = Ambil(d, "pasang").Length > 0,
                FolderAda = d.ContainsKey("folder"),
                BackupAda = Angka(Ambil(d, "backup"), 0) > 0,
                AkunWa = Angka(Ambil(d, "akunada"), 0) > 0 ? (int)Angka(Ambil(d, "akun"), -1) : -1
            };
        }

        static readonly Regex SeriUmum = new Regex(@"^(.{0,5}|0?12345678.*|(.)\2*|unknown|default)$", RegexOptions.IgnoreCase);

        static string Sidik(string seri)
        {
            using (var h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes("wa-backup:" + seri)), 0, 8).Replace("-", "").ToLowerInvariant();
        }

        static string Ambil(Dictionary<string, string> d, string kunci)
        {
            string v;
            return d.TryGetValue(kunci, out v) ? v : "";
        }

        static long Angka(string s, long cadangan)
        {
            long v;
            return long.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : cadangan;
        }

        public List<FileHp> DaftarFile(CancellationToken batal)
        {
            for (int coba = 1; ; coba++)
            {
                // Baris penutupnya membuktikan daftar ini utuh: di Android lama, perintah yang terputus di tengah tetap dilaporkan berhasil.
                var k = Shell("if cd " + Petik(Folder) + " 2>/dev/null; then find . -type f -exec stat -c '%s|%Y|%n' {} + 2>/dev/null; echo 'selesai|'$?; else echo 'kosong|'; fi", 300, batal);
                var baris = k.Isi.TrimEnd('\r', '\n').Split('\n').Select(x => x.TrimEnd('\r')).ToList();
                string penutup = baris[baris.Count - 1];
                if (penutup == "kosong|") return new List<FileHp>();
                if (k.Kode != 0 || !penutup.StartsWith("selesai|")) throw new Gangguan("Daftar file di HP tidak terbaca utuh. Buka kunci layar HP, pastikan kabelnya tidak goyang, lalu coba lagi.");
                if (penutup != "selesai|0")
                {
                    // Biasanya karena ada file yang terhapus persis saat dibaca.
                    if (coba < 3) { batal.WaitHandle.WaitOne(1000); continue; }
                    Log.Tulis("Sebagian file di HP tidak bisa dibaca, penutup " + penutup);
                }
                var hasil = new List<FileHp>();
                foreach (var x in baris)
                {
                    var b = x.Split(new[] { '|' }, 3);
                    if (b.Length != 3 || !b[2].StartsWith("./")) continue;
                    hasil.Add(new FileHp { Ukuran = Angka(b[0], -1), Waktu = Angka(b[1], 0), Jalur = b[2].Substring(2) });
                }
                return hasil;
            }
        }

        /// <summary>Sidik jari file di satu folder HP. File yang tidak ada tidak masuk hasil.</summary>
        public Dictionary<string, string> Md5(string folder, IEnumerable<string> nama, CancellationToken batal)
        {
            var k = Shell("cd " + Petik(Gabung(folder)) + " 2>/dev/null || exit 0; md5sum " + string.Join(" ", nama.Select(n => Petik("./" + n))) + " 2>/dev/null; true", 900, batal);
            var hasil = new Dictionary<string, string>();
            foreach (var baris in k.Isi.Split('\n'))
                if (baris.Length > 36 && baris[32] == ' ') hasil[baris.Substring(34).Substring(2)] = baris.Substring(0, 32);
            return hasil;
        }

        public string Gabung(string relatif) { return relatif.Length == 0 ? Folder : Folder + "/" + relatif; }

        /// <summary>Membuka halaman Info aplikasi milik WhatsApp utama, supaya tidak tertukar dengan WA ganda.</summary>
        public void BukaInfoWhatsApp(CancellationToken batal)
        {
            var k = Shell("input keyevent KEYCODE_WAKEUP 2>/dev/null; am start --user 0 -a android.settings.APPLICATION_DETAILS_SETTINGS -d package:" + Paket, 20, batal);
            if (k.Kode != 0) throw new Gangguan("Halamannya tidak mau terbuka dari sini. Buka sendiri di HP: Setelan > Aplikasi > Kelola aplikasi > WhatsApp.");
        }

        /// <summary>
        /// Membuka WhatsApp utama di HP lalu membaca nama layarnya: layar pendaftaran = belum login, daftar chat = sudah login.
        /// Sekaligus membuat WhatsApp membentuk ulang foldernya setelah Hapus data.
        /// </summary>
        public Masuk BukaWhatsApp(CancellationToken batal)
        {
            Shell("input keyevent KEYCODE_WAKEUP 2>/dev/null; am start --user 0 -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n " + Paket + "/.Main >/dev/null 2>&1; true", 20, batal);
            string layar = "";
            for (int i = 0; i < 10; i++)
            {
                batal.WaitHandle.WaitOne(1000);
                var m = Regex.Match(Shell("dumpsys activity activities 2>/dev/null | grep -E 'topResumedActivity|mResumedActivity'; true", 20, batal).Isi, @" u0 " + Regex.Escape(Paket) + @"/(\S+)");
                layar = m.Success ? m.Groups[1].Value : "bukan WhatsApp";
                if (layar.Contains(".registration.")) { Log.Tulis("Layar WhatsApp: " + layar); return Masuk.Belum; }
                if (layar.Contains(".home.") || layar.Contains("HomeActivity") || layar.EndsWith("Conversation")) { Log.Tulis("Layar WhatsApp: " + layar); return Masuk.Sudah; }
            }
            Log.Tulis("Layar WhatsApp tidak dikenal: " + layar);
            return Masuk.TidakTahu;
        }

        public void TutupWhatsApp(CancellationToken batal) { Shell("am force-stop --user 0 " + Paket, 20, batal); }

        public void Restart(CancellationToken batal) { Perintah(new[] { "reboot" }, 30, batal); }
    }
}
