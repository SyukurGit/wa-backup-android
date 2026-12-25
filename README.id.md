# WA Backup Android

[![Build](https://github.com/SyukurGit/wa-backup-android/actions/workflows/build.yml/badge.svg)](https://github.com/SyukurGit/wa-backup-android/actions/workflows/build.yml)
[![Rilis](https://img.shields.io/github/v/release/SyukurGit/wa-backup-android)](https://github.com/SyukurGit/wa-backup-android/releases/latest)
[![Lisensi: GPL-3.0](https://img.shields.io/github/license/SyukurGit/wa-backup-android)](LICENSE)

App Windows gratis dan open source untuk backup WhatsApp dari HP Android ke laptop lewat kabel USB. Tanpa Google Drive, tanpa root, tanpa server, tanpa akun.

[Read in English](README.md)

![Daftar backup, satu untuk tiap HP](gambar/daftar.png)

> **Status: 0.9.0, uji coba.** Backup sudah dites di satu HP asli (POCO X3 GT, Android 13) dan satu Android 12 virtual. Fitur mengembalikan ke HP masih percobaan dan bawaannya mati.

## Yang bisa dilakukan

- **Backup chat, foto, video, voice note, dokumen, dan stiker.** Centang yang mau diambil saja; pilihannya diingat per HP.
- **Banyak HP tidak tercampur.** Tiap HP dikenali sendiri dan punya folder sendiri.
- **Hanya menyalin yang baru** setelah backup pertama, dan melanjutkan kalau kabel lepas.
- **Hasilnya dicek.** Setiap file dicocokkan dengan yang di HP. Kalau kunci 64 digit diisi, database chat ikut dibuka dan pesannya dihitung.
- **Backup bagus tidak pernah diganti yang jelek.** Database yang rusak, lebih lama, atau jauh lebih kecil disimpan terpisah dan diberi tanda.
- **Yang dihapus di HP tetap ada di laptop.**

## Unduh

Dari [rilis terbaru](https://github.com/SyukurGit/wa-backup-android/releases/latest):

| File | Untuk |
|---|---|
| `WABackupAndroid-…-Setup.exe` | Dipasang seperti biasa. Tidak butuh izin admin. |
| `WABackupAndroid-…-Portabel.zip` | Tanpa dipasang. Ekstrak di mana saja; semuanya tetap di folder itu. |

App ini belum ditandatangani, jadi Windows bisa menampilkan "Windows protected your PC". Pilih **More info**, lalu **Run anyway**.

File rilis dirakit GitHub langsung dari kode di repo ini, bukan di laptop seseorang. Untuk memastikannya: `gh attestation verify <file> --repo SyukurGit/wa-backup-android`, atau cocokkan dengan `SHA256SUMS.txt`.

Butuh Windows 10 (1903 atau lebih baru) atau Windows 11, 64-bit. Tidak ada lagi yang perlu dipasang.

## Cara pakai

1. Buka app, pilih tempat menyimpan backup. Bisa juga disk luar.
2. Biarkan app mengunduh `adb`, alat Android resmi dari Google. Cukup sekali, langsung dari Google, sekitar 8 MB.
3. Nyalakan USB debugging di HP, lalu colok. Langkahnya ada di layar.
4. Tekan **Backup sekarang**.

Yang disalin adalah cadangan yang dibuat WhatsApp di HP, biasanya jam 2 pagi. Mau chat hari ini ikut? Di HP buka WhatsApp > Setelan > Chat > Cadangan chat, tekan **Cadangkan** dulu.

Panduan lengkap: [PANDUAN.md](PANDUAN.md).

## Pertanyaan

**Bisa backup WhatsApp ke laptop tanpa Google Drive?**
Bisa. Semuanya lewat kabel USB. Yang diambil dari internet hanya `adb`.

**Perlu root?**
Tidak. Yang perlu hanya USB debugging, setelan bawaan Android.

**Bisa baca chat di laptop?**
Tidak. App hanya menampilkan jumlah pesan dan sampai kapan, bukan isinya.

**Bisa untuk cadangan terenkripsi end-to-end?**
Bisa, tapi yang bisa dites tergantung cara menguncinya:

| Cadangan WhatsApp dikunci dengan | File disalin dan dicocokkan | Isi chat dites |
|---|---|---|
| Kunci 64 digit | Ya | Ya |
| Kata sandi | Ya | Tidak |
| Passkey | Ya | Tidak |
| Tidak dikunci | Ya | Tidak, hanya bisa dibuka WhatsApp |

**Bisa dikembalikan ke HP?**
Ada panduan 6 langkah, bisa juga ke HP lain asal nomornya sama. Menyalin balik sudah dites dan semua file cocok. Login lalu menekan **Pulihkan** sampai chat muncul **belum** dites. Di tengah jalan WhatsApp harus dikosongkan, jadi kalau gagal, chat di HP itu bisa hilang. Karena itu fiturnya mati sampai dinyalakan sendiri.

**WhatsApp Business, WA ganda, iPhone?**
Belum didukung.

## Keamanan data

- Data hanya berpindah dari HP ke folder yang dipilih. Tidak ada yang dikirim ke mana pun.
- Folder backup bersifat pribadi. Siapa pun yang punya folder itu dan kunci 64 digitnya bisa membaca chat-nya.
- Kunci disimpan sebagai teks biasa di folder itu, supaya tetap ada walau Windows dipasang ulang. Bisa juga dipilih untuk tidak disimpan.
- Kalau kata sandi, passkey, atau kunci 64 digit hilang, backup tidak bisa dibuka siapa pun, termasuk app ini.

## Membuat sendiri

```
build.cmd
hasil\WABackupAndroid.exe
```

Memakai compiler C# bawaan Windows, jadi tidak ada yang perlu dipasang. Rinciannya di [CONTRIBUTING.md](CONTRIBUTING.md).

## Ikut membantu

- Sudah mencoba di HP lain? [Ceritakan hasilnya](https://github.com/SyukurGit/wa-backup-android/issues/new/choose), berhasil atau tidak. Itu bantuan yang paling berguna sekarang.
- Mau ikut mengerjakan? Lihat [tugas yang terbuka](https://github.com/SyukurGit/wa-backup-android/issues?q=is%3Aissue+is%3Aopen+label%3A%22help+wanted%22).
- Pertanyaan dan ide: [Discussions](https://github.com/SyukurGit/wa-backup-android/discussions). Celah keamanan: [SECURITY.md](SECURITY.md).

## Lisensi

Hak cipta (C) 2026 SyukurGit. Lisensi [GPL-3.0-or-later](LICENSE).

App ini tidak berhubungan dengan WhatsApp atau Meta. WhatsApp adalah merek dagang pemiliknya.
