using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace WaBackup
{
    /// <summary>Halaman Setelan: tempat backup, fitur uji coba, dan keterangan app.</summary>
    class HalamanSetelan
    {
        readonly Jendela j;
        readonly StackPanel panel;
        string calon; // folder pengganti yang belum disetujui
        Hasil hasil;

        public HalamanSetelan(Jendela j)
        {
            this.j = j;
            panel = j.Cari<StackPanel>("PanelSetelan");
        }

        public void Buka()
        {
            calon = null;
            hasil = null;
            Tampil();
        }

        void Tampil()
        {
            panel.Children.Clear();
            TampilFolder();

            panel.Children.Add(Rupa.Bagian("Fitur uji coba"));
            var c = new CheckBox { Content = "Kembalikan ke HP", IsChecked = Setelan.Nyala(Setelan.Kembalikan, false), HorizontalAlignment = HorizontalAlignment.Left };
            Rupa.SaatDicentang(c, ya => Setelan.Simpan(Setelan.Kembalikan, ya ? "ya" : "tidak"));
            panel.Children.Add(c);
            Kata("Menyalin backup dari laptop ke HP. Belum dites sampai chat benar-benar muncul di WhatsApp, jadi bawaannya mati.");

            panel.Children.Add(Rupa.Bagian("Tentang"));
            Kata(Program.Nama + " " + Program.Versi + ". Gratis dan open source, lisensi GPL-3.0. App ini tidak berhubungan dengan WhatsApp atau Meta.");
            Tombol(Rupa.Tombol(j.W, "Halaman proyek", false, () => j.Buka(Program.Halaman, "")),
                Rupa.Tombol(j.W, "Baca lisensi", false, () => j.Buka("notepad.exe", "\"" + Path.Combine(Setelan.FolderApp, "LICENSE") + "\"")));
        }

        void TampilFolder()
        {
            panel.Children.Add(Rupa.Bagian(calon == null ? "Folder backup" : "Folder backup yang baru"));
            string folder = calon ?? j.Rak.Folder;
            if (folder == null) Kata("Belum dipilih. Pilih dulu di menu Backup.");
            else if (calon == null && !j.Rak.Siap) panel.Children.Add(Rupa.Kotak(Tanda.Awas, "Folder backup tidak ketemu", folder));
            else panel.Children.Add(Persiapan.KotakFolder(folder));

            if (calon != null) Tombol(Rupa.Tombol(j.W, "Pakai folder ini", true, Pakai), Rupa.Tombol(j.W, "Batal", false, Buka));
            else if (folder != null)
            {
                Tombol(Rupa.Tombol(j.W, "Ganti folder", false, Ganti), Rupa.Tombol(j.W, "Buka folder", false, () => j.Buka("explorer.exe", "\"" + folder + "\"")));
                Kata("Backup yang sudah ada tidak ikut pindah. Kalau mau dipindah, tutup app ini, pindahkan foldernya lewat File Explorer, lalu tunjuk lagi di sini.");
            }
            if (hasil == null) return;
            var kotak = Rupa.Kotak(hasil.Tanda, hasil.Judul, hasil.Isi);
            kotak.Margin = new Thickness(0, 12, 0, 0);
            panel.Children.Add(kotak);
        }

        void Kata(string s)
        {
            var t = Rupa.Tulisan(s, "redup");
            t.Margin = new Thickness(0, 8, 0, 0);
            panel.Children.Add(t);
        }

        void Tombol(params Button[] b)
        {
            var baris = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            foreach (var x in b) baris.Children.Add(x);
            panel.Children.Add(baris);
        }

        void Ganti()
        {
            hasil = null;
            try
            {
                string pilihan = TempatBackup.Tanya(j.W);
                if (pilihan == null) return;
                string folder = TempatBackup.Tentukan(pilihan);
                if (folder == j.Rak.Folder) hasil = new Hasil { Tanda = Tanda.Baik, Judul = "Folder itu yang sedang dipakai", Isi = "" };
                else calon = folder;
            }
            catch (Gangguan g) { hasil = new Hasil { Tanda = Tanda.Buruk, Judul = "Folder itu tidak bisa dipakai", Isi = g.Message }; }
            catch (UnauthorizedAccessException) { hasil = new Hasil { Tanda = Tanda.Buruk, Judul = "Folder itu tidak bisa dibuka", Isi = "Pilih folder lain." }; }
            Tampil();
        }

        void Pakai()
        {
            // Backup yang sedang berjalan harus selesai di folder tempat ia dimulai.
            if (j.Sibuk) hasil = new Hasil { Tanda = Tanda.Awas, Judul = "Masih ada proses lain", Isi = "Tunggu sampai selesai dulu." };
            else
                try
                {
                    TempatBackup.Pakai(calon);
                    j.Rak.Folder = calon;
                    calon = null;
                    hasil = new Hasil { Tanda = Tanda.Baik, Judul = "Folder backup sudah diganti", Isi = "" };
                    j.SiapBerubah();
                }
                catch (Gangguan g) { hasil = new Hasil { Tanda = Tanda.Buruk, Judul = "Belum bisa dipakai", Isi = g.Message }; }
            Tampil();
        }
    }
}
