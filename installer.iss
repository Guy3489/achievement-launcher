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
DefaultDirName={localappdata}\Programs\AchievementLauncher
DefaultGroupName=Achievement Launcher
OutputDir=dist
OutputBaseFilename=AchievementLauncher-Setup-win-x64
Compression=lzma2/fast
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
ShowLanguageDialog=no
DisableStartupPrompt=yes
DisableWelcomePage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableFinishedPage=yes
UsePreviousAppDir=yes
CloseApplications=yes
RestartApplications=no
UninstallDisplayIcon={app}\{#Launcher}
SetupIconFile=Assets\AchievementLauncher.ico
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\Achievement Launcher"; Filename: "{app}\{#Launcher}"; IconFilename: "{app}\{#Launcher}"; WorkingDir: "{app}"
Name: "{autodesktop}\Achievement Launcher"; Filename: "{app}\{#Launcher}"; IconFilename: "{app}\{#Launcher}"; WorkingDir: "{app}"

[Run]
Filename: "{app}\{#Launcher}"; WorkingDir: "{app}"; Parameters: "{code:StartMode}"; Flags: nowait runasoriginaluser; Check: LaunchRequested

[Code]
var
  Redirected: Boolean;

function StartMode(Param: String): String;
begin
  if Redirected then Result := '--upgrade-machine'
  else Result := '--installed';
end;

function LaunchRequested: Boolean;
begin
  Result := Redirected or (not WizardSilent) or (ExpandConstant('{param:ALSTART|0}') = '1');
end;

procedure InitializeWizard;
var
  Target: String;
begin
  { Previous helpers pass /DIR pointing at their machine-wide installation.
    Install the new build first. It will check the old registration after startup. }
  Target := AddBackslash(Uppercase(ExpandFileName(WizardDirValue)));
  if (Pos(AddBackslash(Uppercase(ExpandConstant('{commonpf64}'))), Target) = 1) or
     (Pos(AddBackslash(Uppercase(ExpandConstant('{commonpf32}'))), Target) = 1) then
  begin
    Redirected := True;
    WizardForm.DirEdit.Text := ExpandConstant('{localappdata}\Programs\AchievementLauncher');
  end;
end;

{ Inno forces its Ready page on a direct launch if no earlier pages were displayed.
  Advance only this installer's own Ready page. Leave OS prompts and errors alone. }
procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpReady) and (not WizardSilent) then
    PostMessage(WizardForm.NextButton.Handle, $00F5, 0, 0);
end;
