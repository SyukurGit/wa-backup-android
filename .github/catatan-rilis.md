
---

**Yang mana yang diunduh? / Which file?**

- `…-Setup.exe`: dipasang seperti biasa, tanpa izin admin. / Normal install, no admin rights needed.
- `…-Portabel.zip`: tanpa dipasang, ekstrak di mana saja. / No install, extract anywhere.

App ini belum ditandatangani, jadi Windows bisa menampilkan "Windows protected your PC". Pilih **More info**, lalu **Run anyway**.
The app is not code-signed yet, so Windows may warn you. Choose **More info**, then **Run anyway**.

File di sini dirakit GitHub langsung dari kode di repo ini. Untuk memastikannya: / These files are built by GitHub from the code in this repository. To verify:

```
gh attestation verify <file> --repo SyukurGit/wa-backup-android
```
