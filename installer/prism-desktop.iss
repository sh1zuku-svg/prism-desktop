#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId={{D4B9E35A-8B41-4A1E-9C14-2F9E4A0B7C11}
AppName=Prism
AppVerName=Prism {#AppVersion}
AppPublisher=sh1zuku-svg
AppPublisherURL=https://github.com/sh1zuku-svg/prism-desktop
AppSupportURL=https://github.com/sh1zuku-svg/prism-desktop/issues
DefaultDirName={autopf}\Prism
DefaultGroupName=Prism
AllowNoIcons=yes
LicenseFile=..\LICENSE
SetupIconFile=..\src\Prism.Desktop\Assets\prism.ico
UninstallDisplayIcon={app}\PrismDesktop.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist
OutputBaseFilename=prism-desktop-setup-v{#AppVersion}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Prism"; Filename: "{app}\PrismDesktop.exe"
Name: "{group}\{cm:UninstallProgram,Prism}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Prism"; Filename: "{app}\PrismDesktop.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\PrismDesktop.exe"; Description: "{cm:LaunchProgram,Prism}"; Flags: nowait postinstall skipifsilent
