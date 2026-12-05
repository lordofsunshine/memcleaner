#define AppName "memcleaner"
#define AppExe "MemCleaner.exe"
#define AppVersion GetFileVersion("..\MemCleanerLegacy\bin\Release\MemCleaner.exe")

[Setup]
AppId={{C4A1F0D2-8E37-4B62-9F1C-7A5B3D2E9C41}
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
LicenseFile=..\..\LICENSE
OutputDir=..\..\installer
OutputBaseFilename=MemCleaner-Legacy-7-8.1-Setup-{#AppVersion}
SetupIconFile=..\..\..\shared\MemCleanerLegacy\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
PrivilegesRequired=admin
MinVersion=6.1
OnlyBelowVersion=10.0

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
Source: "..\MemCleanerLegacy\bin\Release\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\{cm:UninstallApp}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\{#AppExe}"; Parameters: "--remove-autostart"; Flags: runhidden waituntilterminated skipifdoesntexist; RunOnceId: "RemoveAutostart"

[Code]
function InitializeSetup(): Boolean;
var
  Installed: Cardinal;
  ServicePack: Cardinal;
begin
  Result := True;
  if not RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v3.5', 'Install', Installed)
    or (Installed <> 1)
    or not RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v3.5', 'SP', ServicePack)
    or (ServicePack < 1) then
  begin
    MsgBox('memcleaner requires Microsoft .NET Framework 3.5 SP1. Install it before continuing.', mbError, MB_OK);
    Result := False;
  end;
end;
