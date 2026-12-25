using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace WaBackup
{
    /// <summary>Dua hal yang harus beres sebelum backup pertama: tempat menyimpan, lalu adb. Tampil di halaman Backup selama belum beres.</summary>
    class Persiapan
    {
        readonly Jendela j;
        readonly StackPanel panel;
        string calon; // folder yang sedang ditawarkan
        Hasil gagal;

        public Persiapan(Jendela j)
        {
            this.j = j;
            panel = j.Cari<StackPanel>("PanelSiap");
        }

        public bool Perlu { get { return !j.Rak.Siap || !Adb.Ada; } }

        bool FolderHilang { get { return j.Rak.Folder != null && !j.Rak.Siap && calon == null; } }

        public string Judul { get { return FolderHilang ? "Folder backup tidak ketemu" : !j.Rak.Siap ? "Backup mau disimpan di mana?" : "Satu unduhan lagi"; } }

        public string Isi
        {
            get
            {
                return FolderHilang ? "Terakhir ada di " + j.Rak.Folder + ". Kalau itu disk luar, colok dulu disknya, lalu tekan Coba lagi."
                    : !j.Rak.Siap ? "Chat, foto, dan video dari HP akan ada di folder ini. Pilih drive yang lega, bisa juga disk luar."
                    : "Untuk membaca HP, app ini butuh adb, alat resmi dari Google. Ukurannya sekitar 8 MB dan cukup diunduh sekali.";
            }
        }

        public void Tampil()
        {
            panel.Children.Clear();
            if (j.Rak.Siap) TampilAdb();
            else if (FolderHilang) Tombol(Rupa.Tombol(j.W, "Coba lagi", true, j.SiapBerubah), Rupa.Tombol(j.W, "Pilih folder lain", false, PilihLain));
            else
            {
                if (calon == null) calon = TempatBackup.Usulan();
                panel.Children.Add(KotakFolder(calon));
                Tombol(Rupa.Tombol(j.W, "Pakai folder ini", true, Pakai), Rupa.Tombol(j.W, "Pilih folder lain", false, PilihLain));
            }
            if (gagal == null) return;
            var kotak = Rupa.Kotak(gagal.Tanda, gagal.Judul, gagal.Isi);
            kotak.Margin = new Thickness(0, 18, 0, 0);
            panel.Children.Add(kotak);
        }

        void Tombol(params Button[] b)
        {
            var baris = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) };
            foreach (var x in b) baris.Children.Add(x);
            panel.Children.Add(baris);
        }

        void PilihLain()
        {
            gagal = null;
            try
            {
                string pilihan = TempatBackup.Tanya(j.W);
                if (pilihan != null) calon = TempatBackup.Tentukan(pilihan);
            }
            catch (Gangguan g) { gagal = new Hasil { Tanda = Tanda.Buruk, Judul = "Folder itu tidak bisa dipakai", Isi = g.Message }; }
            catch (UnauthorizedAccessException) { gagal = new Hasil { Tanda = Tanda.Buruk, Judul = "Folder itu tidak bisa dibuka", Isi = "Pilih folder lain." }; }
            j.SiapBerubah();
        }

        void Pakai()
        {
            gagal = null;
            try
            {
                TempatBackup.Pakai(calon);
                j.Rak.Folder = calon;
                calon = null;
            }
            catch (Gangguan g) { gagal = new Hasil { Tanda = Tanda.Buruk, Judul = "Belum bisa dipakai", Isi = g.Message }; }
            j.SiapBerubah();
        }

        /// <summary>Letak folder, ruang kosongnya, dan hal yang perlu diketahui. Dipakai juga di halaman Setelan.</summary>
        public static StackPanel KotakFolder(string folder)
        {
            var isi = new StackPanel();
            isi.Children.Add(new TextBlock { Text = folder, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            int ada = TempatBackup.JumlahBackup(folder);
            string kosong = Teks.Ukuran(new DriveInfo(System.IO.Path.GetPathRoot(folder)).AvailableFreeSpace) + " masih kosong di drive ini.";
            isi.Children.Add(Rupa.Tulisan(kosong + (ada == 0 ? "" : " Sudah ada backup dari " + ada + " HP, dan itu dilanjutkan."), "redup"));
            var semua = new StackPanel();
            semua.Children.Add(Rupa.Bingkai(isi, new Thickness(16, 12, 16, 12)));
            string perhatian = TempatBackup.Perhatian(folder);
            if (perhatian == null) return semua;
            var kotak = Rupa.Kotak(Tanda.Awas, "Sebaiknya pilih folder lain", perhatian);
            kotak.Margin = new Thickness(0, 8, 0, 0);
            semua.Children.Add(kotak);
            return semua;
        }

        void TampilAdb()
        {
            panel.Children.Add(Rupa.Tulisan("Diunduh langsung dari Google, jadi aturan pemakaian dari Google berlaku.", "redup"));
            Tombol(Rupa.Tombol(j.W, "Unduh dari Google", true, Unduh), Rupa.Tombol(j.W, "Baca aturannya", false, () => j.Buka(Adb.Aturan, "")));
        }

        async void Unduh()
        {
            if (j.Sibuk) return;
            gagal = null;
            panel.Children.Clear();
            var batang = new Rectangle { Fill = Rupa.Warna("aksen"), RadiusX = 3, RadiusY = 3 };
            var kalimat = Rupa.Tulisan("Menghubungi Google…", "redup");
            kalimat.Margin = new Thickness(0, 10, 0, 0);
            panel.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Rupa.Warna("garis"), Child = batang });
            panel.Children.Add(kalimat);
            Rupa.Isi(batang, 0);
            Tombol(Rupa.Tombol(j.W, "Batalkan", false, j.Batalkan));
            var h = await j.Proses(m => m.UnduhAdb(), k =>
            {
                kalimat.Text = k.Kalimat;
                if (k.Bagian >= 0) Rupa.Isi(batang, k.Bagian);
            });
            if (h.Tanda == Tanda.Buruk) gagal = h; // dibatalkan sendiri tidak perlu dijelaskan lagi
            j.SiapBerubah();
        }
    }
}
