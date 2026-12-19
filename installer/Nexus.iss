; NEXUS Desktop 0.2.2 Critical Fix & Personalization — Inno Setup script
; AppId is kept from 0.1.0 so the new version installs over the old one.

#define MyAppName "NEXUS Desktop"
#define MyAppVersion "0.2.2"
#define MyAppPublisher "PONCHICK10"
#define MyAppURL "https://github.com/PONCHICK10/Nexus-Desktop"
#define MyAppExeName "Nexus.exe"

[Setup]
AppId={{AF9839C7-9B3C-49E9-AB74-26F434F9A651}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
DefaultDirName={localappdata}\Programs\NexusDesktop
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\output
OutputBaseFilename=Nexus-Setup
SetupIconFile=..\src\Nexus\Assets\Nexus.ico
WizardSmallImageFile=WizardSmall.bmp
WizardImageFile=WizardLarge.bmp
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\Nexus.exe
UninstallDisplayName={#MyAppName}
CloseApplications=yes
VersionInfoVersion={#MyAppVersion}
VersionInfoProductTextVersion={#MyAppVersion}
VersionInfoProductName={#MyAppName}

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; GroupDescription: "Дополнительные ярлыки:"
Name: "startup"; Description: "Запускать {#MyAppName} вместе с Windows"; GroupDescription: "Автозапуск:"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\NEXUS Desktop — Безопасный режим"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--safe-mode"
Name: "{group}\NEXUS Desktop — Диагностика"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--diagnostics"
Name: "{group}\Удалить {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{userdesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "NexusDesktop"; ValueData: """{app}\{#MyAppExeName}"" --tray"; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Запустить {#MyAppName}"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    RegDeleteValue(HKCU,
      'Software\Microsoft\Windows\CurrentVersion\Run',
      'NexusDesktop');
end;
