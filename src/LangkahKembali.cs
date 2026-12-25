using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WaBackup
{
    /// <summary>
    /// Mengembalikan backup ke HP asalnya atau ke HP lain, satu layar satu langkah. Tombol Lanjut terkunci sampai langkahnya terbukti beres.
    /// App tidak pernah menghapus data di HP; Hapus data, kode SMS, dan Pulihkan ditekan pemiliknya.
    /// </summary>
    class LangkahKembali
    {
        readonly Jendela j;
        readonly StackPanel isi;
        readonly Button lanjut, sebelum;
        readonly bool[] beres = new bool[6];
        readonly Hasil[] hasil = new Hasil[6];
        readonly List<Button> tombol = new List<Button>();
        readonly PilihIsi pilih;
        int ke, muatan;
        Gudang sumber;      // backup HP mana yang dikembalikan
        VersiChat versi;    // versi chat dari backup itu
        string idHp;        // HP yang sedang disiapkan
        string idKosong;    // HP yang sudah dipastikan kosong di langkah 3
        bool setujuBelumDites; // pemilik HP setuju memakai versi yang isinya belum pernah dites

        public LangkahKembali(Jendela j)
        {
            this.j = j;
            isi = j.Cari<StackPanel>("LangkahIsi");
            lanjut = j.Cari<Button>("LangkahLanjut");
            sebelum = j.Cari<Button>("LangkahSebelum");
            pilih = new PilihIsi(j.W, "Yang dikembalikan");
            pilih.Berubah += () => Ulangi(3);
            lanjut.Click += (s, e) =>
            {
                if (ke < 5) { ke++; Tampil(); return; }
                Mulai(null);
                j.Pindah("MenuBackup");
            };
            sebelum.Click += (s, e) =>
            {
                ke--;
                if (ke < 4 && j.Info != null) HpDikenali(j.Info.Id);
                Tampil();
            };
        }

        /// <summary>Mulai dari awal dengan backup yang sudah dipilih di Daftar backup.</summary>
        public void Mulai(Gudang g)
        {
            Ulangi(0);
            ke = 0;
            idHp = j.Info == null ? null : j.Info.Id;
            idKosong = "";
            sumber = g;
            versi = null;
            pilih.Atur(Jenis.Lengkap());
        }

        public void NamaDiganti(Gudang lama, Gudang baru)
        {
            if (sumber == null || sumber.Folder != lama.Folder) return;
            sumber = baru;
            if (versi != null) versi.Folder = baru.Folder + versi.Folder.Substring(lama.Folder.Length);
        }

        /// <summary>Langkah 1 sampai 4 berlaku untuk satu HP. Kalau yang dicolok ganti, semuanya diulang untuk HP itu. Langkah 5 dan 6 tetap milik HP yang sudah diisi.</summary>
        public void HpDikenali(string id)
        {
            bool ganti = idHp != null && id != idHp;
            if (ganti && ke > 3) return;
            idHp = id;
            if (!ganti) return;
            Ulangi(0);
            ke = 0;
            Tampil();
        }

        bool HpTertukar { get { return ke > 3 && j.Info != null && j.Info.Id != idHp; } }

        /// <summary>Hasil langkah ini dan sesudahnya tidak berlaku lagi.</summary>
        void Ulangi(int dari)
        {
            for (int i = dari; i < 6; i++) { beres[i] = false; hasil[i] = null; }
        }

        static bool Mati { get { return !Setelan.Nyala(Setelan.Kembalikan, false); } }

        /// <summary>Dipanggil juga oleh jendela setiap kali HP atau pekerjaan berubah keadaan.</summary>
        public void AturTombol()
        {
            lanjut.Visibility = Mati ? Visibility.Hidden : Visibility.Visible;
            foreach (var b in tombol) b.IsEnabled = j.Info != null && !j.Sibuk && !HpTertukar;
            sebelum.Visibility = ke > 0 && !Mati ? Visibility.Visible : Visibility.Hidden;
            sebelum.IsEnabled = !j.Sibuk;
            lanjut.IsEnabled = beres[ke] && !j.Sibuk;
            lanjut.Content = ke == 5 ? "Selesai" : "Lanjut";
            j.Cari<TextBlock>("LangkahAlasan").Text = Mati ? "" : j.Sibuk ? "Sedang berjalan…" : HpTertukar ? "Ini HP lain. Colok lagi HP yang tadi diisi" : !beres[ke] ? (j.Hp == null && ke != 1 ? Mesin.Kalimat(j.Keadaan) : "Selesaikan langkah ini dulu") : "";
        }

        public void Tampil()
        {
            isi.Children.Clear();
            tombol.Clear();
            muatan++;
            if (Mati) { Gerbang(); return; }
            if (ke > 1)
            {
                // Daftar versi bisa berubah dari halaman lain, misalnya sesudah backup baru.
                var terbaru = sumber.PilihanVersi().FirstOrDefault(v => v.Folder == versi.Folder);
                if (terbaru == null) { Ulangi(1); ke = 1; }
                else versi = terbaru;
            }
            j.Cari<ScrollViewer>("GulirKembali").ScrollToTop();
            j.Cari<TextBlock>("LangkahKe").Text = "Langkah " + (ke + 1) + " dari 6";
            string judul = "";
            switch (ke)
            {
                case 0: judul = "Amankan isi HP yang sekarang"; Amankan(); break;
                case 1: judul = "Pilih backup yang mau dikembalikan"; Pilih(); break;
                case 2: judul = "Kosongkan WhatsApp di HP"; Kosongkan(); break;
                case 3: judul = "Salin backup ke HP"; Salin(); break;
                case 4: judul = "Login dan pulihkan di HP"; Login(); break;
                case 5: judul = "Cek hasilnya"; CekHasil(); break;
            }
            j.Cari<TextBlock>("LangkahJudul").Text = judul;
            if (hasil[ke] != null) isi.Children.Add(Rupa.Kotak(hasil[ke].Tanda, hasil[ke].Judul, hasil[ke].Isi));
            string tanya = hasil[ke] == null ? null : hasil[ke].Tanya ?? (ke == 0 && hasil[0].Tanda != Tanda.Baik ? "Chat yang sekarang ada di HP boleh hilang, lanjut saja" : null);
            if (tanya != null) Centang(tanya);
            AturTombol();
        }

        /// <summary>Langkah-langkah ini mengosongkan WhatsApp di HP dan belum pernah dites sampai chat muncul lagi, jadi pemiliknya harus menyalakannya sendiri.</summary>
        void Gerbang()
        {
            j.Cari<TextBlock>("LangkahKe").Text = "Uji coba";
            j.Cari<TextBlock>("LangkahJudul").Text = "Kembalikan ke HP";
            Kata("Menyalin backup dari laptop ke HP yang sama atau HP lain, dipandu 6 langkah.", 16);
            isi.Children.Add(Rupa.Kotak(Tanda.Awas, "Belum dites sampai chat muncul",
                "Yang sudah dites hanya menyalin ke HP, dan semua filenya cocok. Login lalu Pulihkan di WhatsApp belum. Di tengah jalan WhatsApp di HP harus dikosongkan, jadi kalau gagal, chat di HP itu bisa hilang. Backup di laptop tidak berubah."));
            var nyala = Rupa.Tombol(j.W, "Nyalakan", true, () => { Setelan.Simpan(Setelan.Kembalikan, "ya"); Tampil(); });
            nyala.IsEnabled = false;
            nyala.HorizontalAlignment = HorizontalAlignment.Left;
            var paham = new CheckBox { Content = "Saya paham, dan folder backup sudah saya salin ke tempat lain", Margin = new Thickness(0, 12, 0, 20), HorizontalAlignment = HorizontalAlignment.Left };
            Rupa.SaatDicentang(paham, ya => nyala.IsEnabled = ya);
            isi.Children.Add(paham);
            isi.Children.Add(nyala);
            AturTombol();
        }

        /// <summary>Jalan keluar kalau app tidak bisa memastikan sendiri: Lanjut terbuka setelah pemilik HP mencentang pernyataannya.</summary>
        CheckBox Centang(string pernyataan)
        {
            int langkah = ke;
            var c = new CheckBox { Content = pernyataan, IsChecked = beres[langkah], Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            Rupa.SaatDicentang(c, ya => { beres[langkah] = ya; AturTombol(); });
            isi.Children.Add(c);
            return c;
        }

        // ---- potongan bersama ----

        void Kata(string s, double jarak = 18)
        {
            var t = Rupa.Tulisan(s, "redup");
            t.Margin = new Thickness(0, 4, 0, jarak);
            isi.Children.Add(t);
        }

        void BarisTombol(params Button[] b)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 18) };
            foreach (var x in b) { p.Children.Add(x); tombol.Add(x); }
            isi.Children.Add(p);
        }

        /// <summary>Menjalankan satu pekerjaan untuk langkah ini, menampilkan kemajuannya, lalu hasilnya.</summary>
        async void Kerjakan(Func<Mesin, Hasil> tugas)
        {
            int langkah = ke;
            string id = idHp;
            Ulangi(langkah);
            Tampil();
            var batang = new Rectangle { Fill = Rupa.Warna("aksen"), RadiusX = 3, RadiusY = 3 };
            var kalimat = Rupa.Tulisan("Mulai…", "redup");
            kalimat.Margin = new Thickness(0, 10, 0, 0);
            isi.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Rupa.Warna("garis"), Child = batang });
            isi.Children.Add(kalimat);
            Rupa.Isi(batang, 0);
            var jalan = j.Proses(tugas, k =>
            {
                kalimat.Text = k.Kalimat;
                if (k.Bagian >= 0) Rupa.Isi(batang, k.Bagian);
            });
            var h = await jalan;
            j.SegarkanGudang();
            if (langkah != ke || id != idHp) { AturTombol(); return; } // HP-nya ganti di tengah jalan, hasilnya bukan untuk HP ini
            hasil[langkah] = h;
            beres[langkah] = h.Tanda == Tanda.Baik;
            Tampil();
        }

        Asal Asal() { return new Asal { Gudang = sumber, Versi = versi, Isi = pilih.Terpilih }; }

        bool HpLain { get { return j.Info != null && (j.Gudang == null || sumber != null && j.Gudang.Folder != sumber.Folder); } }

        // ---- langkah 1 sampai 6 ----

        void Amankan()
        {
            if (sumber != null) Kata("Yang akan dikembalikan: **" + sumber.Nama + "**. Bisa diganti di langkah 2.", 4);
            Kata("Sebelum HP dikosongkan, semua isi WhatsApp yang sekarang dibackup dulu ke laptop. Supaya chat terakhir ikut, tekan dulu **Cadangkan** di WhatsApp: Setelan > Chat > Cadangan chat. Kalau WhatsApp di HP memang kosong, misalnya HP baru, langsung tekan tombol di bawah.");
            BarisTombol(Rupa.Tombol(j.W, beres[0] ? "Amankan lagi" : "Amankan sekarang", !beres[0], () =>
            {
                var hp = j.Hp;
                Kerjakan(m => m.Amankan(hp));
            }));
        }

        async void Pilih()
        {
            var semua = j.Rak.Semua().Where(g => g.PilihanVersi().Count > 0).ToList();
            if (semua.Count == 0)
            {
                beres[1] = false;
                isi.Children.Add(Rupa.Kotak(Tanda.Buruk, "Belum ada backup di laptop", "Jalankan backup dulu dari menu Backup."));
                return;
            }
            string milik = j.Gudang == null ? null : j.Gudang.Folder;
            // Objek lama diganti yang segar: langkah 1 bisa saja baru menambah versi.
            sumber = semua.FirstOrDefault(g => sumber != null && g.Folder == sumber.Folder) ?? semua.FirstOrDefault(g => g.Folder == milik) ?? semua[0];
            var pilihan = sumber.PilihanVersi();
            versi = pilihan.FirstOrDefault(v => versi != null && v.Folder == versi.Folder) ?? pilihan[0];

            Kata("Bisa dikembalikan ke HP asalnya atau ke HP Android lain.", 14);
            var kartu = new WrapPanel { Margin = new Thickness(0, 0, -10, 0) };
            foreach (var g in semua)
            {
                var ini = g;
                var k = Rupa.Kartu(j.W, g, g.Folder == milik, "sumber", g.Folder == sumber.Folder);
                k.Checked += (s, e) => { sumber = ini; versi = null; Ulangi(1); Tampil(); };
                kartu.Children.Add(k);
            }
            isi.Children.Add(kartu);
            if (HpLain) isi.Children.Add(Rupa.Kotak(Tanda.Awas, "Nomornya pindah ke " + j.Info.Nama, "Begitu nomor dari backup ini login di sana, WhatsApp di HP lamanya keluar sendiri."));

            isi.Children.Add(Rupa.Bagian("Versi chat"));
            foreach (var v in pilihan)
            {
                var ini = v;
                string isinya = v.Pesan > 0 ? ", " + Teks.Angka(v.Pesan) + " pesan" + (v.PerluDicek ? ", perlu dicek" : "") : v.PerluDicek ? ", perlu dicek" : ", belum dites";
                var r = new RadioButton { Content = v.Nama + isinya, GroupName = "versi", IsChecked = v.Folder == versi.Folder, Margin = new Thickness(0, 0, 0, 12) };
                r.Checked += (s, e) => { versi = ini; Ulangi(1); Tampil(); };
                isi.Children.Add(r);
            }
            setujuBelumDites = versi.Pesan == 0; // baru berarti kalau centangnya diisi, karena Lanjut terkunci sebelum itu
            if (versi.Pesan > 0) beres[1] = true;
            else Centang("Isi versi ini belum pernah dites, tetap pakai yang ini").Margin = new Thickness(0, 4, 0, 0);

            pilih.Panel.Margin = new Thickness(0, 14, 0, 0);
            pilih.Sembunyikan(new string[0]); // sampai isi backup ini dihitung, tidak boleh ada jenis yang terlewat
            pilih.Tulis(k => "");
            pilih.Kaki = "Menghitung isi backup…";
            isi.Children.Add(pilih.Panel);
            int muat = muatan;
            var dari = sumber;
            var n = await Task.Run(() => Jenis.Hitung(Gudang.Daftar(dari.WhatsApp)));
            if (muat != muatan) return;
            pilih.Sembunyikan(n.Where(x => x.Value.Jumlah == 0 && x.Key != Jenis.Chat).Select(x => x.Key).ToList());
            pilih.Tulis(k => n[k].Jumlah == 0 ? "" : Teks.Angka(n[k].Jumlah) + " file, " + Teks.Ukuran(n[k].Ukuran));
            pilih.Kaki = "Yang tidak dicentang tetap aman di laptop. Di chat, foto atau file itu cuma kelihatan buram dan tidak bisa dibuka.";
        }

        void Kosongkan()
        {
            bool aman = hasil[0] != null && hasil[0].Tanda == Tanda.Baik;
            var ingat = Rupa.Kotak(Tanda.Awas, "Chat di " + (j.Info == null ? "HP ini" : j.Info.Nama) + " akan hilang setelah langkah ini", (aman ? hasil[0].Judul == "HP masih kosong" ? "Langkah 1 memastikan isinya memang kosong. " : "Isinya sudah aman di laptop dari langkah 1. " : "") + "HP yang WhatsApp-nya masih kosong boleh langsung tekan Cek sekarang.");
            ingat.Margin = new Thickness(0, 14, 0, 0);
            isi.Children.Add(ingat);
            var u = Rupa.Urutan(
                "Tekan **Buka halamannya di HP**. HP menampilkan info WhatsApp yang benar.",
                "Pastikan itu WhatsApp biasa, **bukan WA ganda**.",
                "Di HP tekan **Hapus data**, lalu **Hapus semua data**. Di sebagian HP ada di dalam **Penyimpanan**.",
                "Kembali ke sini, tekan **Cek sekarang**. WhatsApp di HP akan terbuka sendiri sebentar. **Jangan login dulu.**");
            u.Margin = new Thickness(0, 14, 0, 4);
            isi.Children.Add(u);
            BarisTombol(
                Rupa.Tombol(j.W, "Buka halamannya di HP", false, () =>
                {
                    var hp = j.Hp;
                    Kerjakan(m =>
                    {
                        hp.BukaInfoWhatsApp(CancellationToken.None);
                        return new Hasil { Tanda = Tanda.Awas, Judul = "Halaman WhatsApp terbuka di HP", Isi = "Lanjutkan dari nomor 2, lalu tekan Cek sekarang." };
                    });
                }),
                Rupa.Tombol(j.W, "Cek sekarang", true, () =>
                {
                    var hp = j.Hp;
                    var asal = Asal();
                    idKosong = "";
                    Kerjakan(m =>
                    {
                        var h = m.CekKosong(hp, asal);
                        if (h.Tanda != Tanda.Buruk) idKosong = hp.Info(CancellationToken.None).Id;
                        return h;
                    });
                }));
        }

        void Salin()
        {
            var terpilih = pilih.Terpilih;
            var rencana = Rupa.Tabel(new double[] { 0, 190, 0 }, new[]
            {
                new object[] { "Dari backup", "Ke HP", "Isi" },
                new object[] { sumber.Nama + ", versi " + versi.Nama.Substring(0, 1).ToLower() + versi.Nama.Substring(1), j.Info == null ? Mesin.Kalimat(j.Keadaan) : j.Info.Nama, Jenis.Kalimat(terpilih) }
            });
            rencana.Margin = new Thickness(0, 14, 0, 12);
            isi.Children.Add(rencana);
            Kata("Jangan cabut kabel dan jangan buka WhatsApp di HP sampai selesai. Kalau terputus, tekan mulai lagi; yang sudah masuk tidak diulang.");
            BarisTombol(Rupa.Tombol(j.W, beres[3] ? "Salin dan cocokkan lagi" : "Mulai salin", !beres[3], () =>
            {
                var hp = j.Hp;
                var asal = Asal();
                bool belumDites = setujuBelumDites, layarDikenal = hasil[2] != null && !hasil[2].LayarTakDikenal;
                // Dicek ulang di sini: bisa saja WhatsApp sempat login setelah langkah 3.
                Kerjakan(m =>
                {
                    var masuk = hp.BukaWhatsApp(CancellationToken.None);
                    if (masuk == Masuk.Sudah)
                        return new Hasil { Tanda = Tanda.Buruk, Judul = "WhatsApp di HP sudah login", Isi = "Menyalin sekarang tidak akan memulihkan chat. Kembali ke langkah 3 dan kosongkan lagi." };
                    if (masuk == Masuk.TidakTahu && layarDikenal && hp.Info(CancellationToken.None).AkunWa != 0)
                        return new Hasil { Tanda = Tanda.Awas, Judul = "Layar WhatsApp belum kelihatan", Isi = "Buka kunci layar HP, lalu tekan Mulai salin lagi." };
                    hp.TutupWhatsApp(CancellationToken.None);
                    return m.Kirim(hp, asal, idKosong, belumDites);
                });
            }));
        }

        void Login()
        {
            var kunci = hasil[3] == null ? null : hasil[3].Kunci;
            var u = Rupa.Urutan(
                "Restart HP dulu lewat tombol di bawah, tunggu sampai menyala, lalu buka kunci layarnya.",
                "Buka **WhatsApp**, login dengan **nomor yang ada di backup " + sumber.Nama + "**, isi kode SMS. Nomor lain tidak bisa membuka backup ini.",
                "Izinkan semua izin yang diminta, termasuk kontak dan foto.",
                "Kalau ditanya akun Google, pilih **Lewati**.",
                "Muncul tawaran cadangan. Cocokkan: dibuat **" + Teks.Waktu(Teks.Unix(Gudang.WaktuDb(versi.Folder))) + "**. Kalau tanggalnya beda, **jangan lanjut**; buat laporan di menu Bantuan.",
                CaraPulihkan(kunci != null),
                "Tunggu sampai daftar chat muncul. Foto dan video menyusul sendiri.");
            u.Margin = new Thickness(0, 14, 0, 4);
            isi.Children.Add(u);
            BarisTombol(Rupa.Tombol(j.W, "Restart HP", false, () =>
            {
                var hp = j.Hp;
                Kerjakan(m => { hp.Restart(CancellationToken.None); return new Hasil { Tanda = Tanda.Baik, Judul = "HP sedang restart", Isi = "Lanjutkan dari nomor 2 setelah menyala." }; });
            }));
            if (kunci != null) TombolKunci(kunci);
            beres[4] = true; // hanya pemilik HP yang bisa melihat layar restore; hasilnya dipastikan di langkah 6
        }

        string CaraPulihkan(bool adaKunci)
        {
            string terkunci;
            if (adaKunci) return "Tekan **Pulihkan**. Kalau diminta, pilih **kunci enkripsi 64 digit** dan ketik kunci di bawah.";
            if (sumber.BacaIsi(versi).TryGetValue("terkunci", out terkunci) && terkunci == "tidak") return "Tekan **Pulihkan**. Cadangan ini tidak dikunci.";
            string jenis = sumber.JenisKunci;
            if (jenis == Gudang.KunciSandi) return "Tekan **Pulihkan**, lalu ketik **kata sandi cadangan** yang dibuat di HP asalnya.";
            if (jenis == Gudang.KunciPasskey) return "Tekan **Pulihkan**, lalu buka dengan **passkey** yang sama. Passkey ada di pengelola sandi HP asalnya, misalnya Google Password Manager.";
            return "Tekan **Pulihkan**. Kalau diminta kunci 64 digit, kata sandi, atau passkey, pakai yang dibuat di HP asalnya. App ini tidak menyimpannya.";
        }

        void TombolKunci(byte[] kunci)
        {
            var kotak = new UniformGrid { Columns = 4, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 18), MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Left };
            string teks = Gudang.TeksKunci(kunci);
            for (int i = 0; i < 16; i++)
                kotak.Children.Add(new TextBlock { Text = teks.Substring(i * 4, 4), FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 24, Margin = new Thickness(0, 0, 22, 8) });
            var lihat = Rupa.Tombol(j.W, "Tampilkan kunci", false, () => { });
            lihat.Click += (s, e) =>
            {
                bool buka = kotak.Visibility != Visibility.Visible;
                kotak.Visibility = buka ? Visibility.Visible : Visibility.Collapsed;
                lihat.Content = buka ? "Sembunyikan kunci" : "Tampilkan kunci";
            };
            lihat.HorizontalAlignment = HorizontalAlignment.Left;
            lihat.Margin = new Thickness(0, 0, 0, 16);
            isi.Children.Add(lihat);
            isi.Children.Add(kotak);
        }

        void CekHasil()
        {
            Kata("Setelah daftar chat muncul di HP, cek dari sini.");
            BarisTombol(Rupa.Tombol(j.W, "Cek hasil", !beres[5], () =>
            {
                var hp = j.Hp;
                var asal = sumber;
                string id = idHp;
                Kerjakan(m =>
                {
                    var masuk = hp.BukaWhatsApp(CancellationToken.None);
                    int n = hp.DaftarFile(CancellationToken.None).Count;
                    if (masuk == Masuk.Belum) return new Hasil { Tanda = Tanda.Awas, Judul = "WhatsApp belum login", Isi = "Selesaikan langkah 5 dulu, lalu cek lagi." };
                    if (masuk == Masuk.TidakTahu) return new Hasil { Tanda = Tanda.Awas, Judul = "Daftar chat belum kelihatan", Isi = "Buka kunci layar HP dan tunggu sampai pemulihan selesai, lalu cek lagi.", Tanya = "Chat lama sudah muncul di HP" };
                    // Baru di sini backup-nya resmi pindah: sebelum login berhasil, HP asalnya masih memakainya.
                    if (hp.Folder == Hp.FolderAsli) j.Rak.Sambungkan(asal, id);
                    return new Hasil { Tanda = Tanda.Baik, Judul = "WhatsApp sudah login, " + Teks.Angka(n) + " file ada di HP", Isi = "Buka beberapa chat lama dan foto untuk memastikan. Itu tidak bisa dilihat dari laptop." };
                });
            }));
            if (!beres[5]) return;
            isi.Children.Add(new TextBlock { Text = "Supaya backup berikutnya tetap jalan", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 12) });
            isi.Children.Add(Rupa.Urutan(
                "Di WhatsApp buka **Setelan > Chat > Cadangan chat > Cadangan terenkripsi end-to-end**. Kalau sebelumnya memakai kunci 64 digit, pastikan aktif dengan **kunci yang sama**.",
                "Tekan **Cadangkan** sekali.",
                "Jalankan **Backup** di app ini sekali lagi. " + (HpLain ? "HP ini dapat backup sendiri; backup **" + sumber.Nama + "** tetap ada." : "Backup-nya melanjutkan **" + sumber.Nama + "**.")));
        }
    }
}
