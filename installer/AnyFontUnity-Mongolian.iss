; AnyFontUnity Mongolian - Windows installer (Inno Setup 6)
; Built by build-mongolian.ps1 after the app publish step.
; Source files come from ..\dist\AnyFontUnity (self-contained publish).

#define MyAppName "AnyFontUnity Mongolian"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Tsogt (AshinaKun) / AnyFontUnity contributors"
#define MyAppExeName "AnyFontUnity.exe"

[Setup]
AppId={{8F3A2C41-6B7D-4E9A-A1C2-4D4F4E474F4C}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL=https://github.com/AshinaKun/AnyFontUnity
DefaultDirName={autopf}\AnyFontUnity Mongolian
DefaultGroupName=AnyFontUnity Mongolian
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputDir=..\dist
OutputBaseFilename=AnyFontUnity-Mongolian-Setup
SetupIconFile=..\src\dotnet\AnyFontUnity.UI\Assets\AnyFontUnity.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"

[Files]
Source: "..\dist\AnyFontUnity\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\AnyFontUnity Mongolian"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\AnyFontUnity Mongolian"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch AnyFontUnity Mongolian"; Flags: nowait postinstall skipifsilent
