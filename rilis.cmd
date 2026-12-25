@echo off
rem Membuat semua file untuk satu rilis di folder "rilis": installer, zip portabel, dan SHA256SUMS.txt.
rem Butuh Inno Setup 6: winget install JRSoftware.InnoSetup
setlocal
cd /d "%~dp0"
for /f tokens^=2^ delims^=^" %%v in ('findstr /c:"const string Versi" src\Program.cs') do set "VERSI=%%v"
set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" (echo GAGAL. Inno Setup 6 belum terpasang. & exit /b 1)

if exist rilis rmdir /s /q rilis
call build.cmd rilis\isi\WABackupAndroid || exit /b 1
"%SystemRoot%\System32\tar.exe" -a -cf "rilis\WABackupAndroid-%VERSI%-Portabel.zip" -C rilis\isi WABackupAndroid || exit /b 1
"%ISCC%" /Qp /DVersi=%VERSI% installer\WABackupAndroid.iss || exit /b 1
powershell -NoProfile -Command "Get-FileHash rilis\*.exe, rilis\*.zip | ForEach-Object { $_.Hash.ToLower() + '  ' + (Split-Path $_.Path -Leaf) } | Set-Content -Encoding ascii rilis\SHA256SUMS.txt" || exit /b 1
rmdir /s /q rilis\isi
echo BERHASIL: WA Backup Android %VERSI% ada di folder rilis
