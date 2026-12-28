#ifndef PublishDir
  #error Run AchievementLauncher\release.ps1 to prepare the installation files
#endif
#define Launcher "AchievementLauncher.exe"
#define BuildVersion GetVersionNumbersString(PublishDir + "\" + Launcher)

[Setup]
AppId=Achievement Launcher
AppName=Achievement Launcher
AppVersion={#BuildVersion}
VersionInfoVersion={#BuildVersion}
AppPublisher=Guy3489
AppPublisherURL=https://github.com/Guy3489/achievement-launcher
DefaultDirName={autopf}\AchievementLauncher
DefaultGroupName=Achievement Launcher
OutputDir=dist
OutputBaseFilename=AchievementLauncher-Setup-win-x64
Compression=lzma2/fast
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
UsePreviousAppDir=yes
CloseApplications=yes
RestartApplications=no
UninstallDisplayIcon={app}\{#Launcher}
SetupIconFile=Assets\AchievementLauncher.ico
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\Achievement Launcher"; Filename: "{app}\{#Launcher}"; IconFilename: "{app}\{#Launcher}"; WorkingDir: "{app}"
Name: "{autodesktop}\Achievement Launcher"; Filename: "{app}\{#Launcher}"; IconFilename: "{app}\{#Launcher}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#Launcher}"; WorkingDir: "{app}"; Description: "{cm:LaunchProgram,Achievement Launcher}"; Flags: postinstall nowait skipifsilent runasoriginaluser
