using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace WaBackup
{
    /// <summary>Daftar centang jenis isi, dipakai saat backup dan restore. Chat selalu ikut.</summary>
    class PilihIsi
    {
        public readonly StackPanel Panel = new StackPanel();

        /// <summary>Hanya untuk perubahan dari penggunanya, bukan dari Atur.</summary>
        public event Action Berubah;

        readonly Dictionary<string, CheckBox> kotak = new Dictionary<string, CheckBox>();
        readonly Dictionary<string, TextBlock> rincian = new Dictionary<string, TextBlock>();
        readonly TextBlock kaki = Rupa.Tulisan("", "redup");

        public PilihIsi(Window w, string judul)
        {
            var atas = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 10) };
            atas.Children.Add(new TextBlock { Text = judul, FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            var chat = Rupa.TombolKecil(w, "Chat saja", () => Pakai(new[] { Jenis.Chat }));
            var semua = Rupa.TombolKecil(w, "Semua", () => Pakai(Jenis.Lengkap()));
            chat.Margin = new Thickness(0);
            foreach (var b in new[] { chat, semua }) { DockPanel.SetDock(b, Dock.Right); atas.Children.Add(b); }
            Panel.Children.Add(atas);

            var baris = new StackPanel();
            foreach (var j in Jenis.Semua)
            {
                bool wajib = j.Kode == Jenis.Chat;
                var ukuran = new TextBlock { Foreground = Rupa.Warna("redup"), HorizontalAlignment = HorizontalAlignment.Right };
                DockPanel.SetDock(ukuran, Dock.Right);
                var isi = new DockPanel();
                isi.Children.Add(ukuran);
                isi.Children.Add(new TextBlock { Text = j.Nama + (wajib ? " (selalu ikut)" : ""), TextTrimming = TextTrimming.CharacterEllipsis });
                var c = new CheckBox { Content = isi, IsChecked = true, IsEnabled = !wajib, Padding = new Thickness(12, 0, 0, 0) };
                AutomationProperties.SetName(c, j.Nama);
                c.Click += (s, e) => Kabari();
                kotak[j.Kode] = c;
                rincian[j.Kode] = ukuran;
                baris.Children.Add(new Border { BorderBrush = Rupa.Warna("garis"), BorderThickness = new Thickness(0, wajib ? 0 : 1, 0, 0), Padding = new Thickness(16, 9, 16, 9), Child = c });
            }
            Panel.Children.Add(Rupa.Bingkai(baris, new Thickness(0)));
            kaki.Margin = new Thickness(0, 10, 0, 0);
            Panel.Children.Add(kaki);
        }

        public HashSet<string> Terpilih { get { return new HashSet<string>(kotak.Where(k => k.Value.IsChecked == true && ((Border)k.Value.Parent).Visibility == Visibility.Visible).Select(k => k.Key)); } }

        public string Kaki { set { kaki.Text = value; } }

        public void Atur(ICollection<string> kode)
        {
            foreach (var k in kotak) k.Value.IsChecked = k.Key == Jenis.Chat || kode.Contains(k.Key);
        }

        /// <summary>Keterangan di kanan tiap jenis, misalnya jumlah dan ukurannya.</summary>
        public void Tulis(Func<string, string> keterangan)
        {
            foreach (var r in rincian) r.Value.Text = keterangan(r.Key);
        }

        /// <summary>Jenis yang tidak ada isinya disembunyikan dan tidak dihitung terpilih. Centangnya sendiri tidak berubah.</summary>
        public void Sembunyikan(ICollection<string> kode)
        {
            foreach (var k in kotak) ((Border)k.Value.Parent).Visibility = kode.Contains(k.Key) ? Visibility.Collapsed : Visibility.Visible;
        }

        void Pakai(ICollection<string> kode) { Atur(kode); Kabari(); }

        void Kabari()
        {
            var b = Berubah;
            if (b != null) b();
        }
    }
}
