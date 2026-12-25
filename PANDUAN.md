# Panduan WA Backup Android

## Pertama kali

1. Pilih tempat menyimpan backup. Cari drive yang lega, bisa juga disk luar. Jangan di OneDrive atau Google Drive, karena isinya ikut diunggah.
2. Tekan **Unduh dari Google** untuk mengambil `adb`, alat yang dipakai app ini untuk membaca HP. Cukup sekali.
3. Nyalakan USB debugging di HP, lalu colok. Kalau HP bertanya, tekan **Izinkan**.

## Backup

1. Buka app, colok HP.
2. HP baru: centang yang mau diambil, tekan **Backup sekarang**. HP yang sudah pernah dibackup mulai sendiri setelah 5 detik.
3. Tunggu sampai tertulis "Backup selesai".

Yang disalin adalah cadangan yang dibuat WhatsApp di HP, biasanya jam 2 pagi. Mau chat hari ini ikut? Di HP buka WhatsApp > Setelan > Chat > Cadangan chat, tekan **Cadangkan**, baru colok.

Pilihan isi diingat per HP. Mengurangi centang tidak menghapus yang sudah ada di laptop.

## Kunci cadangan

WhatsApp bisa mengunci cadangannya dengan kunci 64 digit, kata sandi, atau passkey. Isi caranya di **Daftar backup** > **Isi kunci**.

- **Kunci 64 digit**: app bisa membuka database chat dan menghitung pesannya setiap kali backup.
- **Kata sandi atau passkey**: backup tetap lengkap, tapi isi chat tidak bisa dites dari laptop.

Simpan salinan kunci atau kata sandinya di tempat lain. Tanpa itu cadangan yang terkunci tidak bisa dibuka siapa pun.

## Melihat backup

Menu **Daftar backup**: isi, versi chat, dan riwayat tiap HP. Di sana juga tempat mengganti nama.

## Kembalikan ke HP (uji coba)

Bawaannya mati, karena belum pernah dites sampai chat benar-benar muncul di WhatsApp. Nyalakan di menu **Kembalikan ke HP**, lalu ikuti 6 langkahnya. Boleh ke HP lain, asal login dengan nomor yang ada di backup.

Salin dulu folder backup ke tempat lain. Di tengah jalan WhatsApp di HP harus dikosongkan.

## Memindahkan folder backup

Tutup app, pindahkan foldernya lewat File Explorer, buka app, lalu tunjuk tempat barunya di **Setelan** > **Ganti folder**.

Menghapus app tidak menghapus folder backup. Versi portabel menyimpan semuanya di folder app, jadi folder itu jangan dihapus.

## Kalau ada masalah

| Gejala | Yang bisa dicoba |
|---|---|
| HP tidak terbaca | Nyalakan USB debugging, buka kunci layar, tekan Izinkan. Sebagian kabel cuma bisa buat ngecas. |
| "HP kebaca tapi bermasalah" | Cabut lalu colok lagi. Tutup app lain yang memakai USB debugging, misalnya emulator. |
| "WhatsApp belum punya backup" | Di HP tekan Cadangkan dulu. |
| "Folder backup tidak ketemu" | Colok disk luarnya, lalu tekan Coba lagi. |
| "Tersalin, tapi chat belum dites" | Isi cara menguncinya di Daftar backup. |
| Kunci di WhatsApp diganti | Isi kunci baru di Daftar backup. Kunci lama tetap disimpan, karena versi lama masih membutuhkannya. |
| "Lebih lama dari yang ada di laptop" | WhatsApp di HP belum membuat cadangan baru. Tekan Cadangkan di HP. |
| Chat di HP jauh lebih sedikit | WhatsApp habis dipasang ulang atau nomornya beda. Backup lama tidak diganti. |
| Setelah dikosongkan, WhatsApp tidak menemukan cadangan | Restart HP setelah menyalin dan sebelum login. |
| Tanggal di layar Pulihkan beda | Jangan lanjut. WhatsApp membaca cadangan lain. |

Belum beres? Menu **Bantuan** > **Buat laporan**. Baca dulu isinya, lalu lampirkan di https://github.com/SyukurGit/wa-backup-android/issues. Isi chat, nomor, nama file, dan kunci tidak ikut.
