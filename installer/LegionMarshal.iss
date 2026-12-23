; Inno Setup 6 script. Run it through tools\publish.ps1, which passes AppVersion, SourceDir and OutputDir.
#ifndef AppVersion
  #error Build the installer with tools\publish.ps1
#endif

[Setup]
; Never change AppId: Windows uses it to recognise updates of the same app.
AppId={{07C11949-DCE0-4A9C-BE03-740DE605CF4E}
AppName=Legion Marshal
AppVersion={#AppVersion}
AppVerName=Legion Marshal {#AppVersion}
AppPublisher=Legion Marshal contributors
AppPublisherURL=https://legion-marshal.github.io/
AppSupportURL=https://github.com/Khisrav/legion-marshal/issues
AppUpdatesURL=https://github.com/Khisrav/legion-marshal/releases
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\Legion Marshal
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
; The app holds this mutex. Setup and uninstall ask the user to quit it first.
AppMutex=Local\LegionMarshal.SingleInstance
CloseApplications=no
LicenseFile={#SourceDir}\LICENSE
SetupIconFile=..\src\LegionMarshal.App\Resources\app.ico
UninstallDisplayIcon={app}\LegionMarshal.exe
OutputDir={#OutputDir}
OutputBaseFilename=LegionMarshal-{#AppVersion}-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: desktopicon; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[InstallDelete]
; Files of the previous version that this one may no longer have.
Type: files; Name: "{app}\*.dll"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Legion Marshal"; Filename: "{app}\LegionMarshal.exe"
Name: "{autodesktop}\Legion Marshal"; Filename: "{app}\LegionMarshal.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\LegionMarshal.exe"; Description: "{cm:LaunchProgram,Legion Marshal}"; Flags: nowait postinstall skipifsilent shellexec

[UninstallRun]
; "Run on Startup" is a scheduled task named LegionMarshal_<user SID>. Settings in %AppData%\LegionMarshal are kept.
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -Command ""Get-ScheduledTask -TaskName 'LegionMarshal_*' -ErrorAction SilentlyContinue | Unregister-ScheduledTask -Confirm:$false"""; Flags: runhidden; RunOnceId: "RemoveStartupTask"
