using System;
using System.Collections.Generic;
using System.Linq;

namespace WaBackup
{
    class JumlahIsi
    {
        public int Jumlah;
        public long Ukuran;
    }

    /// <summary>Jenis isi yang bisa dicentang saat backup dan restore. Chat selalu ikut.</summary>
    class Jenis
    {
        public const string Chat = "chat";

        public string Kode, Nama, Pendek;

        public static readonly Jenis[] Semua =
        {
            new Jenis { Kode = Chat, Nama = "Chat", Pendek = "chat" },
            new Jenis { Kode = "foto", Nama = "Foto", Pendek = "foto" },
            new Jenis { Kode = "video", Nama = "Video dan GIF", Pendek = "video" },
            new Jenis { Kode = "suara", Nama = "Voice note dan audio", Pendek = "voice note" },
            new Jenis { Kode = "dokumen", Nama = "Dokumen", Pendek = "dokumen" },
            new Jenis { Kode = "stiker", Nama = "Stiker", Pendek = "stiker" },
            new Jenis { Kode = "lain", Nama = "Lainnya, misalnya pratinjau tautan", Pendek = "lainnya" }
        };

        public static HashSet<string> Lengkap() { return new HashSet<string>(Semua.Select(j => j.Kode)); }

        /// <summary>Menentukan jenis dari jalur file di dalam folder WhatsApp. Folder yang tidak dikenal masuk "lain", supaya tidak ada yang hilang diam-diam.</summary>
        public static string Dari(string jalur)
        {
            jalur = Gudang.Utama(jalur);
            if (jalur.StartsWith("Backups/Stickers/") || jalur.StartsWith(".StickerThumbs/")) return "stiker";
            if (jalur.StartsWith("Databases/") || jalur.StartsWith("Backups/")) return Chat;
            var potong = jalur.Split('/');
            if (potong.Length < 3 || potong[0] != "Media") return "lain";
            string folder = potong[1];
            if (folder.Contains("Sticker")) return "stiker";
            if (folder.EndsWith("Images") || folder.EndsWith("Profile Photos") || folder == "WallPaper") return "foto";
            if (folder.EndsWith("Video") || folder.EndsWith("Video Notes") || folder.EndsWith("Animated Gifs")) return "video";
            if (folder.EndsWith("Voice Notes") || folder.EndsWith("Audio")) return "suara";
            if (folder.EndsWith("Documents")) return "dokumen";
            return "lain";
        }

        public static Dictionary<string, JumlahIsi> Hitung(IEnumerable<FileHp> isi)
        {
            var d = Semua.ToDictionary(j => j.Kode, j => new JumlahIsi());
            foreach (var f in isi)
            {
                var n = d[Dari(f.Jalur)];
                n.Jumlah++;
                n.Ukuran += f.Ukuran;
            }
            return d;
        }

        /// <summary>Kosong berarti semua. Kode yang tidak dikenal diabaikan.</summary>
        public static HashSet<string> Baca(string teks)
        {
            if (string.IsNullOrEmpty(teks) || teks == "semua") return Lengkap();
            var d = new HashSet<string>(teks.Split(',').Select(x => x.Trim()).Where(x => Semua.Any(j => j.Kode == x)));
            d.Add(Chat);
            return d;
        }

        public static string Tulis(ICollection<string> kode)
        {
            return Semua.All(j => kode.Contains(j.Kode)) ? "semua" : string.Join(",", Semua.Where(j => kode.Contains(j.Kode)).Select(j => j.Kode));
        }

        /// <summary>"Semua jenis", "Chat saja", "Chat, foto, dan stiker"</summary>
        public static string Kalimat(ICollection<string> kode)
        {
            if (Semua.All(j => kode.Contains(j.Kode))) return "Semua jenis";
            var nama = Semua.Where(j => kode.Contains(j.Kode)).Select(j => j.Pendek).ToList();
            if (nama.Count == 0) return "Belum ada isinya";
            if (nama.Count == 1) return Teks.Besar(nama[0]) + " saja";
            string akhir = nama[nama.Count - 1];
            nama.RemoveAt(nama.Count - 1);
            return Teks.Besar(string.Join(", ", nama)) + (nama.Count > 1 ? ", dan " : " dan ") + akhir;
        }
    }
}
