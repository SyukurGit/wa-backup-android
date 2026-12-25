using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;

namespace WaBackup
{
    /// <summary>
    /// Letak file milik app dan setelan yang diingat. Versi instal menaruhnya di %LOCALAPPDATA%\WABackupAndroid, karena folder program tidak selalu boleh ditulisi.
    /// Versi portabel, ditandai file portabel.txt di sebelah app, menaruh semuanya di folder app.
    /// </summary>
    static class Setelan
    {
        public const string Kembalikan = "kembalikan", Otomatis = "otomatis";

        public static readonly string FolderApp = AppDomain.CurrentDomain.BaseDirectory;
        public static readonly bool Portabel = File.Exists(Path.Combine(FolderApp, "portabel.txt"));
        public static readonly string FolderKerja = Portabel ? FolderApp : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Program.NamaRapat);
        static readonly string berkas = Path.Combine(FolderKerja, "setelan.txt");

        public static bool Nyala(string nama, bool bawaan)
        {
            string s;
            return Gudang.BacaBerkas(berkas).TryGetValue(nama, out s) ? s == "ya" : bawaan;
        }

        public static void Simpan(string nama, string nilai)
        {
            Directory.CreateDirectory(FolderKerja);
            var d = Gudang.BacaBerkas(berkas);
            d[nama] = nilai;
            Gudang.TulisBerkas(berkas, d);
        }

        /// <summary>Tempat backup yang dipilih pemilik laptop, atau null kalau belum pernah dipilih. Versi portabel langsung memakai folder BACKUP di sebelahnya.</summary>
        public static string FolderBackup()
        {
            string s;
            if (Gudang.BacaBerkas(berkas).TryGetValue("folder", out s)) return s;
            if (!Portabel) return null;
            s = Path.Combine(FolderApp, "BACKUP");
            try { Directory.CreateDirectory(s); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            return s;
        }
    }

    /// <summary>Memilih dan memeriksa tempat backup di laptop.</summary>
    static class TempatBackup
    {
        const string NamaFolder = Program.Nama;

        // Folder yang isinya diunggah sendiri oleh app lain. Dokumen termasuk di sini kalau OneDrive mengambil alih foldernya.
        static readonly Regex Awan = new Regex(@"\\(OneDrive[^\\]*|Dropbox|Google Drive|My Drive|iCloudDrive)(\\|$)", RegexOptions.IgnoreCase);

        /// <summary>Drive tetap yang paling lega. Di drive Windows dipakai folder pengguna, bukan Dokumen, karena Dokumen sering ikut OneDrive.</summary>
        public static string Usulan()
        {
            var drive = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).OrderByDescending(d => d.AvailableFreeSpace).First().Name;
            bool sistem = string.Equals(drive, Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase);
            return Path.Combine(sistem ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : drive, NamaFolder);
        }

        /// <summary>Folder yang benar-benar dipakai kalau yang ditunjuk "pilihan": backup yang sudah ada dilanjutkan, dan folder yang sudah berisi hal lain tidak dicampuri.</summary>
        public static string Tentukan(string pilihan)
        {
            if (File.Exists(Path.Combine(pilihan, Gudang.BerkasCatatan))) pilihan = Path.GetDirectoryName(pilihan); // yang ditunjuk folder satu HP
            foreach (var f in new[] { pilihan, Path.Combine(pilihan, "BACKUP"), Path.Combine(pilihan, NamaFolder) })
                if (JumlahBackup(f) > 0) return f;
            return !Directory.Exists(pilihan) || !Directory.EnumerateFileSystemEntries(pilihan).Any() ? pilihan : Path.Combine(pilihan, NamaFolder);
        }

        public static int JumlahBackup(string folder)
        {
            return Directory.Exists(folder) ? Directory.EnumerateDirectories(folder).Count(f => File.Exists(Path.Combine(f, Gudang.BerkasCatatan))) : 0;
        }

        /// <returns>Hal yang perlu diketahui sebelum memakai folder itu, atau null.</returns>
        public static string Perhatian(string folder)
        {
            if (Awan.IsMatch(folder)) return "Isi folder ini diunggah ke internet oleh app penyimpanan awan. Foto, video, dan kunci di dalamnya ikut keluar dari laptop.";
            if (new DriveInfo(Path.GetPathRoot(folder)).DriveFormat == "FAT32") return "Disk ini berformat FAT32, jadi file di atas 4 GB tidak bisa disalin ke sana.";
            return null;
        }

        /// <summary>Membuat foldernya, memastikan bisa ditulisi, lalu mengingatnya.</summary>
        public static void Pakai(string folder)
        {
            if (!Setelan.Portabel && (folder + "\\").StartsWith(Setelan.FolderKerja + "\\", StringComparison.OrdinalIgnoreCase))
                throw new Gangguan("Folder itu milik app dan ikut terhapus kalau app-nya dihapus. Pilih folder lain.");
            try
            {
                Directory.CreateDirectory(folder);
                string uji = Path.Combine(folder, "uji-tulis.tmp");
                File.WriteAllText(uji, "");
                File.Delete(uji);
            }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                Log.Tulis("Folder backup ditolak: " + e.Message);
                throw new Gangguan("Folder itu tidak bisa ditulisi. Pilih folder lain.");
            }
            Setelan.Simpan("folder", folder);
        }

        // ---- jendela pilih folder bawaan Windows; WPF di .NET Framework tidak menyediakannya ----

        /// <returns>Folder yang ditunjuk, atau null kalau dibatalkan.</returns>
        public static string Tanya(Window pemilik)
        {
            var d = (IFileDialog)new FileOpenDialog();
            d.SetOptions(0x20 | 0x40 | 0x800); // hanya folder, hanya yang ada di disk, dan harus sudah ada
            d.SetTitle("Pilih tempat menyimpan backup");
            if (d.Show(new WindowInteropHelper(pemilik).Handle) != 0) return null;
            IShellItem hasil;
            string jalur;
            d.GetResult(out hasil);
            hasil.GetDisplayName(0x80058000, out jalur);
            if (jalur.StartsWith(@"\\")) throw new Gangguan("Folder di jaringan belum didukung. Pilih folder di laptop atau di disk luar.");
            return jalur;
        }

        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        class FileOpenDialog { }

        // Urutannya harus sama persis dengan antarmuka aslinya; yang tidak dipakai hanya menjaga tempat.
        [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr pemilik);
            void SetFileTypes();
            void SetFileTypeIndex();
            void GetFileTypeIndex();
            void Advise();
            void Unadvise();
            void SetOptions(uint pilihan);
            void GetOptions();
            void SetDefaultFolder();
            void SetFolder();
            void GetFolder();
            void GetCurrentSelection();
            void SetFileName();
            void GetFileName();
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string judul);
            void SetOkButtonLabel();
            void SetFileNameLabel();
            void GetResult(out IShellItem hasil);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler();
            void GetParent();
            void GetDisplayName(uint bentuk, [MarshalAs(UnmanagedType.LPWStr)] out string nama);
        }
    }
}
