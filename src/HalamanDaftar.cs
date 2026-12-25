using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace WaBackup
{
    /// <summary>Halaman Daftar backup: satu kartu per HP, lalu isi, versi chat, riwayat, dan kunci dari yang dipilih.</summary>
    class HalamanDaftar
    {
        const int BanyakRiwayat = 6;

        readonly Jendela j;
        readonly Panel kartu, rincian;
        string terpilih;      // folder backup yang sedang dilihat
        string formulir = ""; // "nama", "kunci", atau "versi" kalau isiannya sedang dibuka
        string calon;         // folder versi chat yang sedang ditanyakan mau dijadikan terbaru
        string ketikan;       // kunci yang salah ketik tidak perlu diketik ulang dari awal; null kalau belum pernah dicoba
        Hasil hasil;
        int muatan;           // hitungan isi yang datang terlambat untuk pilihan lama diabaikan

        public HalamanDaftar(Jendela j)
        {
            this.j = j;
            kartu = j.Cari<Panel>("KartuBackup");
            rincian = j.Cari<Panel>("RincianBackup");
        }

        public void Pilih(Gudang g, bool isiKunci)
        {
            terpilih = g.Folder;
            formulir = isiKunci ? "kunci" : "";
            hasil = null;
        }

        public void Tampil()
        {
            kartu.Children.Clear();
            rincian.Children.Clear();
            muatan++;
            var semua = j.Rak.Semua();
            if (semua.Count == 0)
            {
                rincian.Children.Add(Rupa.Kotak(Tanda.Awas, "Belum ada backup", "Sambungkan HP, lalu jalankan Backup. HP-nya akan muncul di sini."));
                return;
            }
            string milik = j.Gudang == null ? null : j.Gudang.Folder;
            var g = semua.FirstOrDefault(x => x.Folder == terpilih) ?? semua.FirstOrDefault(x => x.Folder == milik) ?? semua[0];
            terpilih = g.Folder;
            foreach (var x in semua)
            {
                var ini = x;
                var k = Rupa.Kartu(j.W, x, x.Folder == milik, "backup", x.Folder == g.Folder);
                k.Checked += (s, e) => { Pilih(ini, false); muatan++; rincian.Children.Clear(); Rincian(ini); };
                kartu.Children.Add(k);
            }
            Rincian(g);
        }

        async void Rincian(Gudang g)
        {
            var catatan = g.BacaCatatan();
            var kunci = g.Kunci();

            var tombol = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            tombol.Children.Add(Rupa.Tombol(j.W, "Kembalikan ke HP", Setelan.Nyala(Setelan.Kembalikan, false), () => j.Kembalikan(g)));
            tombol.Children.Add(Rupa.Tombol(j.W, "Buka folder", false, () => j.Buka("explorer.exe", "\"" + (Directory.Exists(g.WhatsApp) ? g.WhatsApp : g.Folder) + "\"")));
            tombol.Children.Add(Rupa.Tombol(j.W, "Ganti nama", false, () => BukaFormulir("nama")));
            string terkunci;
            bool tanpaKunci = catatan.TryGetValue("terkunci", out terkunci) && terkunci == "tidak";
            if (!tanpaKunci) tombol.Children.Add(Rupa.Tombol(j.W, kunci.Count > 0 || g.JenisKunci.Length > 0 ? "Ganti kunci" : "Isi kunci", false, () => BukaFormulir("kunci")));
            foreach (Button b in tombol.Children) b.Margin = new Thickness(0, 0, 10, 10);
            rincian.Children.Add(tombol);
            if (formulir == "nama") FormulirNama(g);
            if (formulir == "kunci") FormulirKunci(g);
            if (hasil != null) rincian.Children.Add(Rupa.Kotak(hasil.Tanda, hasil.Judul, hasil.Isi));

            string gagal = Gudang.Nilai(catatan, "file_gagal") > 0 ? " " + Teks.Angka(Gudang.Nilai(catatan, "file_gagal")) + " file belum tersalin pada backup terakhir." : "";
            var ringkas = Rupa.Tulisan(g.KalimatChat() + ". " + (tanpaKunci ? "Cadangan WhatsApp-nya tidak dikunci." : KalimatKunci(g.JenisKunci, kunci.Count > 0)) + gagal, "redup");
            ringkas.Margin = new Thickness(0, 6, 0, 0);
            rincian.Children.Add(ringkas);

            rincian.Children.Add(Rupa.Bagian("Isi backup"));
            var tempat = new ContentControl { Focusable = false, Content = TabelIsi(g, catatan, null) };
            rincian.Children.Add(tempat);
            TabelVersi(g);
            TabelRiwayat(g);

            int ini = muatan;
            List<FileHp> isi;
            try { isi = await Task.Run(() => Gudang.Daftar(g.WhatsApp)); }
            catch (IOException) { return; } // foldernya sedang diganti oleh backup yang berjalan; halaman ini dimuat ulang begitu selesai
            if (ini == muatan) tempat.Content = TabelIsi(g, catatan, isi);
        }

        static string KalimatKunci(string jenis, bool tersimpan)
        {
            if (jenis == Gudang.KunciSandi) return "Dikunci dengan kata sandi.";
            if (jenis == Gudang.KunciPasskey) return "Dikunci dengan passkey.";
            if (tersimpan) return "Kunci 64 digit tersimpan.";
            return jenis == Gudang.Kunci64 ? "Kunci 64 digit tidak disimpan." : "Belum diisi cara cadangannya dikunci.";
        }

        /// <param name="isi">Null selama masih dihitung.</param>
        Border TabelIsi(Gudang g, Dictionary<string, string> catatan, List<FileHp> isi)
        {
            var jumlah = isi == null ? null : Jenis.Hitung(isi);
            var baris = new List<object[]> { new object[] { "Jenis", "Jumlah", "Ukuran", "Terakhir diambil", "" } };
            foreach (var x in Jenis.Semua)
            {
                var n = jumlah == null ? null : jumlah[x.Kode];
                long kapan = Gudang.Diambil(catatan, x.Kode);
                baris.Add(new object[]
                {
                    x.Nama,
                    n == null ? "…" : x.Kode == Jenis.Chat && Gudang.Nilai(catatan, "pesan") > 0 ? Teks.Angka(Gudang.Nilai(catatan, "pesan")) + " pesan" : n.Jumlah == 0 ? "Tidak ada" : Teks.Angka(n.Jumlah) + " file",
                    n == null ? "…" : n.Jumlah == 0 ? "" : Teks.Ukuran(n.Ukuran),
                    kapan == 0 ? n != null && n.Jumlah > 0 ? "Belum lengkap" : "Tidak ikut dibackup" : Teks.Besar(Teks.Waktu(Teks.Unix(kapan))),
                    TombolLihat(g, x, isi)
                });
            }
            baris.Add(new object[] { "**Total**", isi == null ? "…" : Teks.Angka(isi.Count) + " file", isi == null ? "…" : Teks.Ukuran(isi.Sum(f => f.Ukuran)), "", "" });
            return Rupa.Tabel(new double[] { 0, 112, 78, 142, 62 }, baris);
        }

        /// <summary>Membuka folder yang paling banyak berisi jenis itu. Database chat terkunci, jadi tidak ada yang bisa dilihat di sana. Tombol yang tidak berlaku disembunyikan, bukan dibuang, supaya tinggi baris tidak berubah begitu hitungan selesai.</summary>
        Button TombolLihat(Gudang g, Jenis x, List<FileHp> isi)
        {
            var ramai = isi == null || x.Kode == Jenis.Chat ? null
                : isi.Where(f => Jenis.Dari(f.Jalur) == x.Kode).GroupBy(f => string.Join("/", f.Folder.Split('/').Take(2))).OrderByDescending(f => f.Count()).FirstOrDefault();
            var b = Rupa.TombolKecil(j.W, "Lihat", () => j.Buka("explorer.exe", "\"" + g.Lokal(ramai.Key) + "\""));
            b.Margin = new Thickness(0);
            b.HorizontalAlignment = HorizontalAlignment.Right;
            b.Visibility = ramai == null ? Visibility.Hidden : Visibility.Visible;
            AutomationProperties.SetName(b, "Lihat " + x.Nama);
            return b;
        }

        void TabelVersi(Gudang g)
        {
            var versi = g.PilihanVersi();
            if (versi.Count == 0) return;
            rincian.Children.Add(Rupa.Bagian("Versi chat"));
            var baris = new List<object[]> { new object[] { "Dibuat WhatsApp", "Isi", "" } };
            foreach (var v in versi)
            {
                var ini = v;
                object aksi = "";
                if (!v.Terbaru)
                {
                    var b = Rupa.TombolKecil(j.W, "Jadikan terbaru", () => { formulir = ""; calon = ini.Folder; BukaFormulir("versi"); });
                    b.Margin = new Thickness(0);
                    b.HorizontalAlignment = HorizontalAlignment.Right;
                    b.IsEnabled = !j.Sibuk;
                    aksi = b;
                }
                string isi = v.Pesan > 0 ? Teks.Angka(v.Pesan) + " pesan" + (v.PerluDicek ? ", perlu dicek" : "") : v.PerluDicek ? "Perlu dicek" : "Belum dites";
                baris.Add(new object[] { v.Nama, isi, aksi });
            }
            rincian.Children.Add(Rupa.Tabel(new double[] { 0, 210, 140 }, baris));
            var dipilih = versi.FirstOrDefault(v => !v.Terbaru && v.Folder == calon);
            if (formulir == "versi" && dipilih != null) TanyaVersi(g, dipilih);
        }

        void TabelRiwayat(Gudang g)
        {
            var riwayat = g.BacaRiwayat();
            if (riwayat.Count == 0) return;
            rincian.Children.Add(Rupa.Bagian("Riwayat backup"));
            var baris = new List<object[]> { new object[] { "Waktu", "Yang diambil", "File baru", "Total" } };
            foreach (var r in riwayat.Take(BanyakRiwayat))
                baris.Add(new object[] { Teks.Besar(Teks.Waktu(Teks.Unix(r.Waktu))), Jenis.Kalimat(Jenis.Baca(r.Isi)), r.FileBaru == 0 ? "Tidak ada" : Teks.Angka(r.FileBaru), Teks.Ukuran(r.Ukuran) });
            rincian.Children.Add(Rupa.Tabel(new double[] { 170, 0, 100, 78 }, baris));
        }

        // ---- tindakan ----

        void BukaFormulir(string nama)
        {
            formulir = formulir == nama ? "" : nama;
            hasil = null;
            ketikan = null;
            Tampil();
        }

        void FormulirNama(Gudang g)
        {
            Formulir("Nama baru", "Nama folder backup-nya ikut berganti.", g.Nama, 40, "Simpan", teks =>
            {
                if (teks.Trim().Length == 0) return;
                Kerjakan(m =>
                {
                    var baru = j.Rak.GantiNama(g, teks);
                    terpilih = baru.Folder;
                    j.NamaDiganti(g, baru);
                    return new Hasil { Tanda = Tanda.Baik, Judul = "Nama sudah diganti", Isi = "" };
                });
            });
        }

        void FormulirKunci(Gudang g)
        {
            string jenis = ketikan != null || g.JenisKunci.Length == 0 ? Gudang.Kunci64 : g.JenisKunci;
            var isian = new TextBox { Text = ketikan, MaxLength = 200, Style = (Style)j.W.FindResource("Isian") };
            AutomationProperties.SetName(isian, "Kunci 64 digit");
            var simpan = new CheckBox { Content = "Simpan kunci di laptop ini", IsChecked = true, Margin = new Thickness(0, 12, 0, 4), HorizontalAlignment = HorizontalAlignment.Left };
            var digit = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            digit.Children.Add(isian);
            digit.Children.Add(simpan);
            digit.Children.Add(Rupa.Tulisan("Disimpan sebagai teks biasa di folder backup, supaya setiap backup bisa dites. Kalau tidak disimpan, kunci diminta lagi setelah app ditutup.", "redup"));

            Action terapkan = () =>
            {
                if (jenis != Gudang.Kunci64) { Kerjakan(m => m.CatatJenisKunci(g, jenis)); return; }
                ketikan = isian.Text;
                var kunci = Gudang.BacaKunci(ketikan);
                bool ingat = simpan.IsChecked == true;
                if (kunci != null) { Kerjakan(m => m.IsiKunci(g, kunci, ingat)); return; }
                hasil = new Hasil { Tanda = Tanda.Buruk, Judul = "Kuncinya belum lengkap", Isi = "Kunci harus 64 karakter, berisi angka 0 sampai 9 dan huruf a sampai f. Spasi tidak dihitung." };
                Tampil();
            };
            isian.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) terapkan(); };
            isian.Loaded += (s, e) => { if (jenis != Gudang.Kunci64) return; isian.Focus(); isian.SelectAll(); };

            var aksi = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            var ya = Rupa.TombolKecil(j.W, "", terapkan);
            aksi.Children.Add(ya);
            aksi.Children.Add(Rupa.TombolKecil(j.W, "Batal", () => BukaFormulir("kunci")));

            var pilihan = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            Action sesuaikan = () =>
            {
                digit.Visibility = jenis == Gudang.Kunci64 ? Visibility.Visible : Visibility.Collapsed;
                ya.Content = jenis == Gudang.Kunci64 ? "Cek kunci" : "Simpan";
            };
            foreach (var x in new[] { new[] { Gudang.Kunci64, "Kunci 64 digit" }, new[] { Gudang.KunciSandi, "Kata sandi" }, new[] { Gudang.KunciPasskey, "Passkey (sidik jari, wajah, atau PIN HP)" } })
            {
                string kode = x[0];
                var r = new RadioButton { Content = x[1], GroupName = "kunci", IsChecked = kode == jenis, Margin = new Thickness(0, 0, 0, 10) };
                r.Checked += (s, e) => { jenis = kode; sesuaikan(); };
                pilihan.Children.Add(r);
            }
            sesuaikan();
            KotakIsian("Cadangan WhatsApp di HP ini dikunci dengan apa?", "Lihat di WhatsApp: Setelan > Chat > Cadangan chat > Cadangan terenkripsi end-to-end.", pilihan, digit, aksi);
        }

        void Formulir(string judul, string penjelasan, string awal, int panjang, string tombol, Action<string> simpan)
        {
            var isian = new TextBox { Text = awal, MaxLength = panjang, Style = (Style)j.W.FindResource("Isian") };
            AutomationProperties.SetName(isian, judul);
            isian.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) simpan(isian.Text); };
            isian.Loaded += (s, e) => { isian.Focus(); isian.SelectAll(); };
            var aksi = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            aksi.Children.Add(Rupa.TombolKecil(j.W, tombol, () => simpan(isian.Text)));
            aksi.Children.Add(Rupa.TombolKecil(j.W, "Batal", () => BukaFormulir(formulir)));
            isian.Margin = new Thickness(0, 10, 0, 0);
            KotakIsian(judul, penjelasan, isian, aksi);
        }

        void KotakIsian(string judul, string penjelasan, params UIElement[] bawah)
        {
            var semua = new StackPanel();
            semua.Children.Add(new TextBlock { Text = judul, FontWeight = FontWeights.SemiBold });
            semua.Children.Add(Rupa.Tulisan(penjelasan, "redup"));
            foreach (var x in bawah) semua.Children.Add(x);
            var kotak = Rupa.Bingkai(semua, new Thickness(16, 14, 16, 14));
            kotak.Margin = new Thickness(0, 4, 0, 8);
            kotak.Loaded += (s, e) => kotak.BringIntoView();
            rincian.Children.Add(kotak);
        }

        void TanyaVersi(Gudang g, VersiChat v)
        {
            var aksi = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            aksi.Children.Add(Rupa.TombolKecil(j.W, "Ya, pakai versi ini", () => { formulir = ""; Kerjakan(m => m.JadikanTerbaru(g, v)); }));
            aksi.Children.Add(Rupa.TombolKecil(j.W, "Batal", () => BukaFormulir("versi")));
            KotakIsian("Pakai chat dari " + v.Nama.Substring(0, 1).ToLower() + v.Nama.Substring(1) + " sebagai yang terbaru?", "Versi itu dites dulu. Chat yang sekarang tidak hilang, cuma pindah ke daftar versi.", aksi);
        }

        async void Kerjakan(Func<Mesin, Hasil> tugas)
        {
            var kalimat = Rupa.Tulisan("Sebentar…", "redup");
            muatan++;
            rincian.Children.Clear();
            rincian.Children.Add(kalimat);
            j.Cari<ScrollViewer>("HalDaftar").ScrollToTop(); // hasilnya ditulis di atas
            hasil = await j.Proses(tugas, k => kalimat.Text = k.Kalimat);
            if (hasil.Tanda == Tanda.Baik) { formulir = ""; ketikan = null; }
            j.SegarkanGudang();
            Tampil();
        }
    }
}
