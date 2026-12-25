using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace WaBackup
{
    enum Tanda { Baik, Awas, Buruk }

    class Butir
    {
        public Tanda Tanda;
        public string Judul, Isi, Saran = "";
    }

    class Hasil
    {
        public Tanda Tanda;
        public string Judul, Isi;
        public string Tanya;     // pernyataan yang harus dicentang pemilik HP kalau app tidak bisa memastikan sendiri
        public bool PerluKunci;  // isi chat baru bisa dites kalau kunci 64 digitnya diisi
        public bool BelumDites;  // semua file cocok, tapi isi chat tidak bisa dibuka dari laptop
        public bool LayarTakDikenal; // app tidak bisa melihat sendiri apakah WhatsApp di HP sudah login
        public byte[] Kunci;     // kunci yang cocok dengan backup yang dikirim
    }

    /// <summary>Apa yang dikembalikan ke HP: backup HP mana, versi chat mana, jenis isi apa saja.</summary>
    class Asal
    {
        public Gudang Gudang;
        public VersiChat Versi;
        public HashSet<string> Isi;
    }

    class RincianHp
    {
        public Dictionary<string, JumlahIsi> Semua, Baru;
        public long WaktuChat;   // kapan WhatsApp terakhir membuat backup di HP, 0 kalau belum pernah
    }

    class Kemajuan
    {
        public int Tahap;        // urutan langkah yang sedang jalan, mulai 0
        public string Kalimat;
        public double Bagian;    // 0..1, atau -1 kalau tidak bisa dihitung
    }

    /// <summary>Alur backup, pemeriksaan, dan pengembalian. Tidak tahu apa-apa soal tampilan.</summary>
    class Mesin
    {
        public static readonly string[] TahapBackup = { "Cek HP", "Cari file baru", "Salin file", "Salin dan tes chat", "Cocokkan semuanya" };

        const int Pekerja = 3, Percobaan = 3, IsiPaket = 50, HurufPaket = 20000;
        const long BesarPaket = 64L << 20;
        const int MenitBackupSegar = 30; // lebih tua dari ini, chat terakhir di HP belum tentu ikut

        readonly Rak rak;
        readonly Action<Kemajuan> lapor;
        readonly CancellationToken batal;
        Gudang gudang;   // backup yang sedang dikerjakan

        public Mesin(Rak rak, Action<Kemajuan> lapor, CancellationToken batal)
        {
            this.rak = rak;
            this.lapor = lapor;
            this.batal = batal;
        }

        void Lapor(int tahap, string kalimat, double bagian = -1)
        {
            lapor(new Kemajuan { Tahap = tahap, Kalimat = kalimat, Bagian = bagian });
        }

        [DllImport("kernel32.dll")]
        static extern uint SetThreadExecutionState(uint mode);

        /// <summary>Menjaga laptop tidak tidur selama proses berjalan.</summary>
        static T Terjaga<T>(Func<T> kerja)
        {
            SetThreadExecutionState(0x80000001);
            try { return kerja(); }
            finally { SetThreadExecutionState(0x80000000); }
        }

        // ================= BACKUP =================

        /// <param name="pilihan">Jenis isi yang ikut. Null berarti pilihan terakhir untuk HP itu.</param>
        /// <param name="ingat">Pilihan ini dipakai lagi untuk backup berikutnya.</param>
        public Hasil Backup(Hp hp, HashSet<string> pilihan, bool ingat = true) { return Terjaga(() => JalankanBackup(hp, pilihan, ingat)); }

        Hasil JalankanBackup(Hp hp, HashSet<string> pilihan, bool ingat)
        {
            var jam = Stopwatch.StartNew();
            if (!rak.Siap) throw new Gangguan("Folder backup tidak ketemu: " + rak.Folder + ". Kalau itu disk luar, colok dulu disknya.");
            Log.Tulis("== Backup dimulai");
            Lapor(0, "Mengecek HP…");
            var info = hp.Info(batal);
            Log.Tulis("HP Android " + info.Android + ", WhatsApp " + info.VersiWa + ", baterai " + info.Baterai + "%");
            if (!info.WaTerpasang) throw new Gangguan("WhatsApp belum terpasang di HP ini. Pasang dari Play Store, lalu ulangi.");

            Lapor(1, "Membaca daftar file di HP…");
            var semua = hp.DaftarFile(batal);
            if (semua.Count(f => Gudang.FileChat(f.Jalur)) == 0)
                throw new Gangguan("WhatsApp di HP belum punya backup. Di HP buka WhatsApp > Setelan > Chat > Cadangan chat, tekan Cadangkan, lalu ulangi.");
            gudang = rak.Untuk(info.Id);
            if (pilihan == null) pilihan = gudang == null ? Jenis.Lengkap() : gudang.Pilihan();

            var gagal = new ConcurrentBag<string>();
            var isiHp = SaringNama(semua.Where(f => !Gudang.Abaikan(f.Jalur) && pilihan.Contains(Jenis.Dari(f.Jalur))), gagal);
            int dilewati = gagal.Count;
            var media = isiHp.Where(f => !Gudang.FileChat(f.Jalur)).ToList();
            var ada = PerNama(gudang == null ? new List<FileHp>() : Gudang.Daftar(gudang.WhatsApp));
            var perlu = media.Where(f => PerluDisalin(f, ada)).ToList();
            long besar = perlu.Sum(f => f.Ukuran);
            Log.Tulis((gudang == null ? "HP baru. " : "") + "Isi " + Jenis.Tulis(pilihan) + ". Di HP " + isiHp.Count + " file, perlu disalin " + perlu.Count + " (" + Teks.Ukuran(besar) + ")");
            if (rak.RuangKosong < besar + (1L << 30))
                throw new Gangguan("Ruang di laptop kurang. Butuh " + Teks.Ukuran(besar + (1L << 30)) + ", yang kosong " + Teks.Ukuran(rak.RuangKosong) + ".");

            if (gudang == null) gudang = rak.Buat(info);
            var c = gudang.BacaCatatan();
            if (ingat)
            {
                c["pilihan"] = Jenis.Tulis(pilihan);
                gudang.TulisCatatan(c);
            }
            BersihkanSementara();

            Lapor(2, perlu.Count == 0 ? "Tidak ada file baru" : "Menyalin " + Teks.Angka(perlu.Count) + " file baru…", 0);
            // Folder Backups satu pasangan dengan database chat, jadi baru diganti setelah database-nya lolos tes.
            Action<List<FileHp>, string> ambil = (paket, tmp) => AmbilPaket(hp, paket, tmp, gudang.Terima, gagal);
            Kerjakan(2, perlu.Where(f => !BolehBeda(f.Jalur)).ToList(), ambil);

            Lapor(3, "Menyalin database chat…");
            var chat = SalinChat(hp, info.VersiWa);
            if (chat.Peringatan == null) Kerjakan(3, perlu.Where(f => BolehBeda(f.Jalur)).ToList(), ambil);

            Lapor(4, "Mencocokkan laptop dengan HP…");
            var laptop = Gudang.Daftar(gudang.WhatsApp);
            ada = PerNama(laptop);
            var gagalSalin = new HashSet<string>(gagal);
            var kurang = media.Where(f => gagalSalin.Contains(f.Jalur) || !ada.ContainsKey(f.Jalur) || !BolehBeda(f.Jalur) && ada[f.Jalur].Ukuran != f.Ukuran).ToList();
            BersihkanSementara();

            c = gudang.BacaCatatan();
            long kini = Teks.KeUnix(DateTime.UtcNow), ukuran = laptop.Sum(f => f.Ukuran);
            foreach (var j in pilihan)
                if (j == Jenis.Chat ? chat.Peringatan == null : !kurang.Any(f => Jenis.Dari(f.Jalur) == j)) c["ambil_" + j] = kini.ToString();
            if (chat.Peringatan == null) c["waktu_backup"] = kini.ToString();
            c["isi"] = Jenis.Tulis(Jenis.Hitung(laptop).Where(x => x.Value.Jumlah > 0).Select(x => x.Key).ToList());
            c["jumlah_file"] = laptop.Count.ToString();
            c["ukuran_total"] = ukuran.ToString();
            c["file_gagal"] = kurang.Count.ToString();
            c["hp"] = info.Nama;
            gudang.TulisCatatan(c);
            long pesan = Gudang.Nilai(c, "pesan");
            Log.Tulis("== Backup selesai dalam " + (int)jam.Elapsed.TotalSeconds + " detik. File baru " + (perlu.Count - (gagal.Count - dilewati)) + ", tidak tersalin " + kurang.Count + ", pesan " + pesan);
            bool teruji = chat.Isi.Uji == Uji.Baik;
            string wajar = AlasanTidakDites(chat.Isi);
            bool perluKunci = chat.Isi.PerluKunci && wajar == null;
            if (chat.Peringatan != null)
                return new Hasil { Tanda = Tanda.Awas, Judul = "Perlu dicek", Isi = chat.Peringatan + " Chat dari HP disimpan terpisah dan bisa dilihat di Daftar backup. Backup lama di laptop tidak diubah.", PerluKunci = perluKunci };
            // Jenis yang dicentang tapi memang tidak ada di HP tidak disebut sebagai isi.
            var isi = pilihan.Count == Jenis.Semua.Length ? pilihan.ToList() : pilihan.Where(k => isiHp.Any(f => Jenis.Dari(f.Jalur) == k)).ToList();
            gudang.TambahRiwayat(new CatatanBackup { Waktu = kini, Isi = Jenis.Tulis(isi), Pesan = pesan, FileBaru = perlu.Count - (gagal.Count - dilewati), Ukuran = ukuran });

            string baru = (Jenis.Tulis(isi) == "semua" ? "" : "Isinya " + Jenis.Kalimat(isi).ToLower() + ". ")
                + (perlu.Count == 0 ? "Tidak ada file baru. " : Teks.Angka(perlu.Count) + " file baru disalin. ")
                + (dilewati == 0 ? "" : Teks.Angka(dilewati) + " file dilewati karena namanya tidak bisa dipakai di Windows. ")
                + (isiHp.Any(f => Gudang.ChatAkunLain(f.Jalur)) ? "Chat akun kedua ikut tersalin, tapi isinya tidak dites. " : "");
            string isiChat = teruji ? gudang.KalimatChat() + ", sudah dites dan bisa dibuka." : (wajar ?? "Isi chat belum bisa dites: " + chat.Isi.Masalah) + ".";
            if (kurang.Count > 0)
                return new Hasil
                {
                    Tanda = Tanda.Awas,
                    Judul = (teruji ? "Chat aman, " : "") + Teks.Angka(kurang.Count) + " file belum tersalin",
                    Isi = baru + (teruji ? "" : isiChat + " ") + "Jalankan backup sekali lagi. Kalau tetap sama, buat laporan di menu Bantuan.",
                    PerluKunci = perluKunci
                };
            if (!teruji && wajar == null) return new Hasil { Tanda = Tanda.Awas, Judul = "Tersalin, tapi chat belum dites", Isi = baru + "Semua file cocok dengan yang di HP. " + isiChat, PerluKunci = perluKunci };
            if (dilewati > 0) return new Hasil { Tanda = Tanda.Awas, Judul = "Backup selesai, ada file yang dilewati", Isi = baru + isiChat };
            return new Hasil { Tanda = Tanda.Baik, Judul = "Backup selesai", Isi = baru + (teruji ? "" : "Semua file cocok dengan yang di HP. ") + isiChat, BelumDites = !teruji };
        }

        /// <summary>Penjelasan kalau isi chat memang tidak bisa dibuka dari laptop, jadi pemiliknya tidak terus-menerus diperingatkan. Null kalau seharusnya bisa.</summary>
        string AlasanTidakDites(IsiBackup isi)
        {
            if (isi.TanpaKunci) return "Isi chat tidak dites, karena cadangan tanpa kunci hanya bisa dibuka WhatsApp sendiri";
            if (!isi.PerluKunci) return null;
            string jenis = gudang.JenisKunci;
            return jenis == Gudang.KunciSandi ? "Isi chat tidak dites, karena dikunci dengan kata sandi"
                : jenis == Gudang.KunciPasskey ? "Isi chat tidak dites, karena dikunci dengan passkey" : null;
        }

        static Dictionary<string, FileHp> PerNama(IEnumerable<FileHp> isi)
        {
            var d = new Dictionary<string, FileHp>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in isi) d[f.Jalur] = f;
            return d;
        }

        /// <summary>Folder Backups berisi setelan WhatsApp yang ditulis ulang dengan nama sama; selain itu nama file = isi tetap.</summary>
        static bool BolehBeda(string jalur) { return Gudang.Utama(jalur).StartsWith("Backups/"); }

        static bool PerluDisalin(FileHp f, Dictionary<string, FileHp> ada)
        {
            FileHp l;
            if (!ada.TryGetValue(f.Jalur, out l) || l.Ukuran != f.Ukuran) return true;
            return (BolehBeda(f.Jalur) || Gudang.FileChat(Gudang.Utama(f.Jalur))) && Math.Abs(l.Waktu - f.Waktu) > 2;
        }

        static List<FileHp> SaringNama(IEnumerable<FileHp> isi, ConcurrentBag<string> gagal)
        {
            var hasil = new List<FileHp>();
            var pernah = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in isi)
            {
                bool bisa = f.Jalur.IndexOfAny(new[] { ':', '*', '?', '"', '<', '>', '|', '\\' }) < 0 && !f.Nama.EndsWith(".") && !f.Nama.EndsWith(" ");
                if (bisa && pernah.Add(f.Jalur)) hasil.Add(f);
                else gagal.Add(f.Jalur);
            }
            if (gagal.Count > 0) Log.Tulis(gagal.Count + " file dilewati karena namanya tidak bisa dipakai di Windows");
            return hasil;
        }

        class HasilChat
        {
            public IsiBackup Isi;
            public string Peringatan;   // terisi kalau backup baru disimpan terpisah
        }

        HasilChat SalinChat(Hp hp, string versiWa)
        {
            string tmp = Path.Combine(gudang.Sementara, "chat");
            var isiLama = gudang.BacaCatatan();
            List<FileHp> isi;
            for (int coba = 1; ; coba++)
            {
                isi = hp.DaftarFile(batal).Where(f => Gudang.FileChat(f.Jalur)).OrderBy(f => f.Jalur, StringComparer.Ordinal).ToList();
                if (isi.Count == 0) throw new Gangguan("Database chat hilang dari HP di tengah proses. Backup lama di laptop tidak diubah.");
                var lama = PerNama(IsiDatabase(gudang.Databases));
                if (lama.Count == isi.Count && !isi.Any(f => PerluDisalin(f, lama)))
                {
                    if (Gudang.Nilai(isiLama, "pesan") > 0) return new HasilChat { Isi = new IsiBackup { Uji = Uji.Baik } };
                    Lapor(3, "Mengetes backup chat…");
                    var ulang = Periksa(gudang.Databases);
                    if (ulang.Uji != Uji.Rusak)
                    {
                        string dibuat;
                        gudang.UbahIsi(Kolom(ulang, isiLama.TryGetValue("wa_versi", out dibuat) ? dibuat : versiWa));
                        return new HasilChat { Isi = ulang };
                    }
                }

                Bersihkan(tmp);
                var rusak = new ConcurrentBag<string>();
                AmbilPaket(hp, isi, Path.Combine(gudang.Sementara, "0"), (dari, f) => File.Move(Gudang.Panjang(dari), Path.Combine(tmp, f.Nama)), rusak);
                // WhatsApp bisa saja menulis backup baru persis saat disalin.
                var sekarang = hp.DaftarFile(batal).Where(f => Gudang.FileChat(f.Jalur)).ToDictionary(f => f.Jalur);
                bool tetap = sekarang.Count == isi.Count && isi.All(f => sekarang.ContainsKey(f.Jalur) && sekarang[f.Jalur].Ukuran == f.Ukuran && sekarang[f.Jalur].Waktu == f.Waktu);
                if (rusak.IsEmpty && tetap && Directory.GetFiles(tmp).Length == isi.Count) break;
                Log.Tulis("Database chat berubah atau gagal disalin, percobaan " + coba);
                if (coba == Percobaan) throw new Gangguan("Database chat tidak berhasil disalin utuh. Backup lama di laptop tidak diubah. Tunggu beberapa menit lalu ulangi.");
                batal.WaitHandle.WaitOne(5000);
                batal.ThrowIfCancellationRequested();
            }

            Lapor(3, "Mengetes backup chat…");
            var baru = Periksa(tmp);
            Log.Tulis("Tes chat: " + baru.Uji + ", terkunci " + baru.Terkunci + ", kunci cocok " + (baru.Kunci != null) + ", pesan " + baru.Pesan + " (sebelumnya " + gudang.PesanTeruji() + ") " + baru.Masalah);
            string janggal = Janggal(baru, tmp);
            if (janggal == null) gudang.GantiDatabase(tmp, Kolom(baru, versiWa));
            else gudang.SimpanTerpisah(tmp, Kolom(baru, versiWa));
            return new HasilChat { Isi = baru, Peringatan = janggal };
        }

        /// <returns>Alasan database baru tidak boleh menggantikan yang ada di laptop, atau null kalau aman.</returns>
        string Janggal(IsiBackup baru, string folderBaru)
        {
            if (baru.Uji == Uji.Rusak) return "Database chat dari HP tidak bisa dipakai: " + baru.Masalah + ".";
            // Pembandingnya versi terakhir yang dipercaya. Biasanya itu Databases, tapi bisa di RIWAYAT kalau laptop pernah mati persis saat database diganti.
            var lama = gudang.PilihanVersi().FirstOrDefault(v => !v.PerluDicek);
            if (lama == null) return null;
            if (baru.PerluKunci && AlasanTidakDites(baru) == null && gudang.Kunci().Count > 0) return "Backup di HP dikunci dengan kunci 64 digit yang lain. Isi kunci barunya di Daftar backup.";
            if (Gudang.WaktuDb(folderBaru) + 2 < Gudang.WaktuDb(lama.Folder)) return "Backup buatan WhatsApp di HP lebih lama dari yang ada di laptop.";
            long pesanLama = gudang.PesanTeruji();
            if (baru.Uji == Uji.Baik && baru.Pesan < pesanLama * 0.8)
                return "Chat di HP jauh lebih sedikit dari backup di laptop (" + Teks.Angka(baru.Pesan) + " dibanding " + Teks.Angka(pesanLama) + " pesan).";
            if (baru.Uji == Uji.BelumBisa && Gudang.Daftar(folderBaru).Sum(f => f.Ukuran) < Gudang.Daftar(lama.Folder).Sum(f => f.Ukuran) * 0.5)
                return "Database chat di HP jauh lebih kecil dari yang ada di laptop, dan isinya belum bisa dites.";
            return null;
        }

        static Dictionary<string, string> Kolom(IsiBackup isi, string versiWa)
        {
            var d = new Dictionary<string, string>();
            if (versiWa.Length > 0) d["wa_versi"] = versiWa;
            if (isi.Terkunci || isi.TanpaKunci) d["terkunci"] = isi.Terkunci ? "ya" : "tidak";
            if (isi.Uji != Uji.Baik) return d;
            d["pesan"] = isi.Pesan.ToString();
            d["chat"] = isi.Chat.ToString();
            d["isi_sampai"] = isi.Sampai.ToString();
            return d;
        }

        /// <summary>Mengetes satu set database. Kunci dari backup HP lain ikut dicoba: orang yang ganti HP biasanya memakai kunci yang sama.</summary>
        IsiBackup Periksa(string folderDb)
        {
            string f = Gudang.FileDasar(folderDb);
            if (f == null) return new IsiBackup { Masalah = "database chat utamanya tidak ada" };
            var punya = gudang.Kunci();
            var lain = rak.Semua().Where(g => g.Folder != gudang.Folder).SelectMany(g => g.Kunci());
            var isi = PembacaBackup.Periksa(f, punya.Concat(Gudang.KunciSesi).Concat(lain).ToList());
            if (isi.Kunci != null && !punya.Concat(Gudang.KunciSesi).Any(k => k.SequenceEqual(isi.Kunci))) gudang.SimpanKunci(isi.Kunci);
            return isi;
        }

        // ================= MENYALIN =================

        /// <summary>Membagi file menjadi paket kecil per folder lalu mengerjakannya beberapa sekaligus.</summary>
        void Kerjakan(int tahap, List<FileHp> isi, Action<List<FileHp>, string> kerja)
        {
            if (isi.Count == 0) return;
            var antre = new ConcurrentQueue<List<FileHp>>(Paketkan(isi));
            long totalByte = Math.Max(1, isi.Sum(f => f.Ukuran)), byteJadi = 0;
            int fileJadi = 0;
            var jam = Stopwatch.StartNew();
            using (var henti = CancellationTokenSource.CreateLinkedTokenSource(batal))
            {
                var tugas = Enumerable.Range(1, Pekerja).Select(n => Task.Run(() =>
                {
                    List<FileHp> paket;
                    while (!henti.IsCancellationRequested && antre.TryDequeue(out paket))
                    {
                        try { kerja(paket, Path.Combine(gudang.Sementara, n.ToString())); }
                        catch { henti.Cancel(); throw; }
                        long b = Interlocked.Add(ref byteJadi, paket.Sum(f => f.Ukuran));
                        int j = Interlocked.Add(ref fileJadi, paket.Count);
                        // File kecil dibatasi jumlahnya, file besar dibatasi ukurannya; keduanya dihitung sama berat.
                        double bagian = (double)b / totalByte * 0.5 + (double)j / isi.Count * 0.5;
                        string sisa = "";
                        if (jam.Elapsed.TotalSeconds > 15 && bagian > 0.03 && bagian < 1)
                            sisa = ", sisa sekitar " + Teks.Lama(TimeSpan.FromSeconds(jam.Elapsed.TotalSeconds * (1 - bagian) / bagian));
                        Lapor(tahap, Teks.Angka(j) + " dari " + Teks.Angka(isi.Count) + " file" + sisa, bagian);
                    }
                })).ToArray();
                try { Task.WaitAll(tugas); }
                catch (AggregateException e)
                {
                    batal.ThrowIfCancellationRequested();
                    var asli = e.Flatten().InnerExceptions;
                    throw asli.FirstOrDefault(x => x is Gangguan) ?? asli[0];
                }
            }
            batal.ThrowIfCancellationRequested();
        }

        static IEnumerable<List<FileHp>> Paketkan(List<FileHp> isi)
        {
            foreach (var folder in isi.GroupBy(f => f.Folder))
            {
                var paket = new List<FileHp>();
                long besar = 0;
                int huruf = 0;
                foreach (var f in folder)
                {
                    int h = Hp.FolderAsli.Length + f.Jalur.Length + 10;
                    if (paket.Count > 0 && (paket.Count == IsiPaket || besar + f.Ukuran > BesarPaket || huruf + h > HurufPaket))
                    {
                        yield return paket;
                        paket = new List<FileHp>();
                        besar = 0;
                        huruf = 0;
                    }
                    paket.Add(f);
                    besar += f.Ukuran;
                    huruf += h;
                }
                yield return paket;
            }
        }

        // adb.exe tidak bisa membaca jalur Windows di atas 260 huruf. File seperti itu disalin satu per satu lewat nama pendek.
        const int BatasJalur = 240;

        static int BatasWaktu(List<FileHp> isi) { return 180 + (int)(isi.Sum(f => f.Ukuran) >> 20); }

        void AmbilPaket(Hp hp, List<FileHp> paket, string tmp, Action<string, FileHp> terima, ConcurrentBag<string> gagal)
        {
            string folder = paket[0].Folder;
            var sisa = paket.ToDictionary(f => f.Nama);
            for (int coba = 1; sisa.Count > 0; coba++)
            {
                Bersihkan(tmp);
                var pendek = sisa.Values.Where(f => tmp.Length + f.Nama.Length < BatasJalur).ToList();
                Keluaran k = null;
                if (pendek.Count > 0) k = hp.Perintah(new[] { "pull", "-a" }.Concat(pendek.Select(f => hp.Gabung(f.Jalur))).Concat(new[] { tmp }), BatasWaktu(paket), batal);
                foreach (var f in sisa.Values.Except(pendek))
                {
                    string singkat = Path.Combine(tmp, "singkat");
                    k = hp.Perintah(new[] { "pull", "-a", hp.Gabung(f.Jalur), singkat }, BatasWaktu(paket), batal);
                    if (File.Exists(singkat)) File.Move(singkat, Gudang.Panjang(Path.Combine(tmp, f.Nama)));
                }
                var sidikHp = hp.Md5(folder, sisa.Keys, batal);
                foreach (var f in sisa.Values.ToList())
                {
                    string lokal = Path.Combine(tmp, f.Nama), harap;
                    if (!sidikHp.TryGetValue(f.Nama, out harap) || !File.Exists(Gudang.Panjang(lokal)) || Gudang.Md5(lokal) != harap) continue;
                    Gudang.Tuntaskan(lokal);
                    terima(lokal, f);
                    sisa.Remove(f.Nama);
                }
                if (sisa.Count == 0) break;
                if (!hp.Tersambung(batal))
                {
                    Log.Tulis("HP terputus, menunggu");
                    Lapor(2, "Kabel terlepas. Colok lagi, nanti lanjut sendiri…");
                    hp.TungguTersambung(300, batal);
                    coba = 0;
                    continue;
                }
                if (coba < Percobaan) continue;
                // File yang sudah dihapus pemiliknya sejak daftar dibaca bukan kegagalan.
                foreach (var f in sisa.Values.Where(f => sidikHp.ContainsKey(f.Nama))) gagal.Add(f.Jalur);
                Log.Tulis("Tidak tersalin " + sisa.Count + " file dari " + folder + ". adb: " + (k.Galat + k.Isi).Trim().Split('\n').Last());
                break;
            }
            Bersihkan(tmp);
        }

        static void Bersihkan(string folder)
        {
            if (Directory.Exists(folder)) Directory.Delete(Gudang.Panjang(folder), true);
            Directory.CreateDirectory(folder);
        }

        void BersihkanSementara()
        {
            if (Directory.Exists(gudang.Sementara)) Directory.Delete(Gudang.Panjang(gudang.Sementara), true);
        }

        // ================= CEK =================

        /// <summary>Isi WhatsApp di HP per jenis, dan yang belum ada di backup-nya. Gudang null berarti HP ini belum pernah dibackup.</summary>
        public static RincianHp Rincian(Hp hp, Gudang milik, CancellationToken batal)
        {
            var isi = hp.DaftarFile(batal).Where(f => !Gudang.Abaikan(f.Jalur)).ToList();
            var ada = PerNama(milik == null ? new List<FileHp>() : Gudang.Daftar(milik.WhatsApp));
            return new RincianHp
            {
                Semua = Jenis.Hitung(isi),
                Baru = Jenis.Hitung(isi.Where(f => PerluDisalin(f, ada))),
                WaktuChat = isi.Where(f => Gudang.FileChat(f.Jalur)).Select(f => f.Waktu).DefaultIfEmpty(0).Max()
            };
        }

        public Hasil UnduhAdb()
        {
            Adb.Unduh(b => Lapor(0, "Mengunduh dari Google…", b), batal);
            var k = Adb.Jalankan(new[] { "version" }, 20, batal);
            Log.Tulis("adb diunduh: " + k.Isi.Split('\n')[0]);
            if (k.Kode != 0) throw new Gangguan("adb sudah diunduh tapi tidak bisa dijalankan. Mungkin ditahan antivirus.");
            return new Hasil { Tanda = Tanda.Baik };
        }

        public List<Butir> Cek(Hp hp, Sambungan keadaan)
        {
            var hasil = new List<Butir>();
            Action<Tanda, string, string, string> tambah = (t, j, i, s) => hasil.Add(new Butir { Tanda = t, Judul = j, Isi = i, Saran = s });

            if (hp == null) tambah(Tanda.Awas, "HP", Kalimat(keadaan), "Ikuti langkah menyambungkan HP di menu Backup.");
            else
            {
                Lapor(0, "Mengecek HP…");
                var i = hp.Info(batal);
                tambah(Tanda.Baik, "HP tersambung", i.Nama + ", Android " + i.Android + (i.Sistem.Length > 0 ? ", " + i.Sistem : ""), "");
                if (i.Baterai >= 0) tambah(i.Baterai < 20 ? Tanda.Awas : Tanda.Baik, "Baterai HP", i.Baterai + "%", i.Baterai < 20 ? "Isi dulu sampai di atas 20%." : "");
                if (!i.WaTerpasang) tambah(Tanda.Buruk, "WhatsApp", "Tidak terpasang di HP ini", "Pasang WhatsApp dari Play Store.");
                else tambah(i.AkunWa == 0 ? Tanda.Awas : Tanda.Baik, "WhatsApp", "Versi " + i.VersiWa + (i.AkunWa == 0 ? ", belum login" : ""), i.AkunWa == 0 ? "Wajar kalau sedang memulihkan. Kalau tidak, buka WhatsApp dan login." : "");

                Lapor(0, "Membaca daftar file di HP…");
                var milik = rak.Untuk(i.Id);
                var r = Rincian(hp, milik, batal);
                if (r.WaktuChat == 0) tambah(Tanda.Buruk, "Backup buatan WhatsApp di HP", "Belum ada", "Di HP: WhatsApp > Setelan > Chat > Cadangan chat > Cadangkan.");
                else
                {
                    var kapan = Teks.Unix(r.WaktuChat);
                    bool lama = DateTime.Now - kapan > TimeSpan.FromHours(48);
                    tambah(lama ? Tanda.Awas : Tanda.Baik, "Backup buatan WhatsApp di HP", "Dibuat " + Teks.Waktu(kapan), lama ? "Sudah lebih dari 2 hari. Tekan Cadangkan di HP supaya chat terbaru ikut." : "");
                }
                if (milik == null) tambah(Tanda.Awas, "Backup HP ini di laptop", "Belum pernah dibuat", "Buka menu Backup, lalu tekan Backup sekarang.");
                else
                {
                    var pilihan = milik.Pilihan();
                    var baru = r.Baru.Where(x => pilihan.Contains(x.Key)).Select(x => x.Value).ToList();
                    tambah(Tanda.Baik, "Yang belum ada di laptop", baru.Sum(x => x.Jumlah) == 0 ? "Tidak ada" : Teks.Angka(baru.Sum(x => x.Jumlah)) + " file, " + Teks.Ukuran(baru.Sum(x => x.Ukuran)), "");
                }
            }

            long ruang = rak.RuangKosong;
            tambah(ruang < 5L << 30 ? Tanda.Awas : Tanda.Baik, "Ruang kosong laptop", Teks.Ukuran(ruang) + " di drive " + rak.Folder.Substring(0, 2), ruang < 5L << 30 ? "Kosongkan sebagian drive ini." : "");
            foreach (var b in hasil) Log.Tulis("Cek [" + b.Tanda + "] " + b.Judul + ": " + b.Isi);

            var semua = rak.Semua();
            for (int n = 0; n < semua.Count; n++)
            {
                Lapor(0, "Mengetes backup " + semua[n].Nama + "…");
                var b = CekBackup(semua[n]);
                hasil.Add(b);
                Log.Tulis("Cek [" + b.Tanda + "] Backup ke-" + (n + 1) + ": " + b.Isi);
            }
            return hasil;
        }

        Butir CekBackup(Gudang g)
        {
            gudang = g;
            var b = new Butir { Judul = "Backup " + g.Nama };
            if (Gudang.FileDasar(g.Databases) == null)
            {
                b.Tanda = Tanda.Awas;
                b.Isi = "Chat-nya belum ada";
                b.Saran = "Sambungkan HP-nya, lalu backup sekali.";
                return b;
            }
            var isi = Periksa(g.Databases);
            int jumlah = Gudang.Daftar(g.WhatsApp).Count;
            long tercatat = Gudang.Nilai(g.BacaCatatan(), "jumlah_file");
            string file = Teks.Angka(jumlah) + " file";
            if (isi.Uji == Uji.Baik)
            {
                b.Tanda = Tanda.Baik;
                b.Isi = Teks.Angka(isi.Pesan) + " pesan sampai " + Teks.Waktu(Teks.Unix(isi.Sampai)) + ", bisa dibuka, kuncinya ada. " + file;
            }
            else
            {
                string wajar = AlasanTidakDites(isi);
                b.Tanda = isi.Uji == Uji.Rusak ? Tanda.Buruk : wajar == null ? Tanda.Awas : Tanda.Baik;
                b.Isi = (isi.Uji == Uji.Rusak ? "Chat bermasalah: " + isi.Masalah : wajar ?? "Chat belum bisa dites: " + isi.Masalah) + ". " + file;
                b.Saran = isi.Uji == Uji.Rusak ? "Pakai versi lain di Daftar backup, atau backup ulang." : isi.PerluKunci && wajar == null ? "Isi kuncinya di Daftar backup." : "";
            }
            if (jumlah < tercatat)
            {
                if (b.Tanda == Tanda.Baik) b.Tanda = Tanda.Awas;
                b.Isi += ", seharusnya " + Teks.Angka(tercatat);
                if (b.Saran.Length == 0) b.Saran = "Ada yang terhapus dari folder backup. Backup ulang untuk mengambil yang masih ada di HP.";
            }
            return b;
        }

        /// <summary>Untuk cadangan yang dikunci kata sandi atau passkey: isinya tidak bisa dibuka dari laptop, jadi cukup dicatat supaya tidak ditanyakan terus.</summary>
        public Hasil CatatJenisKunci(Gudang g, string jenis)
        {
            g.AturJenisKunci(jenis);
            string nama = jenis == Gudang.KunciSandi ? "kata sandi" : "passkey";
            return new Hasil { Tanda = Tanda.Baik, Judul = "Sudah dicatat", Isi = "Backup tetap lengkap, hanya isi chat-nya tidak bisa dites dari laptop. Jaga " + nama + " itu baik-baik: tanpa itu chat tidak bisa dipulihkan." };
        }

        /// <summary>Mencoba kunci ke semua versi chat, dan memakainya hanya kalau ada yang terbuka.</summary>
        /// <param name="simpan">False berarti kuncinya hanya diingat sampai app ditutup.</param>
        public Hasil IsiKunci(Gudang g, byte[] kunci, bool simpan)
        {
            var versi = g.PilihanVersi();
            int cocok = 0;
            foreach (var v in versi)
            {
                Lapor(0, "Mencoba kunci ke versi " + v.Nama + "…");
                var isi = PembacaBackup.Periksa(Gudang.FileDasar(v.Folder), new List<byte[]> { kunci });
                batal.ThrowIfCancellationRequested();
                if (isi.Kunci == null) continue;
                cocok++;
                string waVersi;
                g.UbahIsi(v, Kolom(isi, g.BacaIsi(v).TryGetValue("wa_versi", out waVersi) ? waVersi : ""));
            }
            Log.Tulis("Kunci dicoba ke " + versi.Count + " versi, cocok " + cocok);
            if (cocok == 0)
                return new Hasil { Tanda = Tanda.Buruk, Judul = "Kuncinya tidak cocok", Isi = versi.Count == 0 ? "Belum ada chat yang bisa dicoba. Backup dulu HP-nya, lalu isi kuncinya." : "Tidak ada chat di backup ini yang bisa dibuka dengan kunci itu. Kuncinya tidak disimpan." };
            g.AturJenisKunci(Gudang.Kunci64);
            Gudang.KunciSesi.RemoveAll(k => k.SequenceEqual(kunci));
            if (simpan) g.SimpanKunci(kunci);
            else
            {
                g.LupakanKunci(kunci);
                Gudang.KunciSesi.Add(kunci);
            }
            return new Hasil { Tanda = Tanda.Baik, Judul = simpan ? "Kunci cocok dan disimpan" : "Kunci cocok", Isi = Teks.Angka(cocok) + " versi chat bisa dibuka dengan kunci ini." + (simpan ? "" : " Kuncinya tidak disimpan, jadi diminta lagi setelah app ditutup.") };
        }

        /// <summary>Pemilik memutuskan sendiri bahwa versi ini yang benar. Database yang rusak tetap ditolak.</summary>
        public Hasil JadikanTerbaru(Gudang g, VersiChat v)
        {
            Lapor(0, "Mengetes versi itu…");
            gudang = g;
            var isi = Periksa(v.Folder);
            batal.ThrowIfCancellationRequested();
            Log.Tulis("Jadikan terbaru: " + isi.Uji + ", pesan " + isi.Pesan + " " + isi.Masalah);
            if (isi.Uji == Uji.Rusak)
                return new Hasil { Tanda = Tanda.Buruk, Judul = "Versi itu tidak bisa dipakai", Isi = Teks.Besar(isi.Masalah) + ". Chat terbaru tidak diubah." };
            string waVersi;
            g.GantiDatabase(v.Folder, Kolom(isi, g.BacaIsi(v).TryGetValue("wa_versi", out waVersi) ? waVersi : ""));
            return new Hasil { Tanda = Tanda.Baik, Judul = "Versi terbaru sudah diganti", Isi = "Yang tadinya terbaru sekarang ada di daftar versi." };
        }

        public static string Kalimat(Sambungan s)
        {
            switch (s)
            {
                case Sambungan.Mencari: return "Mencari HP…";
                case Sambungan.BelumDiizinkan: return "Lihat layar HP, tekan Izinkan";
                case Sambungan.LebihDariSatu: return "Ada lebih dari satu HP, cabut yang lain";
                case Sambungan.Bermasalah: return "HP kebaca tapi bermasalah, cabut lalu colok lagi";
                case Sambungan.Siap: return "HP tersambung";
                default: return "HP belum tersambung";
            }
        }

        // ================= KEMBALIKAN =================

        const string AwalanKiriman = "kiriman-";

        static bool DatabaseChat(FileHp f) { return Gudang.Utama(f.Jalur).StartsWith("Databases/msgstore"); }

        static bool Berisi(FileHp f) { return f.Ukuran > 0 && f.Nama != ".nomedia"; }

        /// <summary>Mengamankan isi HP sebelum dikosongkan. Hasilnya Baik hanya kalau semuanya, termasuk chat terakhir, sudah ada di laptop atau HP-nya memang kosong.</summary>
        public Hasil Amankan(Hp hp)
        {
            long mulai = Teks.KeUnix(DateTime.UtcNow);
            Lapor(0, "Mengecek WhatsApp di HP…");
            var isi = hp.DaftarFile(batal);
            if (!isi.Any(DatabaseChat) && hp.Info(batal).WaTerpasang && hp.BukaWhatsApp(batal) == Masuk.Belum)
            {
                hp.TutupWhatsApp(batal);
                int sisa = isi.Count(Berisi);
                Log.Tulis("Amankan: WhatsApp belum login, sisa file " + sisa);
                if (sisa == 0) return new Hasil { Tanda = Tanda.Baik, Judul = "HP masih kosong", Isi = "Tidak ada yang perlu diamankan." };
                return new Hasil
                {
                    Tanda = Tanda.Awas,
                    Judul = "WhatsApp belum login, tapi masih ada " + Teks.Angka(sisa) + " file",
                    Isi = "File itu sisa WhatsApp sebelumnya dan belum tentu ada di laptop. Lihat dulu di HP kalau ragu.",
                    Tanya = Teks.Angka(sisa) + " file itu boleh hilang"
                };
            }
            var h = Backup(hp, Jenis.Lengkap(), false);
            if (h.Tanda != Tanda.Baik) return h;
            long terakhir = hp.DaftarFile(batal).Where(f => Gudang.FileChat(f.Jalur)).Select(f => f.Waktu).DefaultIfEmpty(0).Max();
            if (mulai - terakhir > MenitBackupSegar * 60)
                return new Hasil
                {
                    Tanda = Tanda.Awas,
                    Judul = "Chat terbaru mungkin belum ikut",
                    Isi = "Yang tersalin adalah backup buatan WhatsApp dari " + Teks.Waktu(Teks.Unix(terakhir)) + ". Chat sesudah itu hilang kalau HP dikosongkan. Di HP buka WhatsApp > Setelan > Chat > Cadangan chat, tekan Cadangkan, tunggu selesai, lalu tekan Amankan sekarang lagi."
                };
            if (h.BelumDites)
                return new Hasil { Tanda = Tanda.Awas, Judul = "Chat sudah tersalin, tapi belum pernah dites", Isi = h.Isi + " Kalau ternyata tidak bisa dipulihkan, chat yang sekarang di HP hilang." };
            return h;
        }

        /// <summary>
        /// Memastikan WhatsApp utama memang kosong, supaya tidak pernah menimpa WhatsApp yang masih dipakai. WhatsApp di HP dibuka sebentar untuk dilihat layarnya.
        /// Sisa pengiriman yang terputus tidak dianggap isi, asalkan belum ada database chat.
        /// </summary>
        public Hasil CekKosong(Hp hp, Asal asal)
        {
            Lapor(0, "Mengecek WhatsApp di HP…");
            var isi = hp.DaftarFile(batal);
            var dariBackup = PerNama(Gudang.Daftar(asal.Gudang.WhatsApp));
            int chat = isi.Count(DatabaseChat);
            int asing = isi.Count(f => Berisi(f) && !f.Jalur.StartsWith("Databases/" + AwalanKiriman) && (!dariBackup.ContainsKey(f.Jalur) || dariBackup[f.Jalur].Ukuran != f.Ukuran));
            Log.Tulis("Cek kosong: " + isi.Count + " file, bukan dari backup " + asing + ", database " + chat);
            if (chat > 0 || asing > 300)
                return new Hasil { Tanda = Tanda.Buruk, Judul = "Belum kosong", Isi = "WhatsApp utama di HP ini masih berisi " + Teks.Angka(isi.Count) + " file. Kalau tadi sudah dihapus, mungkin yang terhapus WhatsApp yang lain. Ulangi lewat tombol buka halaman." };
            var info = hp.Info(batal);
            if (!info.WaTerpasang)
                return new Hasil { Tanda = Tanda.Buruk, Judul = "WhatsApp belum terpasang", Isi = "Pasang WhatsApp dari Play Store di HP, jangan login dulu, lalu cek lagi." };

            Lapor(0, "Membuka WhatsApp di HP untuk dilihat layarnya…");
            var masuk = hp.BukaWhatsApp(batal);
            info = hp.Info(batal);
            if (masuk == Masuk.TidakTahu && info.AkunWa == 0) masuk = Masuk.Belum;
            if (masuk == Masuk.Sudah)
                return new Hasil { Tanda = Tanda.Buruk, Judul = "WhatsApp masih login", Isi = "Hapus data dulu lewat tombol buka halaman, lalu cek lagi." };
            if (!info.FolderAda)
                return new Hasil { Tanda = Tanda.Buruk, Judul = "Folder WhatsApp belum terbentuk", Isi = "Restart HP, buka WhatsApp sampai muncul layar sambutan, lalu cek lagi." };
            if (masuk == Masuk.TidakTahu)
                return new Hasil { Tanda = Tanda.Awas, Judul = "Layar WhatsApp belum kelihatan", Isi = "Buka kunci layar HP lalu cek lagi. Kalau tetap begini, lihat sendiri layar WhatsApp di HP.", Tanya = "WhatsApp di HP menampilkan layar sambutan dan belum login", LayarTakDikenal = true };
            hp.TutupWhatsApp(batal);

            var perhatian = new List<string>();
            string dibuat;
            if (asing > 0) perhatian.Add("Masih ada " + Teks.Angka(asing) + " file di HP yang bukan dari backup ini. Yang namanya sama akan tertimpa.");
            if (asal.Gudang.BacaIsi(asal.Versi).TryGetValue("wa_versi", out dibuat) && LebihLama(info.VersiWa, dibuat))
                perhatian.Add("WhatsApp di HP ini versi " + info.VersiWa + ", backup-nya dibuat versi " + dibuat + ". Versi yang lebih lama bisa menolak backup yang lebih baru. Update lewat Play Store, lalu cek lagi.");
            if (perhatian.Count > 0)
                return new Hasil { Tanda = Tanda.Awas, Judul = "Sudah kosong, tapi lihat ini dulu", Isi = string.Join("\n", perhatian), Tanya = "Tidak apa-apa, lanjut" };
            return new Hasil { Tanda = Tanda.Baik, Judul = "Sudah kosong", Isi = "WhatsApp di HP ini kosong dan siap diisi." };
        }

        static bool LebihLama(string versi, string pembanding)
        {
            Version a, b;
            return Version.TryParse(versi, out a) && Version.TryParse(pembanding, out b) && a < b;
        }

        static List<FileHp> IsiKembali(Asal a)
        {
            var isi = Gudang.Daftar(a.Gudang.WhatsApp).Where(f => !Gudang.Abaikan(f.Jalur) && !f.Jalur.StartsWith("Databases/") && a.Isi.Contains(Jenis.Dari(f.Jalur))).ToList();
            isi.AddRange(IsiDatabase(a.Versi.Folder));
            return isi;
        }

        static IEnumerable<FileHp> IsiDatabase(string folderDb)
        {
            return Gudang.Daftar(folderDb).Select(f => new FileHp { Jalur = "Databases/" + f.Jalur, Ukuran = f.Ukuran, Waktu = f.Waktu }).Where(f => Gudang.FileChat(f.Jalur));
        }

        /// <param name="idHp">HP yang sudah dipastikan kosong; pengiriman ditolak kalau yang tersambung HP lain. Null kalau tidak perlu dijaga.</param>
        /// <param name="belumDites">Pemilik sudah setuju mengirim backup yang isinya belum bisa dites.</param>
        public Hasil Kirim(Hp hp, Asal asal, string idHp, bool belumDites) { return Terjaga(() => JalankanKirim(hp, asal, idHp, belumDites)); }

        Hasil JalankanKirim(Hp hp, Asal asal, string idHp, bool belumDites)
        {
            var jam = Stopwatch.StartNew();
            gudang = asal.Gudang;
            string folderDb = asal.Versi.Folder;
            Log.Tulis("== Kirim ke HP dimulai, database dari " + Path.GetFileName(Path.GetDirectoryName(folderDb)) + "\\" + Path.GetFileName(folderDb) + ", isi " + Jenis.Tulis(asal.Isi));
            var info = hp.Info(batal);
            if (idHp != null && info.Id != idHp) throw new Gangguan("HP yang tersambung bukan HP yang tadi dicek. Kembali ke langkah 3 untuk HP ini.");

            Lapor(0, "Mengetes backup sebelum dikirim…");
            var tes = Periksa(folderDb);
            if (tes.Uji == Uji.Rusak) throw new Gangguan("Backup yang dipilih tidak layak dikirim: " + tes.Masalah + ". Pilih versi lain.");
            if (tes.Uji == Uji.BelumBisa && !belumDites) throw new Gangguan("Isi backup ini belum bisa dipastikan: " + tes.Masalah + ". Pilih versi lain, atau isi kuncinya di Daftar backup.");

            var isi = IsiKembali(asal);
            var db = isi.Where(f => Gudang.FileChat(f.Jalur)).OrderBy(f => f.Nama.StartsWith("msgstore.db")).ToList(); // database dasar paling akhir
            long total = isi.Sum(f => f.Ukuran);
            // File yang sudah terkirim pada percobaan sebelumnya tidak dihitung lagi.
            var diHp = PerNama(hp.DaftarFile(batal));
            TolakCadanganLain(hp, diHp.Values, folderDb);
            // WhatsApp butuh ruang tambahan untuk membuka database chat waktu memulihkan.
            long butuh = isi.Where(f => !diHp.ContainsKey(f.Jalur) || diHp[f.Jalur].Ukuran != f.Ukuran).Sum(f => f.Ukuran) + (1L << 30) + 6 * db.Sum(f => f.Ukuran);
            if (info.RuangKosong < butuh)
                throw new Gangguan("Ruang di HP kurang. Butuh " + Teks.Ukuran(butuh) + ", yang kosong " + Teks.Ukuran(info.RuangKosong) + ". Kosongkan HP, atau kirim lebih sedikit jenis isi.");

            foreach (var folder in isi.Select(f => f.Folder).Distinct().Select((f, i) => new { f, i }).GroupBy(x => x.i / 100, x => x.f))
            {
                var k = hp.Shell("mkdir -p " + string.Join(" ", folder.Select(f => Hp.Petik(hp.Gabung(f)))), 60, batal);
                if (k.Kode != 0)
                {
                    Log.Tulis("mkdir: " + k.Galat.Trim());
                    throw new Gangguan("Folder di HP tidak bisa dibuat. Restart HP, buka WhatsApp sampai layar sambutan, lalu coba lagi.");
                }
            }

            var gagal = new ConcurrentBag<string>();
            Kerjakan(0, isi.Except(db).ToList(), (p, tmp) => KirimPaket(hp, p, f => gudang.Lokal(f.Jalur), gagal));
            if (!gagal.IsEmpty) throw new Gangguan(Teks.Angka(gagal.Count) + " file gagal disalin ke HP. Tekan mulai lagi; yang sudah masuk tidak diulang.");

            // Database paling akhir dan dengan nama sementara: kalau proses putus di tengah, WhatsApp belum melihat ada backup yang setengah jadi.
            Lapor(0, "Menyalin database chat…", 1);
            KirimPaket(hp, db.Select(f => new FileHp { Jalur = "Databases/" + AwalanKiriman + f.Nama, Ukuran = f.Ukuran, Waktu = f.Waktu }).ToList(), f => Path.Combine(folderDb, f.Nama.Substring(AwalanKiriman.Length)), gagal);
            if (!gagal.IsEmpty) throw new Gangguan("Database chat gagal disalin ke HP. Tekan mulai lagi; yang sudah masuk tidak diulang.");
            TolakCadanganLain(hp, hp.DaftarFile(batal), folderDb);
            var pindah = hp.Shell(string.Join(" && ", db.Select(f => "mv -f " + Hp.Petik(hp.Gabung("Databases/" + AwalanKiriman + f.Nama)) + " " + Hp.Petik(hp.Gabung(f.Jalur)))), 60, batal);
            if (pindah.Kode != 0) Log.Tulis("mv: " + pindah.Galat.Trim());

            diHp = PerNama(hp.DaftarFile(batal));
            int hilang = isi.Count(f => !diHp.ContainsKey(f.Jalur) || diHp[f.Jalur].Ukuran != f.Ukuran);
            Log.Tulis("== Kirim selesai dalam " + (int)jam.Elapsed.TotalSeconds + " detik, " + isi.Count + " file, tidak cocok " + hilang);
            if (hilang > 0) throw new Gangguan(Teks.Angka(hilang) + " file belum cocok di HP. Tekan mulai lagi; yang sudah masuk tidak diulang.");
            int fileLama = Gudang.Daftar(gudang.FileLama).Count;
            return new Hasil
            {
                Tanda = Tanda.Baik,
                Judul = "Semua sudah di HP",
                Isi = Jenis.Kalimat(isi.Select(f => Jenis.Dari(f.Jalur)).Distinct().ToList()) + ", " + Teks.Angka(isi.Count) + " file, " + Teks.Ukuran(total) + ". Semuanya sudah dicocokkan."
                    + (fileLama == 0 ? "" : " " + Teks.Angka(fileLama) + " file lama yang namanya sudah dipakai file lain tidak ikut, dan tetap ada di laptop."),
                Kunci = tes.Kunci
            };
        }

        /// <summary>Database chat yang sudah ada di HP hanya boleh ditimpa kalau isinya persis yang sedang dikirim.</summary>
        void TolakCadanganLain(Hp hp, IEnumerable<FileHp> diHp, string folderDb)
        {
            var punya = diHp.Where(f => f.Jalur.StartsWith("Databases/msgstore")).Select(f => f.Nama).ToList();
            if (punya.Count == 0) return;
            var sidik = hp.Md5("Databases", punya, batal);
            foreach (var nama in punya)
            {
                string lokal = Path.Combine(folderDb, nama), s;
                if (!File.Exists(lokal) || !sidik.TryGetValue(nama, out s) || Gudang.Md5(lokal) != s)
                    throw new Gangguan("HP ini punya backup chat lain, jadi pengiriman dihentikan supaya tidak tertimpa. Kembali ke langkah 3 dan cek lagi.");
            }
        }

        void KirimPaket(Hp hp, List<FileHp> paket, Func<FileHp, string> asal, ConcurrentBag<string> gagal)
        {
            string folder = paket[0].Folder;
            var sidik = paket.ToDictionary(f => f.Nama, f => Gudang.Md5(asal(f)));
            for (int coba = 0; ; coba++)
            {
                var diHp = hp.Md5(folder, sidik.Keys, batal);
                var sisa = paket.Where(f => !diHp.ContainsKey(f.Nama) || diHp[f.Nama] != sidik[f.Nama]).ToList();
                if (sisa.Count == 0) return;
                if (!hp.Tersambung(batal))
                {
                    Log.Tulis("HP terputus, menunggu");
                    Lapor(0, "Kabel terlepas. Colok lagi, nanti lanjut sendiri…");
                    hp.TungguTersambung(300, batal);
                    coba = -1;
                    continue;
                }
                if (coba == Percobaan)
                {
                    foreach (var f in sisa) gagal.Add(f.Jalur);
                    Log.Tulis("Tidak terkirim " + sisa.Count + " file ke " + folder);
                    return;
                }
                // Nama yang sama dan cukup pendek dikirim sekaligus; sisanya satu per satu.
                var rombongan = sisa.Where(f => asal(f).Length < BatasJalur && Path.GetFileName(asal(f)) == f.Nama).ToList();
                if (rombongan.Count > 0) CatatKirim(hp.Perintah(new[] { "push" }.Concat(rombongan.Select(asal)).Concat(new[] { hp.Gabung(folder) + "/" }), BatasWaktu(sisa), batal));
                foreach (var f in sisa.Except(rombongan))
                {
                    string dari = asal(f);
                    if (dari.Length < BatasJalur) { CatatKirim(hp.Perintah(new[] { "push", dari, hp.Gabung(f.Jalur) }, BatasWaktu(sisa), batal)); continue; }
                    Directory.CreateDirectory(gudang.Sementara);
                    string singkat = Path.Combine(gudang.Sementara, "k" + Guid.NewGuid().ToString("N"));
                    File.Copy(Gudang.Panjang(dari), singkat);
                    try { CatatKirim(hp.Perintah(new[] { "push", singkat, hp.Gabung(f.Jalur) }, BatasWaktu(sisa), batal)); }
                    finally { File.Delete(singkat); }
                }
            }
        }

        static void CatatKirim(Keluaran k)
        {
            if (k.Kode != 0) Log.Tulis("adb push: " + (k.Galat + k.Isi).Trim().Split('\n').Last());
        }
    }
}
