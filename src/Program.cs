using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

[assembly: AssemblyTitle(WaBackup.Program.Nama)]
[assembly: AssemblyProduct(WaBackup.Program.Nama)]
[assembly: AssemblyDescription("Backup WhatsApp Android lewat kabel USB")]
[assembly: AssemblyCopyright("Copyright (C) 2026 SyukurGit, GPL-3.0-or-later")]
[assembly: AssemblyVersion(WaBackup.Program.Versi + ".0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace WaBackup
{
    static class Program
    {
        public const string Versi = "0.9.0";
        public const string Nama = "WA Backup Android", NamaRapat = "WABackupAndroid"; // yang rapat dipakai untuk folder data dan mutex
        public const string Halaman = "https://github.com/SyukurGit/wa-backup-android";

        // Untuk pengujian: --data <folder> --folder-hp <folder> --hp <seri> --terang
        static string FolderData;
        public static string FolderHp = Hp.FolderAsli;
        public static string SeriHp;
        public static bool PaksaTerang;
        static string Isi;          // --isi chat,stiker
        static string DariBackup;   // --dari "nama backup"

        [STAThread]
        static int Main(string[] argumen)
        {
            string perintah = null;
            for (int i = 0; i < argumen.Length; i++)
            {
                if (argumen[i] == "--data") FolderData = Path.GetFullPath(argumen[++i]);
                else if (argumen[i] == "--folder-hp") FolderHp = argumen[++i];
                else if (argumen[i] == "--hp") SeriHp = argumen[++i];
                else if (argumen[i] == "--isi") Isi = argumen[++i];
                else if (argumen[i] == "--dari") DariBackup = argumen[++i];
                else if (argumen[i] == "--terang") PaksaTerang = true;
                else perintah = argumen[i];
            }

            bool pertama;
            using (Setelan.Portabel ? null : new Mutex(false, NamaRapat)) // dicari installer dan uninstaller supaya app ditutup dulu
            using (new Mutex(true, NamaRapat + "-" + (FolderData ?? Setelan.FolderKerja).TrimEnd('\\').ToLowerInvariant().GetHashCode(), out pertama))
            {
                var rak = new Rak(FolderData ?? Setelan.FolderBackup());
                try
                {
                    if (perintah != null) return BarisPerintah(rak, perintah, pertama);
                    if (!pertama) { Jendela.TampilkanYangSudahAda(); return 0; }
                    AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Tulis("Berhenti mendadak: " + e.ExceptionObject);
                    return new Jendela(rak).Jalankan();
                }
                finally { Adb.HentikanServer(); }
            }
        }

        /// <summary>Jalan tanpa jendela, untuk pengujian: cek, daftar, backup, laporan, kirim.</summary>
        static int BarisPerintah(Rak rak, string perintah, bool sendiri)
        {
            var layar = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            try
            {
                if (!rak.Siap) throw new Gangguan("Folder backup belum dipilih atau tidak ketemu. Buka app ini seperti biasa sekali, atau pakai --data <folder>.");
                HashSet<string> pilihan = null;
                if (Isi != null)
                {
                    var asing = Isi.Split(',').Where(x => x != "semua" && !Jenis.Semua.Any(j => j.Kode == x)).ToList();
                    if (asing.Count > 0) throw new Gangguan("Jenis isi tidak dikenal: " + string.Join(", ", asing) + ". Yang ada: semua, " + string.Join(", ", Jenis.Semua.Select(j => j.Kode)) + ".");
                    pilihan = Jenis.Baca(Isi);
                }
                if (perintah == "daftar")
                {
                    var semua = rak.Semua();
                    if (semua.Count == 0) layar.WriteLine("Belum ada backup di " + rak.Folder);
                    foreach (var g in semua)
                    {
                        var c = g.BacaCatatan();
                        layar.WriteLine(g.Nama + ": " + (Gudang.Nilai(c, "waktu_backup") == 0 ? "belum selesai" : Teks.Waktu(Teks.Unix(Gudang.Nilai(c, "waktu_backup")))) + " | " + Jenis.Kalimat(g.IsiTersimpan()) + " | " + g.KalimatChat() + " | " + Teks.Angka(Gudang.Nilai(c, "jumlah_file")) + " file, " + Teks.Ukuran(Gudang.Nilai(c, "ukuran_total")));
                    }
                    return 0;
                }

                Sambungan keadaan;
                var hp = CariHp(out keadaan);
                string akhir = "";
                var mesin = new Mesin(rak, k =>
                {
                    string b = "[" + (k.Tahap + 1) + "] " + k.Kalimat;
                    if (b != akhir) lock (layar) layar.WriteLine(akhir = b);
                }, CancellationToken.None);

                if (perintah == "laporan") { layar.WriteLine(Laporan.Buat(rak, hp, keadaan)); return 0; }
                if (perintah == "cek")
                {
                    foreach (var b in mesin.Cek(hp, keadaan)) layar.WriteLine(b.Tanda.ToString().PadRight(6) + b.Judul + ": " + b.Isi + (b.Saran.Length > 0 ? "  -> " + b.Saran : ""));
                    return 0;
                }
                if (!sendiri) throw new Gangguan("App ini sedang terbuka. Tutup dulu jendelanya.");
                if (hp == null) throw new Gangguan(Mesin.Kalimat(keadaan));
                Hasil h;
                if (perintah == "backup") h = mesin.Backup(hp, pilihan);
                else if (perintah == "kirim")
                {
                    if (FolderHp == Hp.FolderAsli) throw new Gangguan("Mengisi WhatsApp asli hanya lewat jendela app, supaya langkah pengamannya tidak terlewat.");
                    var g = DariBackup == null ? rak.Untuk(hp.Info(CancellationToken.None).Id) : rak.Semua().FirstOrDefault(x => string.Equals(x.Nama, DariBackup, StringComparison.OrdinalIgnoreCase));
                    var v = g == null ? null : g.PilihanVersi().FirstOrDefault();
                    if (v == null) throw new Gangguan("Backup-nya tidak ketemu. Lihat nama yang ada dengan perintah daftar, lalu pakai --dari \"nama\".");
                    h = mesin.Kirim(hp, new Asal { Gudang = g, Versi = v, Isi = pilihan ?? Jenis.Lengkap() }, null, true);
                }
                else throw new Gangguan("Perintah yang ada: cek, daftar, backup, laporan, kirim.");
                layar.WriteLine(h.Tanda + ": " + h.Judul + ". " + h.Isi);
                return h.Tanda == Tanda.Baik ? 0 : 1;
            }
            catch (Gangguan g) { Log.Tulis("Gagal: " + g.Message); layar.WriteLine("Gagal: " + g.Message); return 2; }
        }

        public static Hp CariHp(out Sambungan keadaan)
        {
            Adb.NyalakanServer();
            string id;
            keadaan = Pemantau.Terjemahkan(Adb.Jalankan(new[] { "devices" }, 30, CancellationToken.None).Isi, SeriHp, out id);
            return id == null ? null : new Hp(id, FolderHp);
        }
    }

    /// <summary>Laporan untuk orang yang membantu. Tidak memuat isi chat, nomor, nama file, atau kunci.</summary>
    static class Laporan
    {
        public static string Buat(Rak rak, Hp hp, Sambungan keadaan)
        {
            var b = new StringBuilder();
            Action<string> tulis = s => b.Append(s).Append("\r\n");
            tulis("LAPORAN " + Program.Nama + " " + Program.Versi + (Setelan.Portabel ? " portabel" : "") + ", " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            tulis("Isi chat, nomor, nama file, dan kunci sengaja tidak dimasukkan.");
            tulis("");
            tulis("== LAPTOP");
            tulis("Windows " + Environment.OSVersion.Version + ", .NET " + Environment.Version);
            tulis(rak.Siap ? Log.Samarkan("Folder backup " + rak.Folder) + ", kosong " + Teks.Ukuran(rak.RuangKosong) : "Folder backup belum dipilih atau tidak ketemu");
            string milik = "";
            if (hp != null)
                try
                {
                    var g = rak.Untuk(hp.Info(CancellationToken.None).Id);
                    if (g != null) milik = g.Folder;
                }
                catch (Gangguan) { }
            int n = 0;
            foreach (var g in rak.Semua())
            {
                tulis("-- backup ke-" + ++n + (g.Folder == milik ? " (HP yang tersambung)" : "") + ", kunci tersimpan " + g.Kunci().Count);
                foreach (var x in g.BacaCatatan().Where(x => x.Key != "id"))
                    tulis("  " + x.Key + " = " + x.Value + (Regex.IsMatch(x.Key, "^(waktu_|ambil_|isi_sampai$)") ? "  (" + Teks.Unix(Gudang.Nilai(new Dictionary<string, string> { { "x", x.Value } }, "x")).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + ")" : ""));
                foreach (var v in g.PilihanVersi())
                    tulis("  versi chat: " + v.Nama + (v.PerluDicek ? " (perlu dicek)" : "") + ", pesan " + v.Pesan + " | " + string.Join(", ", new DirectoryInfo(v.Folder).GetFiles("msgstore*").Select(f => f.Name + " " + f.Length)));
                Ringkas(tulis, Gudang.Daftar(g.WhatsApp));
            }

            tulis("");
            tulis("== HP: " + Mesin.Kalimat(keadaan));
            if (hp != null)
            {
                try { TulisHp(tulis, hp); }
                catch (Gangguan g) { tulis("Tidak bisa membaca HP: " + g.Message); }
            }

            tulis("");
            tulis("== CATATAN PROSES TERAKHIR");
            if (Directory.Exists(Log.Folder))
                foreach (var f in Directory.GetFiles(Log.Folder, "*.txt").OrderBy(x => x).Skip(Math.Max(0, Directory.GetFiles(Log.Folder, "*.txt").Length - 3)))
                {
                    var baris = File.ReadAllLines(f);
                    tulis("-- " + Path.GetFileName(f));
                    foreach (var x in baris.Skip(Math.Max(0, baris.Length - 150))) tulis(x);
                }

            string folder = Path.Combine(Setelan.FolderKerja, "laporan");
            Directory.CreateDirectory(folder);
            string jalur = Path.Combine(folder, "laporan " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + ".txt");
            File.WriteAllText(jalur, b.ToString(), Encoding.UTF8);
            return jalur;
        }

        static void TulisHp(Action<string> tulis, Hp hp)
        {
            var i = hp.Info(CancellationToken.None);
            tulis(i.Nama + ", Android " + i.Android + ", " + i.Sistem + ", WhatsApp " + i.VersiWa + ", menyala sejak " + i.NyalaSejak);
            tulis("baterai " + i.Baterai + "%, kosong " + Teks.Ukuran(i.RuangKosong) + ", akun WhatsApp tercatat " + i.AkunWa + ", folder WhatsApp " + (i.FolderAda ? "ada" : "TIDAK ADA") + ", backup di HP " + (i.BackupAda ? "ada" : "tidak ada"));
            var isi = hp.DaftarFile(CancellationToken.None);
            foreach (var f in isi.Where(f => f.Jalur.StartsWith("Databases/")).OrderBy(f => f.Jalur))
                tulis("  " + f.Jalur + " " + f.Ukuran + "  " + Teks.Unix(f.Waktu).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            Ringkas(tulis, isi);
            tulis("-- kejadian WhatsApp di HP (layar backup/restore, hapus data, crash)");
            var k = hp.Shell("logcat -d -v time -b main,system,events,crash | grep -F com.whatsapp | grep -iE 'restore|backup|clearApplicationUserData|deletePackage|FATAL|am_crash|HomeActivity' | tail -n 60", 60, CancellationToken.None);
            foreach (var x in k.Isi.Split('\n'))
                if (x.Length > 0) tulis(Log.Samarkan(Regex.Replace(x.Length > 220 ? x.Substring(0, 220) : x, @"\d{9,}", "<nomor>")));
        }

        static void Ringkas(Action<string> tulis, List<FileHp> isi)
        {
            tulis("Jumlah " + isi.Count + " file, " + Teks.Ukuran(isi.Sum(f => f.Ukuran)));
            foreach (var g in isi.GroupBy(f => string.Join("/", f.Folder.Split('/').Take(2))).OrderBy(g => g.Key, StringComparer.Ordinal))
                tulis("  " + (g.Key.Length == 0 ? "(akar)" : g.Key) + ": " + g.Count() + " file, " + Teks.Ukuran(g.Sum(f => f.Ukuran)));
        }
    }
}
