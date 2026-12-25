using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace WaBackup
{
    /// <summary>Warna dan potongan tampilan yang dipakai berulang.</summary>
    static class Rupa
    {
        static readonly Dictionary<string, string> warna = Gelap()
            ? new Dictionary<string, string>
            {
                { "latar", "#171B19" }, { "samping", "#121513" }, { "permukaan", "#202623" }, { "sorot", "#1B201D" }, { "garis", "#323A36" },
                { "teks", "#E9EEEB" }, { "redup", "#9DABA4" }, { "aksen", "#4CC38A" }, { "diAksen", "#08150F" },
                { "Baik", "#4CC38A" }, { "Awas", "#E5B454" }, { "Buruk", "#F08A7C" }
            }
            : new Dictionary<string, string>
            {
                { "latar", "#FBFCFB" }, { "samping", "#F1F4F2" }, { "permukaan", "#FFFFFF" }, { "sorot", "#E7ECE9" }, { "garis", "#DCE3DF" },
                { "teks", "#16211C" }, { "redup", "#56655D" }, { "aksen", "#12784A" }, { "diAksen", "#FFFFFF" },
                { "Baik", "#12784A" }, { "Awas", "#8A5A00" }, { "Buruk", "#B3372B" }
            };

        static bool Gelap()
        {
            var v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
            return v is int && (int)v == 0 && !Program.PaksaTerang;
        }

        public static Window BukaJendela()
        {
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Jendela.xaml")))
            {
                // Pengguna yang mematikan animasi Windows tidak mendapat efek tombol mengecil.
                string skala = SystemParameters.ClientAreaAnimation ? "0.97" : "1";
                var w = (Window)XamlReader.Parse(Regex.Replace(r.ReadToEnd(), @"\{\{(\w+)\}\}", m => m.Groups[1].Value == "skala" ? skala : warna.ContainsKey(m.Groups[1].Value) ? warna[m.Groups[1].Value] : m.Value));
                int gelap = Gelap() ? 1 : 0;
                w.SourceInitialized += (s, e) => DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 20, ref gelap, 4);
                return w;
            }
        }

        /// <summary>Atribut 20 = bar judul ikut mode gelap (Windows 10 2004 ke atas; versi lama mengabaikannya).</summary>
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr jendela, int atribut, ref int nilai, int ukuran);

        public static Brush Warna(string nama) { return (Brush)new BrushConverter().ConvertFromString(warna[nama]); }

        public static Brush Warna(Tanda t) { return Warna(t.ToString()); }

        static string Ikon(Tanda t) { return t == Tanda.Baik ? "\uE73E" : t == Tanda.Awas ? "\uE7BA" : "\uE711"; }

        public static TextBlock TeksIkon(string isi, Brush w, double ukuran)
        {
            return new TextBlock { Text = isi, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = ukuran, Foreground = w, VerticalAlignment = VerticalAlignment.Center };
        }

        /// <summary>Teks biasa; bagian di antara ** ditebalkan.</summary>
        public static TextBlock Tulisan(string isi, string nadaWarna = "teks")
        {
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 21, Foreground = Warna(nadaWarna) };
            var potong = isi.Split(new[] { "**" }, StringSplitOptions.None);
            for (int i = 0; i < potong.Length; i++)
                t.Inlines.Add(new Run(potong[i]) { FontWeight = i % 2 == 1 ? FontWeights.SemiBold : FontWeights.Normal });
            return t;
        }

        public static StackPanel Urutan(params string[] isi)
        {
            var semua = new StackPanel();
            for (int i = 0; i < isi.Length; i++)
            {
                var angka = new Border
                {
                    Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Warna("garis"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -1, 12, 0),
                    Child = new TextBlock { Text = (i + 1).ToString(), FontSize = 12.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Warna("teks") }
                };
                semua.Children.Add(Sebaris(angka, Tulisan(isi[i]), new Thickness(0, 0, 0, 12)));
            }
            return semua;
        }

        static DockPanel Sebaris(UIElement kiri, UIElement kanan, Thickness jarak)
        {
            var b = new DockPanel { Margin = jarak };
            DockPanel.SetDock(kiri, Dock.Left);
            b.Children.Add(kiri);
            b.Children.Add(kanan);
            return b;
        }

        /// <summary>Satu kotak berisi baris hasil cek: ikon, nama, keadaan, lalu saran kalau ada.</summary>
        public static Border Daftar(IEnumerable<Butir> butir)
        {
            var semua = new StackPanel();
            foreach (var b in butir)
            {
                var nama = new TextBlock { Text = b.Judul, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, LineHeight = 21, Margin = new Thickness(0, 0, 16, 0) };
                var keadaan = new StackPanel();
                keadaan.Children.Add(Tulisan(b.Isi, "redup"));
                if (b.Saran.Length > 0) keadaan.Children.Add(Tulisan(b.Saran));
                Grid.SetColumn(keadaan, 1);
                var kolom = new Grid();
                kolom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
                kolom.ColumnDefinitions.Add(new ColumnDefinition());
                kolom.Children.Add(nama);
                kolom.Children.Add(keadaan);
                semua.Children.Add(new Border
                {
                    BorderBrush = Warna("garis"), BorderThickness = new Thickness(0, semua.Children.Count == 0 ? 0 : 1, 0, 0), Padding = new Thickness(16, 10, 16, 10),
                    Child = Sebaris(IkonKotak(b.Tanda), kolom, new Thickness(0))
                });
            }
            return new Border { Background = Warna("permukaan"), BorderBrush = Warna("garis"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Child = semua };
        }

        static TextBlock IkonKotak(Tanda t)
        {
            var ikon = TeksIkon(Ikon(t), Warna(t), 16);
            ikon.VerticalAlignment = VerticalAlignment.Top;
            ikon.Margin = new Thickness(0, 3, 14, 0);
            return ikon;
        }

        /// <summary>Kotak hasil: ikon berwarna, judul, penjelasan.</summary>
        public static Border Kotak(Tanda t, string judul, string isi)
        {
            var teks = new StackPanel();
            teks.Children.Add(new TextBlock { Text = judul, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (isi.Length > 0) teks.Children.Add(Tulisan(isi, "redup"));
            return new Border
            {
                Background = Warna("permukaan"), BorderBrush = Warna("garis"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
                Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 0, 8),
                Child = Sebaris(IkonKotak(t), teks, new Thickness(0))
            };
        }

        public static Button Tombol(Window w, string isi, bool utama, Action klik)
        {
            var b = new Button { Content = isi, Margin = new Thickness(0, 0, 10, 0) };
            if (utama) b.Style = (Style)w.FindResource("Utama");
            b.Click += (s, e) => klik();
            return b;
        }

        public static Button TombolKecil(Window w, string isi, Action klik)
        {
            var b = Tombol(w, isi, false, klik);
            b.Style = (Style)w.FindResource("Kecil");
            b.Margin = new Thickness(0, 0, 8, 0);
            return b;
        }

        /// <summary>Bukan lewat Click, karena Click tidak terpanggil kalau yang mencentang pembaca layar.</summary>
        public static void SaatDicentang(CheckBox c, Action<bool> ubah)
        {
            c.Checked += (s, e) => ubah(true);
            c.Unchecked += (s, e) => ubah(false);
        }

        public static TextBlock Bagian(string isi)
        {
            return new TextBlock { Text = isi, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 24, 0, 10) };
        }

        public static Border Bingkai(UIElement isi, Thickness jarak)
        {
            return new Border { Background = Warna("permukaan"), BorderBrush = Warna("garis"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = jarak, Child = isi };
        }

        /// <summary>Tabel sederhana. Baris pertama judul kolom; sel berupa teks atau elemen; lebar 0 berarti mengisi sisa ruang.</summary>
        public static Border Tabel(double[] lebar, IEnumerable<object[]> baris)
        {
            var semua = new StackPanel();
            foreach (var b in baris)
            {
                bool kepala = semua.Children.Count == 0;
                var kolom = new Grid();
                for (int i = 0; i < lebar.Length; i++)
                {
                    kolom.ColumnDefinitions.Add(new ColumnDefinition { Width = lebar[i] == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(lebar[i]) });
                    var sel = b[i] as FrameworkElement;
                    if (sel == null)
                    {
                        sel = Tulisan((string)b[i], kepala || i > 0 ? "redup" : "teks");
                        sel.Margin = new Thickness(0, 0, 12, 0);
                        if (kepala) ((TextBlock)sel).FontSize = 12.5;
                    }
                    sel.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(sel, i);
                    kolom.Children.Add(sel);
                }
                semua.Children.Add(new Border { BorderBrush = Warna("garis"), BorderThickness = new Thickness(0, kepala ? 0 : 1, 0, 0), Padding = new Thickness(16, kepala ? 7 : 8, 10, kepala ? 7 : 8), Child = kolom });
            }
            return Bingkai(semua, new Thickness(0));
        }

        /// <summary>Kartu satu HP: nama, kapan dibackup, jenis isi, dan ukurannya.</summary>
        public static RadioButton Kartu(Window w, Gudang g, bool tersambung, string kelompok, bool terpilih)
        {
            var c = g.BacaCatatan();
            long waktu = Gudang.Nilai(c, "waktu_backup");
            string kapan = waktu == 0 ? "Backup belum selesai" : Teks.Waktu(Teks.Unix(waktu));
            var isi = new StackPanel();
            var atas = new DockPanel();
            var ikon = TeksIkon("\uE8EA", Warna(tersambung ? "aksen" : "redup"), 17);
            ikon.Margin = new Thickness(0, 0, 9, 0);
            atas.Children.Add(ikon);
            atas.Children.Add(new TextBlock { Text = g.Nama, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            isi.Children.Add(atas);
            var rincian = new[] { Teks.Besar(kapan), Jenis.Kalimat(g.IsiTersimpan()), Teks.Ukuran(Gudang.Nilai(c, "ukuran_total")) + (tersambung ? ", sedang tersambung" : "") };
            for (int i = 0; i < rincian.Length; i++)
                isi.Children.Add(new TextBlock { Text = rincian[i], FontSize = 12.5, Foreground = Warna("redup"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, i == 0 ? 8 : 2, 0, 0) });
            var r = new RadioButton { Style = (Style)w.FindResource("Kartu"), Content = isi, GroupName = kelompok, IsChecked = terpilih, VerticalContentAlignment = VerticalAlignment.Top, ToolTip = g.Nama };
            System.Windows.Automation.AutomationProperties.SetName(r, g.Nama + ", " + string.Join(", ", rincian));
            return r;
        }

        /// <summary>Batang kemajuan digerakkan lewat transform supaya tetap mulus saat laptop sibuk. Nilai negatif = belum bisa dihitung.</summary>
        public static void Isi(Rectangle batang, double bagian)
        {
            var skala = batang.RenderTransform as ScaleTransform;
            if (skala == null || skala.IsFrozen) batang.RenderTransform = skala = new ScaleTransform(0, 1);
            double tujuan = Math.Max(0, Math.Min(1, bagian));
            if (!SystemParameters.ClientAreaAnimation || tujuan < skala.ScaleX)
            {
                skala.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                skala.ScaleX = tujuan;
            }
            else skala.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(tujuan, TimeSpan.FromMilliseconds(250)));
        }
    }
}
