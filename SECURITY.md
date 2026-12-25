# Security

Please report security problems privately through [Report a vulnerability](https://github.com/SyukurGit/wa-backup-android/security/advisories/new), not in a public issue. Never include real chats, phone numbers or a real 64-digit key.

Only the latest release gets fixes.

What matters most here:

- chats, keys, phone numbers or serial numbers ending up in logs, reports, or anywhere outside the backup folder
- anything that makes the app write to or delete WhatsApp data on the phone without the owner doing it
- a damaged or tampered backup replacing a good one, or running code on the PC
- the `adb` download being replaced by something else

Known and by design: the 64-digit key is stored as plain text in the backup folder unless you choose not to store it. Anyone who can read that folder can use it.

---

# Keamanan

Laporkan celah keamanan secara tertutup lewat [Report a vulnerability](https://github.com/SyukurGit/wa-backup-android/security/advisories/new), bukan lewat issue. Jangan sertakan chat, nomor HP, atau kunci 64 digit yang asli. Perbaikan hanya untuk rilis terbaru.
