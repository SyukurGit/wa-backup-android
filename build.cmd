@echo off
rem Membuat WABackupAndroid.exe dari folder src memakai compiler bawaan Windows (C# 5). Tidak perlu memasang apa pun.
rem Pakai: build.cmd [folder tujuan]   (tanpa tujuan, hasilnya di folder "hasil")
rem Hasilnya versi portabel: backup, setelan, log, dan adb disimpan di folder yang sama dengan app.
setlocal
cd /d "%~dp0"
set "TUJUAN=%~1"
if "%TUJUAN%"=="" set "TUJUAN=hasil"
if not exist "%TUJUAN%" mkdir "%TUJUAN%"
set "NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
"%NET%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /warn:4 /warnaserror+ /codepage:65001 /utf8output ^
  /lib:"%NET%\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll ^
  /r:UIAutomationTypes.dll /r:System.IO.Compression.dll ^
  /win32manifest:src\app.manifest /win32icon:src\app.ico /resource:src\Jendela.xaml,Jendela.xaml ^
  /out:"%TUJUAN%\WABackupAndroid.exe" src\*.cs
if errorlevel 1 (echo GAGAL. Kalau WA Backup Android sedang terbuka, tutup dulu. & exit /b 1)
copy /y PANDUAN.md "%TUJUAN%\" >nul
copy /y LICENSE "%TUJUAN%\" >nul
echo Selama file ini ada, WA Backup Android menyimpan semuanya di folder ini.> "%TUJUAN%\portabel.txt"
echo BERHASIL: %TUJUAN%\WABackupAndroid.exe
