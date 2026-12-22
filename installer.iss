[Setup]
AppName=Achievement Launcher
AppVersion=1.0.0
AppPublisher=Guy3489
DefaultDirName={autopf}\AchievementLauncher
DefaultGroupName=Achievement Launcher
OutputDir=.\dist
OutputBaseFilename=AchievementLauncher-Setup-win-x64
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\AchievementLauncher.exe

[Files]
Source: "AchievementLauncher\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Achievement Launcher"; Filename: "{app}\AchievementLauncher.exe"
Name: "{autodesktop}\Achievement Launcher"; Filename: "{app}\AchievementLauncher.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; GroupDescription: "Дополнительные ярлыки:"
