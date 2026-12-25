using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WaBackup
{
    /// <summary>Semua backup di laptop: satu folder untuk tiap HP di dalam folder backup.</summary>
    class Rak
    {
        const int PanjangNama = 40;

        public string Folder; // null selama pemilik laptop belum memilih tempatnya

        public Rak(string folder) { Folder = folder; }

        /// <summary>False juga kalau foldernya di disk luar yang sedang tidak dicolok. Folder yang hilang tidak pernah dibuat ulang diam-diam.</summary>
        public bool Siap { get { return Folder != null && Directory.Exists(Folder); } }

        public long RuangKosong { get { return new DriveInfo(Path.GetPathRoot(Folder)).AvailableFreeSpace; } }

        public List<Gudang> Semua()
        {
            if (!Siap) return new List<Gudang>();
            return Directory.GetDirectories(Folder).Select(f => new Gudang(f)).Where(g => g.Ada)
                .OrderByDescending(g => Gudang.Nilai(g.BacaCatatan(), "waktu_backup")).ThenBy(g => g.Nama, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static string Id(Dictionary<string, string> catatan)
        {
            string s;
            return catatan.TryGetValue("id", out s) ? s : "";
        }

        /// <summary>Backup milik HP ini, atau null kalau HP-nya belum pernah dibackup.</summary>
        public Gudang Untuk(string idHp) { return Semua().FirstOrDefault(g => Id(g.BacaCatatan()) == idHp); }

        public Gudang Buat(InfoHp info)
        {
            var g = new Gudang(FolderBebas(NamaAman(info.Nama)));
            Directory.CreateDirectory(g.Folder);
            g.TulisCatatan(new Dictionary<string, string> { { "id", info.Id }, { "hp", info.Nama } });
            return g;
        }

        /// <summary>
        /// HP ini seterusnya melanjutkan backup tersebut. Satu HP satu backup dan sebaliknya: sambungan lama HP ini dilepas,
        /// dan HP asal backup itu nanti dianggap HP baru, supaya chat dari dua HP tidak pernah tercampur.
        /// </summary>
        public void Sambungkan(Gudang tujuan, string idHp)
        {
            foreach (var g in Semua())
            {
                var c = g.BacaCatatan();
                bool harus = g.Folder == tujuan.Folder;
                if ((Id(c) == idHp) == harus) continue;
                if (harus) c["id"] = idHp;
                else c.Remove("id");
                g.TulisCatatan(c);
            }
        }

        /// <returns>Backup dengan nama barunya. Kalau nama itu sudah dipakai backup lain, ditambah angka.</returns>
        public Gudang GantiNama(Gudang g, string nama)
        {
            nama = NamaAman(nama);
            if (nama == g.Nama) return g;
            string tujuan = FolderBebas(nama);
            try { Directory.Move(g.Folder, tujuan); }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                throw new Gangguan("Nama belum bisa diganti karena folder backup-nya sedang dibuka program lain. Tutup dulu, lalu coba lagi.");
            }
            return new Gudang(tujuan);
        }

        string FolderBebas(string nama)
        {
            string p = Path.Combine(Folder, nama);
            for (int i = 2; Directory.Exists(p); i++) p = Path.Combine(Folder, nama + " " + i);
            return p;
        }

        static string NamaAman(string nama)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) nama = nama.Replace(c, ' ');
            nama = Regex.Replace(nama, @"\s+", " ").Trim(' ', '.');
            if (nama.Length > PanjangNama) nama = nama.Substring(0, PanjangNama).Trim(' ', '.');
            // CON, NUL, COM1 dan sejenisnya dipakai Windows sendiri.
            return nama.Length == 0 || Regex.IsMatch(nama, @"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase) ? ("HP " + nama).Trim() : nama;
        }
    }
}
