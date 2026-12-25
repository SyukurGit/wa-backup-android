using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace WaBackup
{
    enum Uji
    {
        Rusak,      // jangan dipakai
        BelumBisa,  // tidak ada tanda kerusakan, tapi isinya tidak bisa dibuka dari laptop
        Baik        // sudah dibuka dan lolos pemeriksaan
    }

    class IsiBackup
    {
        public Uji Uji = Uji.Rusak;
        public bool Terkunci;     // cadangan terenkripsi end-to-end: butuh kunci 64 digit, kata sandi, atau passkey pemiliknya
        public bool TanpaKunci;   // cadangan biasa: kuncinya dipegang WhatsApp, pemiliknya tidak perlu mengisi apa pun
        public byte[] Kunci;      // kunci yang cocok, null kalau belum ada
        public long Pesan, Chat, Sampai;
        public string Masalah = "";

        /// <summary>Isi backup ini butuh kunci yang belum ada di laptop.</summary>
        public bool PerluKunci { get { return Uji == Uji.BelumBisa && Terkunci && Kunci == null; } }
    }

    /// <summary>
    /// Membuka msgstore.db.crypt15 di memori (isi chat tidak pernah ditulis ke disk) untuk memastikan backup bisa dipulihkan.
    /// Susunan file: [1 byte panjang kepala][1 byte 0x01, opsional][kepala protobuf berisi jenis kunci dan IV][isi AES-256-GCM][tag 16][md5 16].
    /// Setelah dibuka isinya zlib berisi database SQLite. Cadangan tanpa kunci pemilik (crypt12, crypt14) memakai kunci yang hanya dipegang WhatsApp.
    /// </summary>
    static class PembacaBackup
    {
        const int Tag = 16, Ekor = 16;
        const long BatasUji = 1900L << 20;
        const string TerlaluBesar = "chat-nya terlalu besar untuk dites di laptop ini";

        public static IsiBackup Periksa(string file, List<byte[]> kunci)
        {
            var hasil = new IsiBackup();
            long ukuran = new FileInfo(file).Length;
            if (ukuran < 1024) { hasil.Masalah = "file backup terlalu kecil"; return hasil; }
            hasil.Uji = Uji.BelumBisa;
            hasil.Masalah = TerlaluBesar;
            if (ukuran > BatasUji) return hasil;
            byte[] b;
            try { b = File.ReadAllBytes(file); }
            catch (OutOfMemoryException) { return hasil; }

            int awalKepala = b[1] == 1 ? 2 : 1;
            int awalIsi = awalKepala + b[0];
            int iv = -1;
            for (int i = awalKepala; i + 18 <= awalIsi; i++)
                if (b[i] == 0x0A && b[i + 1] == 0x10) { iv = i + 2; break; }
            hasil.Terkunci = iv >= 0 && b[awalKepala] == 0x08 && b[awalKepala + 1] == 0x01;
            if (!hasil.Terkunci)
            {
                // Jenis kunci 0, atau langsung ke isian crypt14, berarti kuncinya dari WhatsApp. Selain itu jangan ditebak.
                hasil.TanpaKunci = b[awalKepala] == 0x08 && b[awalKepala + 1] == 0x00 || b[awalKepala] == 0x12;
                hasil.Masalah = hasil.TanpaKunci ? "cadangannya tidak memakai kunci 64 digit, jadi hanya bisa dibuka WhatsApp" : "cara menguncinya tidak dikenal app ini";
                return hasil;
            }

            using (var md5 = MD5.Create())
            {
                var sidik = md5.ComputeHash(b, 0, b.Length - Ekor);
                for (int i = 0; i < Ekor; i++)
                    if (sidik[i] != b[b.Length - Ekor + i]) { hasil.Uji = Uji.Rusak; hasil.Masalah = "file backup rusak atau terpotong"; return hasil; }
            }

            int akhirIsi = b.Length - Ekor - Tag;
            foreach (var k in kunci)
                if (BukaGcm(KunciAes(k), b, iv, awalIsi, akhirIsi)) { hasil.Kunci = k; break; }
            if (hasil.Kunci == null) { hasil.Masalah = "cadangannya dikunci dan kuncinya belum diisi"; return hasil; }

            byte[] db;
            try
            {
                using (var masuk = new DeflateStream(new MemoryStream(b, awalIsi + 2, akhirIsi - awalIsi - 2), CompressionMode.Decompress))
                using (var keluar = new MemoryStream((int)Math.Min(b.Length * 3L, 1L << 30)))
                {
                    masuk.CopyTo(keluar);
                    db = keluar.ToArray();
                }
            }
            catch (InvalidDataException) { hasil.Uji = Uji.Rusak; hasil.Masalah = "isi backup rusak"; return hasil; }
            catch (IOException) { hasil.Masalah = TerlaluBesar; return hasil; } // hasil bukaannya lewat dari 2 GB
            catch (OutOfMemoryException) { hasil.Masalah = TerlaluBesar; return hasil; }
            BacaDatabase(db, hasil);
            return hasil;
        }

        static byte[] KunciAes(byte[] kunci)
        {
            using (var h = new HMACSHA256(new byte[32]))
            using (var h2 = new HMACSHA256(h.ComputeHash(kunci)))
                return h2.ComputeHash(Encoding.ASCII.GetBytes("backup encryption\x01"));
        }

        /// <summary>Memeriksa tag lalu membuka isi di tempat. .NET hanya mendukung IV 12 byte, WhatsApp memakai 16.</summary>
        static bool BukaGcm(byte[] kunci, byte[] b, int iv, int awal, int akhir)
        {
            using (var aes = new AesCryptoServiceProvider { Key = kunci, Mode = CipherMode.ECB, Padding = PaddingMode.None })
            using (var e = aes.CreateEncryptor())
            {
                var h = new byte[16];
                e.TransformBlock(new byte[16], 0, 16, h, 0);
                var g = new Ghash(h);

                g.Tambah(b, iv, 16);
                g.Tutup(0, 16);
                var hitung = g.Ambil();
                var topeng = new byte[16];
                e.TransformBlock(hitung, 0, 16, topeng, 0);

                g.Tambah(b, awal, akhir - awal);
                g.Tutup(0, akhir - awal);
                var tag = g.Ambil();
                int beda = 0;
                for (int i = 0; i < 16; i++) beda |= tag[i] ^ topeng[i] ^ b[akhir + i];
                if (beda != 0) return false;

                uint n = (uint)(hitung[12] << 24 | hitung[13] << 16 | hitung[14] << 8 | hitung[15]);
                var pencacah = new byte[1 << 20];
                var aliran = new byte[1 << 20];
                for (int p = awal; p < akhir; p += pencacah.Length)
                {
                    for (int i = 0; i < pencacah.Length; i += 16)
                    {
                        n++;
                        Buffer.BlockCopy(hitung, 0, pencacah, i, 12);
                        pencacah[i + 12] = (byte)(n >> 24);
                        pencacah[i + 13] = (byte)(n >> 16);
                        pencacah[i + 14] = (byte)(n >> 8);
                        pencacah[i + 15] = (byte)n;
                    }
                    e.TransformBlock(pencacah, 0, pencacah.Length, aliran, 0);
                    int panjang = Math.Min(pencacah.Length, akhir - p);
                    for (int i = 0; i < panjang; i++) b[p + i] ^= aliran[i];
                }
                return true;
            }
        }

        class Ghash
        {
            readonly ulong[] atas = new ulong[16 * 256], bawah = new ulong[16 * 256];
            ulong ya, yb;

            public Ghash(byte[] h)
            {
                ulong a = Besar(h, 0), b = Besar(h, 8);
                for (int bit = 0; bit < 128; bit++)
                {
                    int dasar = bit / 8 * 256, topeng = 0x80 >> (bit % 8);
                    for (int v = 0; v < 256; v++)
                        if ((v & topeng) != 0) { atas[dasar + v] ^= a; bawah[dasar + v] ^= b; }
                    bool sisa = (b & 1) != 0;
                    b = b >> 1 | a << 63;
                    a >>= 1;
                    if (sisa) a ^= 0xE100000000000000UL;
                }
            }

            static ulong Besar(byte[] b, int i)
            {
                ulong v = 0;
                for (int k = 0; k < 8; k++) v = v << 8 | b[i + k];
                return v;
            }

            void Kali(ulong a, ulong b)
            {
                a ^= ya; b ^= yb;
                ulong x = 0, y = 0;
                for (int i = 0; i < 8; i++)
                {
                    int k = i * 256 + (int)(a >> (56 - 8 * i) & 0xFF);
                    x ^= atas[k]; y ^= bawah[k];
                    k = (i + 8) * 256 + (int)(b >> (56 - 8 * i) & 0xFF);
                    x ^= atas[k]; y ^= bawah[k];
                }
                ya = x; yb = y;
            }

            public void Tambah(byte[] b, int mulai, int panjang)
            {
                int i = mulai, penuh = mulai + panjang / 16 * 16;
                for (; i < penuh; i += 16) Kali(Besar(b, i), Besar(b, i + 8));
                if (panjang % 16 == 0) return;
                var sisa = new byte[16];
                Buffer.BlockCopy(b, i, sisa, 0, panjang % 16);
                Kali(Besar(sisa, 0), Besar(sisa, 8));
            }

            public void Tutup(long tambahan, long isi) { Kali((ulong)tambahan * 8, (ulong)isi * 8); }

            /// <summary>Mengambil hasil dan mengosongkan hitungan untuk pemakaian berikutnya.</summary>
            public byte[] Ambil()
            {
                var r = new byte[16];
                for (int i = 0; i < 8; i++) { r[i] = (byte)(ya >> (56 - 8 * i)); r[i + 8] = (byte)(yb >> (56 - 8 * i)); }
                ya = yb = 0;
                return r;
            }
        }

        static void BacaDatabase(byte[] db, IsiBackup hasil)
        {
            if (db.Length < 100 || Encoding.ASCII.GetString(db, 0, 15) != "SQLite format 3") { hasil.Uji = Uji.Rusak; hasil.Masalah = "isi backup bukan database chat"; return; }
            db[18] = db[19] = 1; // tanda mode WAL dimatikan; database di memori tidak punya file WAL

            var pin = GCHandle.Alloc(db, GCHandleType.Pinned);
            IntPtr c = IntPtr.Zero;
            try
            {
                if (sqlite3_open_v2(Encoding.ASCII.GetBytes(":memory:\0"), out c, 2, IntPtr.Zero) != 0 ||
                    sqlite3_deserialize(c, Encoding.ASCII.GetBytes("main\0"), pin.AddrOfPinnedObject(), db.LongLength, db.LongLength, 4) != 0)
                {
                    hasil.Masalah = "database chat tidak bisa dibuka";
                    return;
                }
                string cek = Tanya(c, "pragma quick_check(1)");
                if (cek != "ok") { hasil.Uji = Uji.Rusak; hasil.Masalah = "database chat di dalam backup rusak"; Log.Tulis("quick_check: " + cek); return; }
                hasil.Pesan = Angka(Tanya(c, "select count(*) from message"));
                hasil.Chat = Angka(Tanya(c, "select count(*) from chat"));
                hasil.Sampai = Angka(Tanya(c, "select max(timestamp)/1000 from message"));
                if (hasil.Pesan > 0) { hasil.Uji = Uji.Baik; hasil.Masalah = ""; }
                else { hasil.Uji = Uji.Rusak; hasil.Masalah = "backup ini tidak berisi pesan"; }
            }
            catch (EntryPointNotFoundException) { hasil.Masalah = "Windows ini terlalu lama untuk mengetes isi chat, perbarui lewat Windows Update"; } // SQLite bawaannya belum punya sqlite3_deserialize
            finally
            {
                if (c != IntPtr.Zero) sqlite3_close(c);
                pin.Free();
            }
        }

        static long Angka(string s)
        {
            long v;
            return long.TryParse(s, out v) ? v : 0;
        }

        static string Tanya(IntPtr c, string sql)
        {
            IntPtr s;
            if (sqlite3_prepare_v2(c, Encoding.UTF8.GetBytes(sql + "\0"), -1, out s, IntPtr.Zero) != 0) return "gagal: " + Marshal.PtrToStringAnsi(sqlite3_errmsg(c));
            try { return sqlite3_step(s) == 100 ? Marshal.PtrToStringAnsi(sqlite3_column_text(s, 0)) : "gagal: " + Marshal.PtrToStringAnsi(sqlite3_errmsg(c)); }
            finally { sqlite3_finalize(s); }
        }

        // SQLite bawaan Windows, jadi tidak perlu membawa pustaka tambahan.
        const string Dll = "winsqlite3.dll";
        [DllImport(Dll)] static extern int sqlite3_open_v2(byte[] nama, out IntPtr db, int mode, IntPtr vfs);
        [DllImport(Dll)] static extern int sqlite3_deserialize(IntPtr db, byte[] skema, IntPtr isi, long ukuran, long tampung, uint mode);
        [DllImport(Dll)] static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int panjang, out IntPtr perintah, IntPtr sisa);
        [DllImport(Dll)] static extern int sqlite3_step(IntPtr perintah);
        [DllImport(Dll)] static extern IntPtr sqlite3_column_text(IntPtr perintah, int kolom);
        [DllImport(Dll)] static extern int sqlite3_finalize(IntPtr perintah);
        [DllImport(Dll)] static extern IntPtr sqlite3_errmsg(IntPtr db);
        [DllImport(Dll)] static extern int sqlite3_close(IntPtr db);
    }
}
