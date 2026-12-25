# Ikut mengembangkan

*Code and comments are in Indonesian. Issues and pull requests in English are welcome.*

Yang paling dibutuhkan sekarang: orang yang mencoba backup di HP selain POCO X3 GT, dan orang yang mencoba **Kembalikan ke HP** dengan nomor cadangan sampai chat-nya muncul. Laporkan lewat [halaman masalah](https://github.com/SyukurGit/wa-backup-android/issues/new/choose).

## Aturan keselamatan

- Jangan pernah menampilkan atau mencatat isi chat, nama, nomor, nomor seri HP, atau isi `kunci.txt`. Berlaku juga untuk log, laporan, contoh, dan gambar di repo ini.
- App tidak menghapus data di HP. Hapus data, kode SMS, dan Pulihkan selalu ditekan pemiliknya. Pertahankan.
- File di folder backup bisa berupa hard link ke arsip lain: menulis file di tempat ikut mengubah arsip itu. Ganti file selalu dengan hapus lalu pindahkan (`Gudang.Terima`).
- Jangan menguji pengiriman ke folder WhatsApp asli. Perintah `kirim` menolaknya; pakai `--folder-hp` ke folder uji.

## Membuat app

```
build.cmd            membuat hasil\WABackupAndroid.exe (versi portabel, datanya di folder hasil)
rilis.cmd            membuat installer, zip, dan SHA256SUMS.txt di folder rilis (butuh Inno Setup 6)
```

Compiler bawaan Windows hanya mengerti C# 5: tidak ada `$"..."`, `?.`, `nameof`, `out var`. Nomor versi hanya ada di `Program.Versi`. `adb` tidak boleh ikut di repo atau di file rilis, karena lisensinya melarang dibagikan ulang; app mengunduhnya sendiri dari Google.

## Menerbitkan versi baru

1. Naikkan `Program.Versi`, tambah bagian `## <versi>` di atas `CHANGELOG.md`.
2. Setelah masuk `main` dan build-nya hijau: `git tag v<versi>` lalu `git push origin v<versi>`.

GitHub Actions merakit, mencoba pasang dan hapus di Windows yang bersih, lalu menerbitkan rilisnya. Jangan mengunggah file rakitan sendiri.

## Kode (`src`, C# 5, WPF, .NET 4.8 bawaan Windows)

| File | Isi |
|---|---|
| `Program.cs` | pintu masuk, baris perintah, isi laporan |
| `Setelan.cs` | letak file app, setelan, pemilihan folder backup |
| `Jendela.cs`, `Jendela.xaml`, `Rupa.cs`, `PilihIsi.cs` | tampilan; terang/gelap ikut Windows |
| `Persiapan.cs` | layar pertama: pilih folder, unduh adb |
| `HalamanDaftar.cs`, `HalamanSetelan.cs` | daftar backup, ganti nama, isi kunci; setelan |
| `LangkahKembali.cs` | 6 langkah restore |
| `Mesin.cs` | alur backup, cek, kirim |
| `Rak.cs`, `Gudang.cs` | semua backup; satu backup, versi chat, kunci, log |
| `Jenis.cs` | pembagian file menjadi chat, foto, video, suara, dokumen, stiker, lain |
| `Hp.cs` | semua perintah adb, unduhan adb, pemantau colokan |
| `PembacaBackup.cs` | membuka `msgstore.db.crypt15` di memori |

## Folder

Versi instal menaruh `setelan.txt`, `log\`, `laporan\`, dan `adb\` di `%LOCALAPPDATA%\WABackupAndroid`. Versi portabel, ditandai `portabel.txt` di sebelah app, menaruh semuanya di folder app.

```
<folder backup>\<nama HP>\
  WhatsApp\        isi terbaru, susunannya sama dengan folder WhatsApp di HP
  RIWAYAT\         database chat sebelumnya; "(perlu dicek)" = hasil yang janggal
  FILE-LAMA\       file yang digantikan file lain dengan nama yang sama
  kunci.txt        kunci 64 digit, satu per baris; tidak ada kalau pemiliknya memilih tidak menyimpan
  catatan.txt      ringkasan backup terakhir (waktu = detik Unix)
  riwayat.txt      satu baris per backup: waktu|jenis|pesan|file baru|ukuran
```

`catatan.txt`: `id` = sidik dari nomor seri HP yang melanjutkan backup ini; `pilihan` = centang terakhir; `isi` = jenis yang ada di laptop; `ambil_<jenis>` = kapan jenis itu terakhir diambil lengkap; `terkunci` = ya atau tidak, dibaca dari database; `jenis_kunci` = `64`, `sandi`, atau `passkey`, diisi pemiliknya.

## Baris perintah

```
WABackupAndroid.exe daftar     semua backup di laptop
WABackupAndroid.exe cek        kondisi HP dan laptop, tidak mengubah apa pun
WABackupAndroid.exe backup     backup tanpa jendela
WABackupAndroid.exe laporan    membuat file laporan, mencetak lokasinya
WABackupAndroid.exe kirim      menyalin backup ke folder uji di HP (wajib --folder-hp)
Tambahan: --isi chat,foto,video,suara,dokumen,stiker,lain | semua   --dari "nama backup"
          --data <folder backup>  --folder-hp <folder di HP>  --hp <seri adb>  --terang
```

Uji di emulator: `--data <folder kosong> --hp 127.0.0.1:<port> --folder-hp /storage/emulated/0/Download/_uji/WhatsApp`. Tanpa `--hp`, emulator diabaikan. Outputnya baru terlihat kalau dialirkan ke program lain, misalnya `| more`.

## Cara kerja backup

1. HP dikenali dari nomor serinya, disimpan sebagai sidik. HP yang tidak dikenal mendapat folder baru; tidak pernah menebak dari nama atau model. Nomor seri contoh yang dipakai banyak HP (misalnya `0123456789ABCDEF`) ditambah model dan ID Android.
2. Sumber: `/storage/emulated/0/Android/media/com.whatsapp/WhatsApp`, user 0. WA ganda (user 999) tidak disentuh.
3. Media yang dicentang: disalin kalau belum ada atau ukurannya beda, dicocokkan dengan MD5 dari HP. Yang dihapus di HP tetap ada di laptop, dan yang digantikan pindah ke `FILE-LAMA`.
4. Chat selalu ikut: disalin ke folder sementara, dibuka dengan kunci, dites `quick_check`, dihitung pesannya. Baru menggantikan yang lama kalau sehat, tidak lebih lama, dan jumlah pesannya minimal 80% dari sebelumnya. Selain itu disimpan sebagai versi "perlu dicek", dan folder `Backups` juga tidak diganti. `RIWAYAT` menyimpan 5 versi, ditambah versi teruji terakhir dan versi yang pesannya paling banyak.
5. Cadangan yang dikunci kata sandi atau passkey, atau tidak dikunci sama sekali, tidak bisa dibuka dari laptop. File-nya tetap dicocokkan, dan ukuran serta waktunya tetap dibandingkan dengan versi sebelumnya.
6. Dilewati dengan sengaja: `.Statuses`, `.trash`, `.trashed-*`, `.pending-*`, database harian lama di HP.
7. Akun kedua di WhatsApp yang sama (`accounts\<nomor>\`) ikut disalin, chat-nya masuk jenis chat, tapi tidak dites.

## Cara kerja restore

1. Backup semua isi HP sekarang; kalau cadangan buatan WhatsApp lebih tua dari 30 menit, app mengingatkan untuk menekan Cadangkan dulu.
2. Pilih backup HP mana, versi chat, dan jenis isi.
3. Pastikan WhatsApp kosong.
4. Salin, database paling akhir.
5. Pemilik login dan menekan Pulihkan.
6. Cek hasil.

Begitu langkah 6 memastikan WhatsApp sudah login, backup itu pindah menjadi milik HP tujuan. HP asalnya dianggap HP baru kalau dicolok lagi, supaya chat dua HP tidak tercampur.

Login atau belum ditentukan dari **layar WhatsApp** (`Hp.BukaWhatsApp`): `.registration.` = belum, layar daftar chat = sudah. Jangan pakai daftar akun Android: catatannya tetap tersisa setelah Hapus data.

Format `crypt15`: `[panjang kepala][0x01, opsional][kepala protobuf berisi jenis kunci dan IV 16 byte][AES-256-GCM][tag 16][MD5 16]`, isinya zlib berisi SQLite. Kunci AES = HMAC-SHA256 dua tahap dari kunci 64 digit dengan teks `backup encryption`.

## Batasan yang diketahui

- Isi `msgstore-increment-*` ikut disalin, tapi yang dites hanya database dasarnya.
- Pulihkan di WhatsApp butuh nomor yang sama.
- Jalur file di atas 240 huruf disalin satu per satu karena batas adb.

## Status uji

- **HP asli** (POCO X3 GT, Android 13): backup, dan mengirim balik ke folder uji di HP. Semua file cocok MD5.
- **Emulator** (Android 12): dua backup HP berbeda, pilihan jenis isi, langkah restore ke HP lain, kabel lepas, proses diputus lalu dilanjutkan, database terpotong, cadangan lebih lama, kunci salah, nama file aneh dan sangat panjang.
- **Data buatan**: cadangan tanpa kunci, kata sandi, passkey, dan kepala file yang tidak dikenal. Belum pernah dicoba dengan cadangan asli yang dikunci kata sandi atau passkey.
- **Belum pernah diuji**: login dan Pulihkan setelah disalin app ini, dua HP asli yang berbeda, akun kedua di WhatsApp yang sama, dan `Hp.BukaWhatsApp` mengenali WhatsApp yang sudah login di HP asli. Kalau layarnya tidak dikenal, app meminta pemilik mencentang sendiri dan nama layarnya tercatat di log.
