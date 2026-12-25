using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace WaBackup
{
    /// <summary>Catatan proses harian. Nama file dan isi chat tidak boleh masuk ke sini.</summary>
    static class Log
    {
        static readonly object kunci = new object();
        public static event Action<string> Baris;

        public static string Folder { get { return Path.Combine(Setelan.FolderKerja, "log"); } }

        public static void Tulis(string pesan)
        {
            string baris = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + Samarkan(pesan);
            lock (kunci)
            {
                try
                {
                    Directory.CreateDirectory(Folder);
                    File.AppendAllText(Path.Combine(Folder, DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".txt"), baris + "\r\n", Encoding.UTF8);
                }
                // Catatan yang tidak bisa ditulis, misalnya karena filenya sedang dibuka app lain, tidak boleh menghentikan backup.
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            var b = Baris;
            if (b != null) b(baris);
        }

        /// <summary>Menutup nomor telepon, email, kunci 64 digit, nama pengguna Windows, dan nama file.</summary>
        public static string Samarkan(string s)
        {
            s = s.Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "<user>");
            s = Regex.Replace(s, "[0-9a-fA-F]{64}", "<kunci>");
            s = Regex.Replace(s, @"[\w.+-]+@[\w.-]+\.\w+", "<email>");
            s = Regex.Replace(s, @"\+?\d[\d -]{7,}\d(?![\d:])", m => m.Value.Count(char.IsDigit) >= 9 ? "<nomor>" : m.Value);
            return Regex.Replace(s, @"((?:Media|Backups|\.Shared|\.StickerThumbs)[/\\][^'""\r\n:]*[/\\])[^/\\'""\r\n]+?(\.\w{1,5})?(?=['"":\r\n]|$)", "$1<file>$2");
        }
    }

    static class Teks
    {
        public static readonly CultureInfo Id = CultureInfo.GetCultureInfo("id-ID");

        public static string Besar(string s) { return char.ToUpper(s[0], Id) + s.Substring(1); }

        public static string Angka(long n) { return n.ToString("N0", Id); }

        public static string Ukuran(long b)
        {
            if (b >= 1L << 30) return (b / (double)(1L << 30)).ToString("0.0", Id) + " GB";
            if (b >= 1L << 20) return (b / (double)(1L << 20)).ToString("0", Id) + " MB";
            return Math.Max(b > 0 ? 1 : 0, b / 1024).ToString("0", Id) + " KB";
        }

        public static DateTime Unix(long detik) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(detik).ToLocalTime(); }

        public static long KeUnix(DateTime utc) { return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }

        /// <summary>"hari ini 12.54", "kemarin 02.00", "3 Jan 2027 02.00"</summary>
        public static string Waktu(DateTime t)
        {
            string jam = t.ToString("HH.mm", Id);
            if (t.Date == DateTime.Today) return "hari ini " + jam;
            if (t.Date == DateTime.Today.AddDays(-1)) return "kemarin " + jam;
            return t.ToString("d MMM yyyy", Id) + " " + jam;
        }

        public static string Lama(TimeSpan t)
        {
            if (t.TotalMinutes < 1) return "kurang dari 1 menit";
            if (t.TotalHours < 1) return (int)Math.Round(t.TotalMinutes) + " menit";
            return (int)t.TotalHours + " jam " + t.Minutes + " menit";
        }
    }

    /// <summary>Satu set database chat yang bisa dipulihkan.</summary>
    class VersiChat
    {
        public string Nama, Folder;
        public bool Terbaru, PerluDicek;
        public long Pesan, Sampai; // Pesan 0 = isinya belum pernah dites
    }

    /// <summary>Satu kali backup yang pernah dijalankan.</summary>
    class CatatanBackup
    {
        public long Waktu, Pesan, FileBaru, Ukuran;
        public string Isi;
    }

    /// <summary>
    /// Backup satu HP di laptop. Nama foldernya sama dengan nama yang terlihat di app. Susunannya:
    ///   WhatsApp      isi terbaru, siap disalin ke HP
    ///   RIWAYAT       database chat versi sebelumnya
    ///   FILE-LAMA     file yang digantikan file lain dengan nama yang sama di HP
    ///   kunci.txt     kunci 64 digit, satu per baris, yang terbaru paling atas
    ///   catatan.txt   penanda HP dan ringkasan backup terakhir
    ///   riwayat.txt   daftar backup yang pernah dijalankan
    /// File selalu diganti dengan file baru, tidak pernah ditulis di tempat: sebagian bisa berupa hard link ke arsip lain.
    /// </summary>
    class Gudang
    {
        const int SimpanVersi = 5, SimpanCatatan = 100;
        const string Mencurigakan = " (perlu dicek)", BerkasIsi = "isi.txt";
        public const string BerkasCatatan = "catatan.txt";
        static readonly string[] KolomIsi = { "pesan", "chat", "isi_sampai", "wa_versi", "terkunci" };
        static readonly Regex NamaDb = new Regex(@"^msgstore(-increment-\d+)?\.db\.crypt\d+$");
        static readonly Regex AkunLain = new Regex(@"^accounts/[^/]+/");
        static readonly object pintu = new object(); // jendela membaca catatan sementara proses backup menulisnya

        public readonly string Folder, WhatsApp, Riwayat, FileLama, Sementara;
        readonly string berkasKunci, berkasCatatan, berkasRiwayat;

        public Gudang(string folder)
        {
            Folder = folder;
            WhatsApp = Path.Combine(Folder, "WhatsApp");
            Riwayat = Path.Combine(Folder, "RIWAYAT");
            FileLama = Path.Combine(Folder, "FILE-LAMA");
            Sementara = Path.Combine(Folder, "_sementara");
            berkasKunci = Path.Combine(Folder, "kunci.txt");
            berkasCatatan = Path.Combine(Folder, BerkasCatatan);
            berkasRiwayat = Path.Combine(Folder, "riwayat.txt");
        }

        public string Nama { get { return Path.GetFileName(Folder); } }

        public bool Ada { get { return File.Exists(berkasCatatan) || Directory.Exists(WhatsApp); } }

        public string Databases { get { return Path.Combine(WhatsApp, "Databases"); } }

        /// <summary>Awalan ini membuat Windows menerima jalur lebih dari 260 huruf.</summary>
        public static string Panjang(string jalur) { return @"\\?\" + jalur; }

        public string Lokal(string relatif) { return Path.Combine(WhatsApp, relatif.Replace('/', '\\')); }

        /// <summary>WhatsApp dengan dua akun menyimpan akun keduanya di accounts/[nomor]/ dengan susunan yang sama. Hasilnya jalur tanpa awalan itu.</summary>
        public static string Utama(string relatif) { return relatif.StartsWith("accounts/") ? AkunLain.Replace(relatif, "") : relatif; }

        /// <summary>Database chat akun utama. Punya akun kedua disalin seperti file biasa.</summary>
        public static bool FileChat(string relatif)
        {
            return relatif.StartsWith("Databases/") && NamaDb.IsMatch(relatif.Substring(10));
        }

        public static bool ChatAkunLain(string relatif) { return !FileChat(relatif) && FileChat(Utama(relatif)); }

        /// <summary>Isi yang tidak dibackup: status orang, sampah galeri, dan database lama (diganti RIWAYAT).</summary>
        public static bool Abaikan(string relatif)
        {
            relatif = Utama(relatif);
            string nama = relatif.Substring(relatif.LastIndexOf('/') + 1);
            return relatif.StartsWith("Media/.Statuses/") || relatif.StartsWith(".trash/")
                || nama.StartsWith(".trashed-") || nama.StartsWith(".pending-")
                || relatif.StartsWith("Databases/") && !FileChat(relatif);
        }

        public static List<FileHp> Daftar(string folder)
        {
            var hasil = new List<FileHp>();
            if (!Directory.Exists(folder)) return hasil;
            string dasar = Panjang(folder);
            foreach (var f in new DirectoryInfo(dasar).EnumerateFiles("*", SearchOption.AllDirectories))
                hasil.Add(new FileHp
                {
                    Jalur = f.FullName.Substring(dasar.Length + 1).Replace('\\', '/'),
                    Ukuran = f.Length,
                    Waktu = Teks.KeUnix(f.LastWriteTimeUtc)
                });
            return hasil;
        }

        /// <summary>Memasukkan satu file yang sudah dicocokkan ke isi backup.</summary>
        public void Terima(string dari, FileHp f)
        {
            string tujuan = Lokal(f.Jalur);
            Directory.CreateDirectory(Panjang(Path.GetDirectoryName(tujuan)));
            var lama = new FileInfo(Panjang(tujuan));
            if (lama.Exists)
            {
                // Folder Backups berisi setelan yang ditulis ulang terus. Selain itu, isi yang berbeda selalu disimpan.
                string utama = Utama(f.Jalur);
                if (lama.Length > 0 && !utama.StartsWith("Backups/") && (lama.Length != f.Ukuran || utama.StartsWith("Databases/")))
                {
                    string simpan = Path.Combine(FileLama, f.Jalur.Replace('/', '\\'));
                    simpan = Path.Combine(Path.GetDirectoryName(simpan), Path.GetFileNameWithoutExtension(simpan) + DateTime.Now.ToString(" (yyyyMMdd-HHmmss)", CultureInfo.InvariantCulture) + Path.GetExtension(simpan));
                    Directory.CreateDirectory(Panjang(Path.GetDirectoryName(simpan)));
                    File.Move(Panjang(tujuan), Panjang(simpan));
                }
                else File.Delete(Panjang(tujuan));
            }
            File.Move(Panjang(dari), Panjang(tujuan));
        }

        // ---- kunci cadangan ----

        public const string Kunci64 = "64", KunciSandi = "sandi", KunciPasskey = "passkey";

        /// <summary>Kunci yang pemiliknya minta tidak disimpan. Hilang begitu app ditutup.</summary>
        public static readonly List<byte[]> KunciSesi = new List<byte[]>();

        /// <summary>Cara cadangannya dikunci di WhatsApp, atau kosong kalau pemiliknya belum pernah ditanya.</summary>
        public string JenisKunci
        {
            get
            {
                string s;
                return BacaCatatan().TryGetValue("jenis_kunci", out s) ? s : "";
            }
        }

        public void AturJenisKunci(string jenis)
        {
            var c = BacaCatatan();
            c["jenis_kunci"] = jenis;
            TulisCatatan(c);
        }

        public List<byte[]> Kunci()
        {
            return BacaBaris(berkasKunci).Select(BacaKunci).Where(k => k != null).ToList();
        }

        /// <summary>Menerima kunci dengan spasi atau tanda hubung. Null kalau bukan 64 digit.</summary>
        public static byte[] BacaKunci(string teks)
        {
            string s = Regex.Replace(teks, @"[\s-]", "");
            if (!Regex.IsMatch(s, "^[0-9a-fA-F]{64}$")) return null;
            return Enumerable.Range(0, 32).Select(i => Convert.ToByte(s.Substring(i * 2, 2), 16)).ToArray();
        }

        public static string TeksKunci(byte[] kunci) { return BitConverter.ToString(kunci).Replace("-", "").ToLowerInvariant(); }

        /// <summary>Kunci lama tidak dibuang, karena versi chat lama tetap membutuhkannya.</summary>
        public void SimpanKunci(byte[] kunci)
        {
            TulisAman(berkasKunci, new[] { kunci }.Concat(Kunci().Where(k => !k.SequenceEqual(kunci))).Select(TeksKunci));
        }

        public void LupakanKunci(byte[] kunci)
        {
            if (File.Exists(berkasKunci)) TulisAman(berkasKunci, Kunci().Where(k => !k.SequenceEqual(kunci)).Select(TeksKunci));
        }

        // ---- versi chat ----

        /// <summary>Database dasar di satu folder. Kalau ada beberapa format, yang terakhir ditulis WhatsApp yang dipakai.</summary>
        public static string FileDasar(string folder)
        {
            if (!Directory.Exists(folder)) return null;
            return Directory.GetFiles(folder, "msgstore.db.crypt*").OrderByDescending(f => File.GetLastWriteTimeUtc(f)).FirstOrDefault();
        }

        public static long WaktuDb(string folderDb)
        {
            if (!Directory.Exists(folderDb)) return 0;
            return Directory.GetFiles(folderDb, "msgstore*").Select(f => Teks.KeUnix(File.GetLastWriteTimeUtc(f))).DefaultIfEmpty(0).Max();
        }

        static string NamaVersi(string folderDb)
        {
            return Teks.Unix(WaktuDb(folderDb)).ToString("yyyy-MM-dd HH.mm", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Menjadikan database baru sebagai yang terpakai; yang lama pindah ke RIWAYAT bersama ringkasannya.
        /// Urutannya membuat laptop mati di tengah jalan paling buruk menghasilkan versi "belum dites", bukan angka yang salah atau chat hilang. Kalau penukarannya gagal, yang lama dikembalikan.
        /// </summary>
        public void GantiDatabase(string folderBaru, Dictionary<string, string> isiBaru)
        {
            Directory.CreateDirectory(Riwayat);
            Directory.CreateDirectory(WhatsApp);
            var isiLama = Isi(BacaCatatan());
            string pindahan = null;
            if (Directory.Exists(Databases))
            {
                if (Directory.GetFiles(Databases).Length > 0)
                {
                    TulisBerkas(Path.Combine(Databases, BerkasIsi), isiLama);
                    pindahan = VersiBebas(NamaVersi(Databases));
                    Directory.Move(Databases, pindahan);
                }
                else Directory.Delete(Databases);
            }
            try
            {
                UbahIsi(new Dictionary<string, string>());
                Directory.Move(folderBaru, Databases);
            }
            catch
            {
                if (pindahan != null)
                {
                    Directory.Move(pindahan, Databases);
                    File.Delete(Path.Combine(Databases, BerkasIsi));
                    UbahIsi(isiLama);
                }
                throw;
            }
            File.Delete(Path.Combine(Databases, BerkasIsi));
            UbahIsi(isiBaru);
            Pangkas();
        }

        /// <summary>Backup yang isinya janggal disimpan terpisah supaya tidak menggantikan yang bagus.</summary>
        public void SimpanTerpisah(string folderBaru, Dictionary<string, string> isi)
        {
            Directory.CreateDirectory(Riwayat);
            string tujuan = Path.Combine(Riwayat, NamaVersi(folderBaru) + Mencurigakan);
            if (Directory.Exists(tujuan)) Directory.Delete(tujuan, true);
            Directory.Move(folderBaru, tujuan);
            TulisBerkas(Path.Combine(tujuan, BerkasIsi), isi);
            Pangkas();
        }

        static Dictionary<string, string> Isi(Dictionary<string, string> d) { return KolomIsi.Where(d.ContainsKey).ToDictionary(k => k, k => d[k]); }

        public Dictionary<string, string> BacaIsi(VersiChat v)
        {
            return Isi(v.Terbaru ? BacaCatatan() : BacaBerkas(Path.Combine(v.Folder, BerkasIsi)));
        }

        public void UbahIsi(VersiChat v, Dictionary<string, string> isi)
        {
            if (v.Terbaru) UbahIsi(isi);
            else TulisBerkas(Path.Combine(v.Folder, BerkasIsi), isi);
        }

        /// <summary>Mengganti ringkasan chat terbaru. Kolom yang tidak ada dikosongkan supaya angka versi lama tidak menempel.</summary>
        public void UbahIsi(Dictionary<string, string> isi)
        {
            var c = BacaCatatan();
            foreach (var k in KolomIsi)
                if (isi.ContainsKey(k)) c[k] = isi[k];
                else c.Remove(k);
            TulisCatatan(c);
        }

        string VersiBebas(string nama)
        {
            string p = Path.Combine(Riwayat, nama);
            for (int i = 2; Directory.Exists(p); i++) p = Path.Combine(Riwayat, nama + " ke-" + i);
            return p;
        }

        /// <summary>Versi terakhir yang sudah dites dan versi yang pesannya paling banyak tidak pernah terbuang, sebanyak apa pun versi lain sesudahnya.</summary>
        void Pangkas()
        {
            var semua = Directory.GetDirectories(Riwayat).OrderByDescending(x => x, StringComparer.Ordinal).ToList();
            var pesan = semua.ToDictionary(x => x, x => Nilai(BacaBerkas(Path.Combine(x, BerkasIsi)), "pesan"));
            string teruji = semua.FirstOrDefault(x => !x.EndsWith(Mencurigakan) && pesan[x] > 0);
            string terbanyak = semua.Where(x => pesan[x] > 0).OrderByDescending(x => pesan[x]).FirstOrDefault();
            foreach (var kelompok in semua.GroupBy(x => x.EndsWith(Mencurigakan)))
                foreach (var usang in kelompok.Skip(SimpanVersi).Where(x => x != teruji && x != terbanyak))
                    try { Directory.Delete(usang, true); }
                    catch (IOException e) { Log.Tulis("Versi lama belum bisa dibuang: " + e.Message); }
                    catch (UnauthorizedAccessException e) { Log.Tulis("Versi lama belum bisa dibuang: " + e.Message); }
        }

        public List<VersiChat> PilihanVersi()
        {
            var folder = new List<string>();
            if (FileDasar(Databases) != null) folder.Add(Databases);
            if (Directory.Exists(Riwayat)) folder.AddRange(Directory.GetDirectories(Riwayat).Where(x => FileDasar(x) != null).OrderByDescending(x => x, StringComparer.Ordinal));
            var hasil = new List<VersiChat>();
            foreach (var f in folder)
            {
                var v = new VersiChat { Folder = f, Terbaru = f == Databases, PerluDicek = f.EndsWith(Mencurigakan) };
                var isi = BacaIsi(v);
                v.Pesan = Nilai(isi, "pesan");
                v.Sampai = Nilai(isi, "isi_sampai");
                string kapan = Teks.Waktu(Teks.Unix(WaktuDb(f)));
                v.Nama = v.Terbaru ? "Terbaru, " + kapan : Teks.Besar(kapan);
                hasil.Add(v);
            }
            return hasil;
        }

        /// <summary>Jumlah pesan dari versi terakhir yang sudah dites, pembanding untuk backup berikutnya.</summary>
        public long PesanTeruji()
        {
            var v = PilihanVersi().FirstOrDefault(x => !x.PerluDicek && x.Pesan > 0);
            return v == null ? 0 : v.Pesan;
        }

        // ---- ringkasan dan riwayat backup ----

        public Dictionary<string, string> BacaCatatan() { return BacaBerkas(berkasCatatan); }

        public void TulisCatatan(Dictionary<string, string> d) { TulisBerkas(berkasCatatan, d); }

        /// <summary>Jenis isi yang dicentang pemiliknya untuk HP ini.</summary>
        public HashSet<string> Pilihan()
        {
            string s;
            return Jenis.Baca(BacaCatatan().TryGetValue("pilihan", out s) ? s : "");
        }

        /// <summary>Kapan jenis ini terakhir diambil lengkap dari HP, 0 kalau belum pernah.</summary>
        public static long Diambil(Dictionary<string, string> catatan, string jenis) { return Nilai(catatan, "ambil_" + jenis); }

        /// <summary>Jenis yang ada isinya di laptop. Kalau semuanya pernah diambil lengkap, jenis yang kosong ikut disebut.</summary>
        public HashSet<string> IsiTersimpan()
        {
            var c = BacaCatatan();
            string isi;
            if (Jenis.Semua.All(j => Diambil(c, j.Kode) > 0)) return Jenis.Lengkap();
            return c.TryGetValue("isi", out isi) && isi.Length > 0 ? Jenis.Baca(isi) : new HashSet<string>();
        }

        /// <summary>"12.345 pesan sampai hari ini 12.37"</summary>
        public string KalimatChat()
        {
            var c = BacaCatatan();
            if (Nilai(c, "pesan") > 0) return Teks.Angka(Nilai(c, "pesan")) + " pesan sampai " + Teks.Waktu(Teks.Unix(Nilai(c, "isi_sampai")));
            return FileDasar(Databases) != null ? "Chat tersimpan, isinya belum dites" : "Belum ada chat";
        }

        public List<CatatanBackup> BacaRiwayat()
        {
            return BacaBaris(berkasRiwayat).Select(b => b.Split('|')).Where(b => b.Length == 5)
                .Select(b => new CatatanBackup { Waktu = Angka(b[0]), Isi = b[1], Pesan = Angka(b[2]), FileBaru = Angka(b[3]), Ukuran = Angka(b[4]) })
                .OrderByDescending(x => x.Waktu).ToList();
        }

        public void TambahRiwayat(CatatanBackup x)
        {
            TulisAman(berkasRiwayat, new[] { x }.Concat(BacaRiwayat()).Take(SimpanCatatan)
                .Select(r => r.Waktu + "|" + r.Isi + "|" + r.Pesan + "|" + r.FileBaru + "|" + r.Ukuran));
        }

        public static Dictionary<string, string> BacaBerkas(string berkas)
        {
            var d = new Dictionary<string, string>();
            foreach (var b in BacaBaris(berkas))
            {
                int i = b.IndexOf('=');
                if (i > 0) d[b.Substring(0, i)] = b.Substring(i + 1);
            }
            return d;
        }

        static string[] BacaBaris(string berkas)
        {
            lock (pintu) return File.Exists(berkas) ? File.ReadAllLines(berkas) : new string[0];
        }

        public static void TulisBerkas(string berkas, Dictionary<string, string> d) { TulisAman(berkas, d.Select(x => x.Key + "=" + x.Value)); }

        /// <summary>Ditulis lengkap dulu baru ditukar, jadi berkas tidak pernah setengah jadi walau laptop mati mendadak.</summary>
        static void TulisAman(string berkas, IEnumerable<string> baris)
        {
            lock (pintu)
            {
                string baru = berkas + ".baru";
                using (var f = new FileStream(baru, FileMode.Create, FileAccess.Write))
                {
                    var b = new UTF8Encoding(false).GetBytes(string.Concat(baris.Select(x => x + "\r\n")));
                    f.Write(b, 0, b.Length);
                    f.Flush(true);
                }
                if (File.Exists(berkas)) File.Replace(baru, berkas, null);
                else File.Move(baru, berkas);
            }
        }

        static long Angka(string s)
        {
            long v;
            return long.TryParse(s, out v) ? v : 0;
        }

        public static long Nilai(Dictionary<string, string> d, string kunci)
        {
            string s;
            return d.TryGetValue(kunci, out s) ? Angka(s) : 0;
        }

        public static string Md5(string jalur)
        {
            using (var m = MD5.Create())
            using (var f = new FileStream(Panjang(jalur), FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan))
                return BitConverter.ToString(m.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>Memastikan isi file benar-benar sudah di disk. Tanpa ini, laptop yang mati mendadak bisa menyisakan file berukuran benar tapi kosong.</summary>
        public static void Tuntaskan(string jalur)
        {
            using (var f = new FileStream(Panjang(jalur), FileMode.Open, FileAccess.ReadWrite)) f.Flush(true);
        }
    }
}
