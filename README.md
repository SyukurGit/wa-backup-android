# WA Backup Android

[![Build](https://github.com/SyukurGit/wa-backup-android/actions/workflows/build.yml/badge.svg)](https://github.com/SyukurGit/wa-backup-android/actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/SyukurGit/wa-backup-android)](https://github.com/SyukurGit/wa-backup-android/releases/latest)
[![Licence: GPL-3.0](https://img.shields.io/github/license/SyukurGit/wa-backup-android)](LICENSE)

Free, open-source Windows app that backs up WhatsApp from an Android phone to your PC over a USB cable. No Google Drive, no root, no server, no account.

[Baca dalam Bahasa Indonesia](README.id.md)

![List of backups, one per phone](gambar/daftar.png)

> **Status: 0.9.0, beta.** Backup has been tested on one real phone (POCO X3 GT, Android 13) and one virtual Android 12 device. Restore is experimental and turned off by default. The app itself is in Indonesian only for now.

## What it does

- **Backs up chats, photos, videos, voice notes, documents and stickers.** Pick only what you want; the choice is remembered per phone.
- **Keeps every phone separate.** Each phone is recognised on its own and gets its own folder.
- **Copies only what is new** after the first backup, and continues where it stopped if the cable comes loose.
- **Checks the result.** Every file is compared with the phone by checksum. With your 64-digit key, the chat database is also opened and its messages are counted.
- **Never replaces a good backup with a bad one.** A damaged, older or much smaller chat database is stored on the side and flagged.
- **Keeps what you deleted on the phone.** Files removed there stay on the PC.

## Download

From the [latest release](https://github.com/SyukurGit/wa-backup-android/releases/latest):

| File | For |
|---|---|
| `WABackupAndroid-…-Setup.exe` | Normal install. No admin rights needed. |
| `WABackupAndroid-…-Portabel.zip` | No install. Extract anywhere; everything stays in that folder. |

The app is not code-signed yet, so Windows may show "Windows protected your PC". Choose **More info**, then **Run anyway**.

Releases are built by GitHub from the code in this repository, not on someone's laptop. To check a file yourself: `gh attestation verify <file> --repo SyukurGit/wa-backup-android`, or compare it with `SHA256SUMS.txt`.

You need Windows 10 (1903 or newer) or Windows 11, 64-bit. Nothing else has to be installed.

## How to use it

1. Open the app and choose where backups should be stored. An external drive works too.
2. Let it download `adb`, Google's official Android tool. This happens once, straight from Google, about 8 MB.
3. On the phone, turn on USB debugging and plug it in. The app shows the steps.
4. Press **Backup sekarang**.

The app copies the backup WhatsApp itself makes on the phone, usually at 2 am. To include today's messages, first open WhatsApp > Settings > Chats > Chat backup and tap **Back up**.

## Questions

**Can I back up WhatsApp to a PC without Google Drive?**
Yes. Everything goes over USB. The only thing the app gets from the internet is `adb`.

**Does it need root?**
No. It needs USB debugging, a normal Android setting.

**Can I read my chats on the PC with it?**
No. It shows how many messages a backup has and up to when, not the messages.

**Does it work with end-to-end encrypted backups?**
Yes, but what can be checked depends on how the backup is locked:

| WhatsApp backup is locked with | Files copied and compared | Chat content tested |
|---|---|---|
| 64-digit key | Yes | Yes |
| Password | Yes | No |
| Passkey | Yes | No |
| Not locked | Yes | No, only WhatsApp can open it |

**Can I put a backup back on a phone?**
There is a guided 6-step restore, also to a different phone with the same number. Copying back was tested and every file matched. Logging in and tapping **Restore** until the chats appear was **not** tested yet. WhatsApp has to be emptied on the way, so a failure can cost you the chats on that phone. That is why it is off until you turn it on.

**WhatsApp Business, dual WhatsApp, iPhone?**
Not supported.

## Privacy

- Your data goes from the phone to the folder you chose, and nowhere else. No telemetry.
- The backup folder is private. Anyone who has it together with your 64-digit key can read your chats.
- The key is stored as plain text in that folder, so it survives a Windows reinstall. You can choose not to store it.
- Losing a password, passkey or 64-digit key means the backup cannot be opened by anyone, including this app.

## Build it yourself

```
build.cmd
hasil\WABackupAndroid.exe
```

It uses the C# compiler that ships with Windows, so there is nothing to install. More in [CONTRIBUTING.md](CONTRIBUTING.md).

## Help out

- Tried it on another phone? [Tell us how it went](https://github.com/SyukurGit/wa-backup-android/issues/new/choose), good or bad. That is the most useful help right now.
- Looking for something to do? See the [open tasks](https://github.com/SyukurGit/wa-backup-android/issues?q=is%3Aissue+is%3Aopen+label%3A%22help+wanted%22).
- Questions and ideas go in [Discussions](https://github.com/SyukurGit/wa-backup-android/discussions). Security problems go through [SECURITY.md](SECURITY.md).

## Licence

Copyright (C) 2026 SyukurGit. Licensed under [GPL-3.0-or-later](LICENSE).

Not affiliated with, endorsed by, or connected to WhatsApp or Meta. WhatsApp is a trademark of its owner.
