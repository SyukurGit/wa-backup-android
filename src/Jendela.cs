using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace WaBackup
{
    /// <summary>Jendela utama: status HP, halaman Backup, Cek, dan Bantuan. Halaman lain ada di HalamanDaftar.cs, LangkahKembali.cs, HalamanSetelan.cs, dan Persiapan.cs.</summary>
    class Jendela
    {
        static readonly string[] CaraSambung =
        {
            "Colok HP ke laptop pakai kabel data, lalu buka kunci layarnya.",
            "Nyalakan USB debugging di HP: **Setelan > Opsi pengembang > USB debugging**. Di Xiaomi letaknya di dalam **Setelan tambahan**.",
            "Opsi pengembang belum ada? Buka **Setelan > Tentang ponsel**, lalu ketuk **Nomor versi** 7 kali. Di Xiaomi namanya **Versi OS**, di Samsung ada di dalam **Informasi perangkat lunak**.",
            "Kalau HP bertanya “Izinkan USB debugging?”, tekan **Izinkan**."
        };

        public readonly Window W;
        public readonly Rak Rak;
        public Gudang Gudang;   // backup milik HP yang tersambung, null kalau belum pernah dibuat
        public InfoHp Info;     // null selama HP belum selesai dibaca
        public Hp Hp;
        public Sambungan Keadaan = Sambungan.Mencari;
        public bool Sibuk { get { return kerja != null; } }

        readonly LangkahKembali kembali;
        readonly HalamanDaftar daftar;
        readonly HalamanSetelan setelan;
        readonly Persiapan siap;
        readonly PilihIsi pilih;
        readonly DispatcherTimer hitungMundur = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        CancellationTokenSource kerja;
        RincianHp rincian;      // isi WhatsApp di HP, null selama masih dihitung
        int sisaDetik;
        bool sudahOtomatis, memantau;

        public Jendela(Rak rak)
        {
            Rak = rak;
            W = Rupa.BukaJendela();
            pilih = new PilihIsi(W, "Yang ikut dibackup");
            pilih.Berubah += () => { BatalOtomatis(); TulisRincian(); };
            Cari<StackPanel>("PanelIsi").Children.Add(pilih.Panel);
            kembali = new LangkahKembali(this);
            daftar = new HalamanDaftar(this);
            setelan = new HalamanSetelan(this);
            siap = new Persiapan(this);

            Menu("MenuBackup", "HalBackup", () => { });
            Menu("MenuDaftar", "HalDaftar", daftar.Tampil);
            Menu("MenuCek", "HalCek", () => { });
            Menu("MenuKembali", "HalKembali", kembali.Tampil);
            Menu("MenuSetelan", "HalSetelan", setelan.Buka);
            Menu("MenuBantuan", "HalBantuan", () => { });

            Cari<Button>("TombolBackup").Click += (s, e) => Backup();
            Cari<Button>("TombolBatal").Click += (s, e) => { if (Sibuk) kerja.Cancel(); else BatalOtomatis(); };
            Cari<Button>("TombolLihat").Click += (s, e) => Pindah("MenuDaftar");
            Cari<Button>("TombolCek").Click += (s, e) => Cek();
            Cari<Button>("TombolLaporan").Click += (s, e) => BuatLaporan();
            Cari<Button>("TombolLapor").Click += (s, e) => Buka(Program.Halaman + "/issues", "");
            Cari<Button>("TombolPanduan").Click += (s, e) => Buka("notepad.exe", "\"" + System.IO.Path.Combine(Setelan.FolderApp, "PANDUAN.md") + "\"");

            var otomatis = Cari<CheckBox>("Otomatis");
            otomatis.IsChecked = Setelan.Nyala(Setelan.Otomatis, true);
            Rupa.SaatDicentang(otomatis, ya =>
            {
                Setelan.Simpan(Setelan.Otomatis, ya ? "ya" : "tidak");
                if (!ya) BatalOtomatis();
            });
            hitungMundur.Tick += (s, e) => { if (--sisaDetik > 0) TampilHitungan(); else { hitungMundur.Stop(); Backup(); } };

            Cari<StackPanel>("PanelSambung").Children.Add(Rupa.Urutan(CaraSambung));
            Cari<StackPanel>("BantuanSambung").Children.Add(Rupa.Urutan(CaraSambung.Concat(new[]
            {
                "Masih tidak kebaca? Ganti kabel atau lubang USB. Sebagian kabel cuma bisa buat ngecas.",
                "Tetap tidak bisa? Restart HP, colok lagi, dan tutup app lain yang memakai USB debugging, misalnya emulator."
            }).ToArray()));
            BuatTahap();
            TampilRingkasan();
            AturTombol();

            var log = Cari<TextBox>("KotakLog");
            Log.Baris += b => W.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (log.LineCount > 400) log.Clear();
                log.AppendText(b + "\n");
                log.ScrollToEnd();
            }));
            W.Closing += SaatDitutup;
            W.Loaded += (s, e) => SiapBerubah();
        }

        public int Jalankan()
        {
            var app = new Application();
            // Satu halaman yang gagal dimuat tidak boleh menutup app di tengah backup atau pengembalian.
            app.DispatcherUnhandledException += (s, e) =>
            {
                e.Handled = true;
                Log.Tulis("Kesalahan tampilan: " + e.Exception);
                MessageBox.Show(W, "Ada bagian layar yang gagal dimuat. Pindah halaman lalu kembali lagi. Kalau tetap begini, buat laporan di menu Bantuan.", Program.Nama, MessageBoxButton.OK, MessageBoxImage.Warning);
            };
            return app.Run(W);
        }

        public T Cari<T>(string nama) where T : class { return (T)W.FindName(nama); }

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cara);

        public static void TampilkanYangSudahAda()
        {
            var ini = Process.GetCurrentProcess();
            foreach (var p in Process.GetProcessesByName(ini.ProcessName))
                if (p.Id != ini.Id && p.MainWindowHandle != IntPtr.Zero) { ShowWindow(p.MainWindowHandle, 9); SetForegroundWindow(p.MainWindowHandle); }
        }

        void Menu(string menu, string halaman, Action tampil)
        {
            Cari<RadioButton>(menu).Checked += (s, e) =>
            {
                foreach (var h in new[] { "HalBackup", "HalDaftar", "HalCek", "HalKembali", "HalSetelan", "HalBantuan" })
                    Cari<FrameworkElement>(h).Visibility = h == halaman ? Visibility.Visible : Visibility.Collapsed;
                if (halaman != "HalBackup") BatalOtomatis();
                tampil();
            };
        }

        public void Pindah(string menu) { Cari<RadioButton>(menu).IsChecked = true; }

        bool Terbuka(string menu) { return Cari<RadioButton>(menu).IsChecked == true; }

        void Terlihat(string nama, bool ya) { Cari<FrameworkElement>(nama).Visibility = ya ? Visibility.Visible : Visibility.Collapsed; }

        public void Kembalikan(Gudang g)
        {
            if (!Sibuk) kembali.Mulai(g); // pemulihan yang sedang berjalan tidak boleh direset
            Pindah("MenuKembali");
        }

        /// <summary>Pemulihan yang sedang disiapkan ikut pindah ke nama barunya, bukan diam-diam memakai backup lain.</summary>
        public void NamaDiganti(Gudang lama, Gudang baru) { kembali.NamaDiganti(lama, baru); }

        public void Buka(string app, string isi)
        {
            try { Process.Start(app, isi); }
            catch (Win32Exception e) { Log.Tulis("Tidak bisa membuka " + app + ": " + e.Message); }
        }

        void SaatDitutup(object s, CancelEventArgs e)
        {
            if (!Sibuk) return;
            if (MessageBox.Show(W, "Proses masih berjalan. Tutup sekarang?\n\nYang sudah tersalin tidak hilang dan bisa dilanjutkan nanti.", Program.Nama, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) e.Cancel = true;
            else if (Sibuk) kerja.Cancel(); // prosesnya bisa saja selesai selama pertanyaan ini terbuka
        }

        public void Batalkan() { if (Sibuk) kerja.Cancel(); }

        /// <summary>Dipanggil saat app dibuka dan setiap kali folder backup atau adb berubah.</summary>
        public void SiapBerubah()
        {
            foreach (var m in new[] { "MenuDaftar", "MenuCek", "MenuKembali" }) Cari<RadioButton>(m).IsEnabled = Rak.Siap;
            if (!Adb.Ada) Cari<TextBlock>("NamaHp").Text = "HP belum dibaca";
            else if (!memantau)
            {
                memantau = true;
                Cari<TextBlock>("NamaHp").Text = Mesin.Kalimat(Keadaan);
                new Pemantau(Program.SeriHp, (k, id) => W.Dispatcher.BeginInvoke(new Action(() => KabarHp(k, id))));
            }
            SegarkanGudang();
            if (Info == null) return;
            pilih.Atur(Gudang == null ? Jenis.Lengkap() : Gudang.Pilihan());
            MuatRincian(Hp);
        }

        // ---- HP ----

        async void KabarHp(Sambungan k, string id)
        {
            Keadaan = k;
            Hp = id == null ? null : new Hp(id, Program.FolderHp);
            Info = null;
            Gudang = null;
            rincian = null;
            Cari<Ellipse>("LampuHp").Fill = Rupa.Warna(k == Sambungan.Siap ? "Baik" : k == Sambungan.TidakAda || k == Sambungan.Mencari ? "redup" : "Awas");
            Cari<TextBlock>("NamaHp").Text = Mesin.Kalimat(k);
            Cari<TextBlock>("RincianHp").Text = k == Sambungan.Siap ? "Membaca…" : k == Sambungan.TidakAda ? "Colok pakai kabel data" : "";
            if (hitungMundur.IsEnabled) { hitungMundur.Stop(); sudahOtomatis = false; }
            if (k != Sambungan.Siap && !Sibuk) sudahOtomatis = false;
            HpBerubah();
            if (Hp == null) return;

            var hp = Hp;
            try
            {
                var i = await Task.Run(() => hp.Info(CancellationToken.None));
                if (hp != Hp) return;
                Info = i;
                SegarkanGudang();
                Cari<TextBlock>("RincianHp").Text = "Tersambung" + (i.Baterai >= 0 ? ", baterai " + i.Baterai + "%" : "") + "\n" + (i.WaTerpasang ? "WhatsApp " + (i.BackupAda ? "siap" : "belum punya backup") : "WhatsApp tidak terpasang");
                kembali.HpDikenali(i.Id);
                pilih.Atur(Gudang == null ? Jenis.Lengkap() : Gudang.Pilihan());
                HpBerubah();
                // HP yang baru pertama kali dicolok tidak pernah dibackup sendiri; pemiliknya memilih dulu isinya.
                if (Cari<CheckBox>("Otomatis").IsChecked == true && !sudahOtomatis && !Sibuk && i.BackupAda && Gudang != null && Gudang.Nilai(Gudang.BacaCatatan(), "waktu_backup") > 0 && Terbuka("MenuBackup"))
                {
                    sudahOtomatis = true;
                    sisaDetik = 5;
                    hitungMundur.Start();
                    TampilHitungan();
                }
                MuatRincian(hp);
            }
            catch (Gangguan g) { if (hp == Hp) Cari<TextBlock>("RincianHp").Text = g.Message; }
        }

        void HpBerubah()
        {
            AturTombol();
            if (Sibuk) return;
            TampilRingkasan();
            if (Terbuka("MenuDaftar")) daftar.Tampil();
        }

        /// <summary>Dipanggil setelah daftar backup berubah, misalnya sesudah backup pertama atau ganti nama.</summary>
        public void SegarkanGudang()
        {
            Gudang = Info == null ? null : Rak.Untuk(Info.Id);
            if (Info != null) Cari<TextBlock>("NamaHp").Text = Gudang == null ? Info.Nama : Gudang.Nama;
            if (!Sibuk) TampilRingkasan();
        }

        /// <summary>Menghitung isi HP per jenis di belakang layar, supaya ukuran tiap pilihan kelihatan.</summary>
        async void MuatRincian(Hp hp)
        {
            rincian = null;
            TulisRincian();
            if (!Info.BackupAda) return;
            var g = Gudang;
            try
            {
                var r = await Task.Run(() => Mesin.Rincian(hp, g, CancellationToken.None));
                if (hp != Hp) return;
                rincian = r;
                TulisRincian();
            }
            catch (Gangguan) { } // HP dicabut waktu dihitung; pemantau sudah mengabarkannya
        }

        void TulisRincian()
        {
            var r = rincian;
            pilih.Tulis(k => r == null ? "" : r.Semua[k].Jumlah == 0 ? "Tidak ada" : Teks.Angka(r.Semua[k].Jumlah) + " file, " + Teks.Ukuran(r.Semua[k].Ukuran));
            if (r == null) { pilih.Kaki = "Menghitung isi HP…"; return; }
            var baru = pilih.Terpilih.Select(k => r.Baru[k]).ToList();
            string kaki = baru.Sum(b => b.Jumlah) == 0 ? "Tidak ada file baru. " : "Yang akan disalin " + Teks.Angka(baru.Sum(b => b.Jumlah)) + " file, " + Teks.Ukuran(baru.Sum(b => b.Ukuran)) + ". ";
            var kapan = Teks.Unix(r.WaktuChat);
            bool lama = DateTime.Now - kapan > TimeSpan.FromHours(48);
            pilih.Kaki = kaki + "Chat-nya sampai backup terakhir buatan WhatsApp, " + Teks.Waktu(kapan) + "." + (lama ? " Supaya chat terbaru ikut, tekan Cadangkan dulu di WhatsApp: Setelan > Chat > Cadangan chat." : "");
        }

        void AturTombol()
        {
            Cari<Button>("TombolBackup").IsEnabled = Info != null && !Sibuk;
            Cari<Button>("TombolCek").IsEnabled = !Sibuk;
            Cari<Button>("TombolLaporan").IsEnabled = !Sibuk;
            kembali.AturTombol();
        }

        // ---- menjalankan pekerjaan di belakang layar ----

        /// <summary>Semua pekerjaan berat lewat sini: satu per satu, bisa dibatalkan, dan kesalahannya selalu jadi kalimat yang jelas.</summary>
        public async Task<Hasil> Proses(Func<Mesin, Hasil> tugas, Action<Kemajuan> lapor)
        {
            if (Sibuk) return new Hasil { Tanda = Tanda.Awas, Judul = "Masih ada proses lain", Isi = "Tunggu sampai selesai dulu." };
            hitungMundur.Stop();
            kerja = new CancellationTokenSource();
            AturTombol();
            try
            {
                var mesin = new Mesin(Rak, k => W.Dispatcher.BeginInvoke(new Action(() => { if (Sibuk) lapor(k); })), kerja.Token);
                return await Task.Run(() => tugas(mesin));
            }
            catch (OperationCanceledException)
            {
                Log.Tulis("Dibatalkan pengguna");
                return new Hasil { Tanda = Tanda.Awas, Judul = "Dibatalkan", Isi = "Yang sudah tersalin tetap disimpan dan tidak diulang nanti." };
            }
            catch (Gangguan g)
            {
                Log.Tulis("Gagal: " + g.Message);
                return new Hasil { Tanda = Tanda.Buruk, Judul = "Belum berhasil", Isi = g.Message };
            }
            catch (Exception e)
            {
                Log.Tulis("Kesalahan tak terduga: " + e);
                // Penyebab tersering di Windows: foldernya sedang terbuka di Explorer atau dipindai antivirus.
                bool dipakai = e is UnauthorizedAccessException || e is IOException;
                return new Hasil { Tanda = Tanda.Buruk, Judul = dipakai ? "Ada file yang tidak bisa dibuka" : "Ada kesalahan", Isi = (dipakai ? "Mungkin sedang dipakai program lain, atau disknya penuh. Tutup jendela folder backup, lalu ulangi. Rinciannya: " : "") + e.Message + "\nBackup lama di laptop tidak diubah. Buat laporan di menu Bantuan kalau masih begini." };
            }
            finally
            {
                kerja.Dispose();
                kerja = null;
                AturTombol();
            }
        }

        // ---- halaman Backup ----

        void TampilRingkasan()
        {
            bool perlu = siap.Perlu;
            Terlihat("PanelSiap", perlu);
            Terlihat("Otomatis", !perlu);
            if (perlu)
            {
                foreach (var n in new[] { "PanelProses", "PanelSambung", "PanelIsi", "TombolBatal", "TombolLihat", "TombolBackup" }) Terlihat(n, false);
                TampilBackup(siap.Judul, siap.Isi, "teks");
                siap.Tampil();
                return;
            }
            string judul, isi;
            if (Hp == null)
            {
                var terakhir = Rak.Semua().FirstOrDefault(g => Gudang.Nilai(g.BacaCatatan(), "waktu_backup") > 0);
                judul = Keadaan == Sambungan.Mencari ? "Mencari HP…" : Keadaan == Sambungan.TidakAda ? "Sambungkan HP untuk backup" : Mesin.Kalimat(Keadaan);
                isi = terakhir == null ? "Bisa HP Android apa saja. Tiap HP dapat backup sendiri." : "Backup terakhir: " + terakhir.Nama + ", " + Teks.Waktu(Teks.Unix(Gudang.Nilai(terakhir.BacaCatatan(), "waktu_backup"))) + ".";
            }
            else if (Info == null) { judul = "Membaca HP…"; isi = "Biarkan layar HP terbuka."; }
            else if (!Info.WaTerpasang) { judul = Info.Nama; isi = "WhatsApp tidak terpasang di HP ini."; }
            else if (!Info.BackupAda) { judul = Info.Nama; isi = "WhatsApp di HP ini belum punya backup. Di HP buka WhatsApp > Setelan > Chat > Cadangan chat, tekan Cadangkan, lalu colok ulang."; }
            else if (Gudang == null) { judul = "HP baru: " + Info.Nama; isi = "Pilih isinya, lalu tekan Backup sekarang. HP ini dapat backup sendiri, tidak tercampur dengan HP lain."; }
            else
            {
                var c = Gudang.BacaCatatan();
                long waktu = Gudang.Nilai(c, "waktu_backup");
                judul = Gudang.Nama;
                isi = waktu == 0 ? "Backup sebelumnya belum selesai. Yang sudah tersalin tidak diulang."
                    : "Backup terakhir " + Teks.Waktu(Teks.Unix(waktu)) + ". " + Gudang.KalimatChat() + ". " + Teks.Angka(Gudang.Nilai(c, "jumlah_file")) + " file, " + Teks.Ukuran(Gudang.Nilai(c, "ukuran_total")) + ".";
            }
            TampilBackup(judul, isi, "teks");
            Terlihat("PanelProses", false);
            Terlihat("PanelSambung", Hp == null && Keadaan != Sambungan.Mencari);
            Terlihat("PanelIsi", Info != null && Info.BackupAda);
            Terlihat("TombolBatal", false);
            Terlihat("TombolLihat", false);
            Terlihat("TombolBackup", Info != null && Info.BackupAda);
        }

        void TampilBackup(string judul, string isi, string warna)
        {
            Cari<TextBlock>("JudulBackup").Text = judul;
            Cari<TextBlock>("JudulBackup").Foreground = Rupa.Warna(warna);
            Cari<TextBlock>("IsiBackup").Text = isi;
        }

        void TampilHitungan()
        {
            TampilRingkasan();
            TampilBackup("Backup mulai dalam " + sisaDetik + "…", Gudang.Nama + " sudah tersambung. Biarkan saja, atau ubah centangnya kalau mau pilih isi yang lain.", "teks");
            Terlihat("TombolBatal", true);
            Terlihat("TombolBackup", false);
        }

        void BatalOtomatis()
        {
            if (!hitungMundur.IsEnabled) return;
            hitungMundur.Stop();
            TampilRingkasan();
        }

        void BuatTahap()
        {
            var d = Cari<StackPanel>("DaftarTahap");
            foreach (var t in Mesin.TahapBackup)
            {
                var b = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
                var ikon = Rupa.TeksIkon("\uEA3A", Rupa.Warna("redup"), 15);
                ikon.Width = 28;
                b.Children.Add(ikon);
                b.Children.Add(new TextBlock { Text = t });
                d.Children.Add(b);
            }
        }

        /// <param name="gagal">Tahap "sekarang" berhenti di situ, bukan sedang jalan.</param>
        void TandaiTahap(int sekarang, bool gagal)
        {
            var d = Cari<StackPanel>("DaftarTahap");
            for (int i = 0; i < d.Children.Count; i++)
            {
                var b = (StackPanel)d.Children[i];
                var ikon = (TextBlock)b.Children[0];
                var nama = (TextBlock)b.Children[1];
                ikon.Text = i < sekarang ? "\uE73E" : i > sekarang ? "\uEA3A" : gagal ? "\uE711" : "\uE72A";
                ikon.Foreground = Rupa.Warna(i > sekarang ? "redup" : i == sekarang && gagal ? "Buruk" : "aksen");
                nama.Foreground = Rupa.Warna(i > sekarang ? "redup" : "teks");
                nama.FontWeight = i == sekarang ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }

        async void Backup()
        {
            var hp = Hp;
            if (hp == null || Info == null || Sibuk) return;
            sudahOtomatis = true;
            var isi = pilih.Terpilih;
            TampilBackup("Sedang backup " + (Gudang == null ? Info.Nama : Gudang.Nama) + "…", "Jangan cabut kabelnya dulu. HP tetap bisa dipakai.", "teks");
            Terlihat("PanelSambung", false);
            Terlihat("PanelIsi", false);
            Terlihat("PanelProses", true);
            Terlihat("TombolBackup", false);
            Terlihat("TombolLihat", false);
            Terlihat("TombolBatal", true);
            var batang = Cari<Rectangle>("BatangBackup");
            Rupa.Isi(batang, 0);
            TandaiTahap(0, false);
            int tahap = 0;
            var h = await Proses(m => m.Backup(hp, isi), k =>
            {
                tahap = k.Tahap;
                TandaiTahap(tahap, false);
                Rupa.Isi(batang, (k.Tahap + Math.Max(0, k.Bagian)) / Mesin.TahapBackup.Length);
                Cari<TextBlock>("KalimatBackup").Text = k.Kalimat;
            });
            SegarkanGudang();
            TampilBackup(h.Judul, h.Isi + (h.Tanda == Tanda.Baik ? " Kabel sudah boleh dicabut." : ""), h.Tanda.ToString());
            TandaiTahap(h.Tanda == Tanda.Buruk || h.Judul == "Dibatalkan" ? tahap : Mesin.TahapBackup.Length, true);
            Rupa.Isi(batang, (double)tahap / Mesin.TahapBackup.Length);
            Cari<TextBlock>("KalimatBackup").Text = "";
            Terlihat("PanelProses", Hp != null && (h.Tanda == Tanda.Buruk || h.Judul == "Dibatalkan"));
            Terlihat("TombolLihat", Gudang != null);
            Cari<Button>("TombolLihat").Content = h.PerluKunci ? "Isi kunci" : "Lihat di Daftar backup";
            if (Gudang != null) daftar.Pilih(Gudang, h.PerluKunci);
            if (Hp != null && Info != null) MuatRincian(Hp);
            if (Terbuka("MenuDaftar")) daftar.Tampil();
        }

        // ---- halaman Cek dan Bantuan ----

        async void Cek()
        {
            var hp = Hp;
            var keadaan = Keadaan;
            var daftarCek = Cari<StackPanel>("DaftarCek");
            var kalimat = Cari<TextBlock>("KalimatCek");
            List<Butir> butir = null;
            var h = await Proses(m =>
            {
                butir = m.Cek(hp, keadaan);
                return new Hasil { Tanda = butir.Max(b => b.Tanda) };
            }, k => kalimat.Text = k.Kalimat);
            daftarCek.Children.Clear();
            if (butir == null) { daftarCek.Children.Add(Rupa.Kotak(h.Tanda, h.Judul, h.Isi)); kalimat.Text = ""; return; }
            daftarCek.Children.Add(Rupa.Daftar(butir));
            int masalah = butir.Count(b => b.Tanda != Tanda.Baik);
            kalimat.Text = masalah == 0 ? "Semua baik" : masalah + " hal perlu dilihat";
        }

        async void BuatLaporan()
        {
            var hp = Hp;
            var keadaan = Keadaan;
            var kalimat = Cari<TextBlock>("KalimatLaporan");
            kalimat.Text = "Membuat laporan…";
            string jalur = null;
            var h = await Proses(m =>
            {
                jalur = Laporan.Buat(Rak, hp, keadaan);
                return new Hasil { Tanda = Tanda.Baik };
            }, k => { });
            kalimat.Text = jalur != null ? "Tersimpan: " + jalur : h.Isi;
            if (jalur != null) Buka("explorer.exe", "/select,\"" + jalur + "\"");
        }
    }
}
