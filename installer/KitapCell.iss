; KitapCell Windows kurulumu (Inno Setup 6).
; Önce:  ./build/publish.ps1 -Version 1.0.0     Sonra:  iscc /DAppVersion=1.0.0 installer/KitapCell.iss
;
; İki kurulum biçimi:
;  - Masaüstü (varsayılan): KitapCell.exe tepside çalışır, veri %LOCALAPPDATA%\KitapCell
;  - Windows servisi (isteğe bağlı görev): oturum açılmasa da çalışır, veri %ProgramData%\KitapCell,
;    ağa açık (0.0.0.0:5000) ve güvenlik duvarı kuralı eklenir.
; Veriler program klasöründe değildir; kaldırma veriyi silmez.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId={{7C1B5E3A-4F2D-4C8B-9E61-2A9F3D5B7C10}
AppName=KitapCell
AppVersion={#AppVersion}
AppPublisher=Yağız Erhan Tan
AppPublisherURL=https://github.com/yagizerhan/KitapCell
AppSupportURL=https://github.com/yagizerhan/KitapCell/issues
AppUpdatesURL=https://github.com/yagizerhan/KitapCell/releases
LicenseFile=..\LICENSE
DefaultDirName={autopf}\KitapCell
DefaultGroupName=KitapCell
OutputDir=..\publish
OutputBaseFilename=KitapCell-{#AppVersion}-setup
SetupIconFile=..\server\src\KitapCell.Desktop\kitapcell.ico
UninstallDisplayIcon={app}\KitapCell.exe
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "desktopicon"; Description: "Masaüstüne kısayol koy"; Flags: unchecked
Name: "autostart"; Description: "Windows açılınca KitapCell'i tepside başlat"; Flags: unchecked
Name: "service"; Description: "Windows servisi olarak kur (kütüphane bilgisayarı: oturum açılmasa da çalışır, ağa açık)"; Flags: unchecked

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\KitapCell"; Filename: "{app}\KitapCell.exe"
Name: "{group}\KitapCell'i kaldır"; Filename: "{uninstallexe}"
Name: "{autodesktop}\KitapCell"; Filename: "{app}\KitapCell.exe"; Tasks: desktopicon
Name: "{userstartup}\KitapCell"; Filename: "{app}\KitapCell.exe"; Tasks: autostart

[Run]
; Servis: önce varsa eskisini durdur, sonra kur ve başlat.
Filename: "{sys}\sc.exe"; Parameters: "stop KitapCell"; Flags: runhidden; Tasks: service
Filename: "{sys}\sc.exe"; Parameters: "delete KitapCell"; Flags: runhidden; Tasks: service
Filename: "{sys}\sc.exe"; Parameters: "create KitapCell binPath= ""\""{app}\KitapCell.Server.exe\"" --urls http://0.0.0.0:5000"" start= auto DisplayName= ""KitapCell"""; Flags: runhidden; Tasks: service
Filename: "{sys}\sc.exe"; Parameters: "description KitapCell ""KitapCell kütüphane sunucusu"""; Flags: runhidden; Tasks: service
Filename: "{sys}\sc.exe"; Parameters: "failure KitapCell reset= 86400 actions= restart/5000/restart/5000/restart/60000"; Flags: runhidden; Tasks: service
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""KitapCell"" dir=in action=allow protocol=TCP localport=5000 profile=private,domain"; Flags: runhidden; Tasks: service
Filename: "{sys}\sc.exe"; Parameters: "start KitapCell"; Flags: runhidden; Tasks: service
Filename: "http://127.0.0.1:5000"; Description: "KitapCell'i tarayıcıda aç"; Flags: postinstall shellexec nowait skipifsilent; Tasks: service
Filename: "{app}\KitapCell.exe"; Description: "KitapCell'i başlat"; Flags: postinstall nowait skipifsilent; Tasks: not service

[UninstallRun]
Filename: "{sys}\sc.exe"; Parameters: "stop KitapCell"; Flags: runhidden; RunOnceId: "StopService"
Filename: "{sys}\sc.exe"; Parameters: "delete KitapCell"; Flags: runhidden; RunOnceId: "DeleteService"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""KitapCell"""; Flags: runhidden; RunOnceId: "DeleteFirewall"
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM KitapCell.exe"; Flags: runhidden; RunOnceId: "KillShell"
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM KitapCell.Server.exe"; Flags: runhidden; RunOnceId: "KillServer"
