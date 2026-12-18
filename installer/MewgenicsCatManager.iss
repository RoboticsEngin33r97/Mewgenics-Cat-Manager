; Inno Setup script for Mewgenics Cat Manager.
; Built by .github/workflows/build.yml from the self-contained single-file exe (no .NET install needed).
; Local build: publish to artifacts\publish (see docs/RELEASING.md), then
;   ISCC.exe /DAppVersion=0.4.0 installer\MewgenicsCatManager.iss

#define AppName "Mewgenics Cat Manager"
#define AppExe "MewgenicsCatManager.exe"
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish"
#endif

[Setup]
AppId={{8B7A3F52-6C1E-4D2B-9A4F-3E5C7D9B1A20}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Unofficial fan project
AppPublisherURL=https://github.com/RoboticsEngin33r97/Mewgenics-Cat-Manager
AppSupportURL=https://github.com/RoboticsEngin33r97/Mewgenics-Cat-Manager/issues
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Installs for the current user without administrator rights; the dialog offers all users instead.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts
OutputBaseFilename=MewgenicsCatManager-Setup-{#AppVersion}
SetupIconFile=..\src\CatManager.WPF\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
LicenseFile=..\LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

; Notes, tags and settings live in %LOCALAPPDATA%\MewgenicsCatManager and are kept on uninstall.
