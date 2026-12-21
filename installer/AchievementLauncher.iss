[Setup]
AppId={{8F6E3C2A-7B41-4E9D-A12C-55B9E104D831}
AppName=Achievement Launcher
AppVersion=1.0.1
AppPublisher=Guy3489
DefaultDirName={autopf}\Achievement Launcher
DefaultGroupName=Achievement Launcher
AllowNoIcons=yes
OutputDir=..\dist
OutputBaseFilename=AchievementLauncher-Setup-1.0.1-x64
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
UninstallDisplayIcon={app}\AchievementLauncher.exe

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Achievement Launcher"; Filename: "{app}\AchievementLauncher.exe"
Name: "{group}\Uninstall Achievement Launcher"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Achievement Launcher"; Filename: "{app}\AchievementLauncher.exe"

[Run]
Filename: "{app}\AchievementLauncher.exe"; Description: "Launch Achievement Launcher"; Flags: nowait postinstall skipifsilent
