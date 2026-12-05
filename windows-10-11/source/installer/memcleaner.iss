#define AppName "memcleaner"
#define AppExe "MemCleaner.exe"
#define AppVersion GetFileVersion("..\publish\MemCleaner.exe")

[Setup]
AppId={{7E1B2C4D-5A6F-4C3B-9E2A-1D4F8A0B6C31}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=lordofsunshine
AppCopyright=MIT License, lordofsunshine
VersionInfoVersion={#AppVersion}
VersionInfoCompany=lordofsunshine
VersionInfoDescription=memcleaner setup
DefaultDirName={autopf}\memcleaner
DisableDirPage=yes
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputDir=..\..\installer
OutputBaseFilename=MemCleaner-Setup-win10-win11-{#AppVersion}
SetupIconFile=..\src\MemCleaner\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
PrivilegesRequired=admin
MinVersion=10.0.17763
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[CustomMessages]
english.CreateDesktop=Create a desktop shortcut
russian.CreateDesktop=Создать ярлык на рабочем столе
english.AdditionalShortcuts=Additional shortcuts:
russian.AdditionalShortcuts=Дополнительные ярлыки:
english.UninstallApp=Uninstall memcleaner
russian.UninstallApp=Удалить memcleaner
english.LaunchApp=Launch memcleaner
russian.LaunchApp=Запустить memcleaner

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktop}"; GroupDescription: "{cm:AdditionalShortcuts}"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\{cm:UninstallApp}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\{#AppExe}"; Parameters: "--remove-autostart"; Flags: runhidden waituntilterminated skipifdoesntexist; RunOnceId: "RemoveAutostart"
