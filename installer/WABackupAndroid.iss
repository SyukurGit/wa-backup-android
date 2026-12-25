; Installer untuk satu pengguna, tanpa izin admin. Dibuat lewat rilis.cmd, yang mengisi Versi.
; Folder backup dipilih di dalam app, letaknya di luar folder program, dan tidak pernah disentuh oleh installer maupun uninstaller.

[Setup]
AppId={{6E2B0E53-5C1D-4C0B-9E0B-3B7C5B1C9A41}
AppName=WA Backup Android
AppVersion={#Versi}
AppVerName=WA Backup Android {#Versi}
AppPublisher=SyukurGit
AppPublisherURL=https://github.com/SyukurGit/wa-backup-android
AppSupportURL=https://github.com/SyukurGit/wa-backup-android/issues
VersionInfoVersion={#Versi}
AppMutex=WABackupAndroid
PrivilegesRequired=lowest
DefaultDirName={autopf}\WABackupAndroid
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 10 1903, yang pertama membawa .NET Framework 4.8.
MinVersion=10.0.18362
SetupIconFile=..\src\app.ico
UninstallDisplayIcon={app}\WABackupAndroid.exe
UninstallDisplayName=WA Backup Android
WizardStyle=modern dynamic
Compression=lzma2
SolidCompression=yes
OutputDir=..\rilis
OutputBaseFilename=WABackupAndroid-{#Versi}-Setup

[Languages]
Name: "id"; MessagesFile: "Indonesian.isl"

[Messages]
id.ConfirmUninstall=Hapus %1 dari laptop ini?%n%nFolder backup tidak ikut dihapus.

[Tasks]
Name: "desktop"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\rilis\isi\WABackupAndroid\WABackupAndroid.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\rilis\isi\WABackupAndroid\PANDUAN.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\rilis\isi\WABackupAndroid\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\WA Backup Android"; Filename: "{app}\WABackupAndroid.exe"
Name: "{autodesktop}\WA Backup Android"; Filename: "{app}\WABackupAndroid.exe"; Tasks: desktop

[Run]
Filename: "{app}\WABackupAndroid.exe"; Description: "{cm:LaunchProgram,WA Backup Android}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Server adb yang masih hidup mengunci folder adb.
Filename: "{localappdata}\WABackupAndroid\adb\adb.exe"; Parameters: "kill-server"; Flags: runhidden skipifdoesntexist; RunOnceId: "adb"

[UninstallDelete]
; Setelan, log, laporan, dan adb. Backup tidak pernah ada di sini.
Type: filesandordirs; Name: "{localappdata}\WABackupAndroid"
