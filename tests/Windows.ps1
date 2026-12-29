$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Installation tests are restricted to disposable GitHub runners'
}
$testRoot = Join-Path $env:RUNNER_TEMP "Launcher тест $([guid]::NewGuid())"
$installed = Join-Path $env:LOCALAPPDATA 'Programs\AchievementLauncher'
$portable = Join-Path $testRoot 'Portable'
$setup = Resolve-Path './dist/AchievementLauncher-Setup-win-x64.exe'
$zip = (Get-Item './dist/*.zip').FullName
[IO.Compression.ZipFile]::ExtractToDirectory($zip, $portable)

function Test-LauncherWindow([string]$Folder) {
    $process = Start-Process -FilePath (Join-Path $Folder 'AchievementLauncher.exe') -WorkingDirectory $Folder -PassThru
    try {
        if (!$process.WaitForInputIdle(20000)) { throw 'No input loop' }
        Start-Sleep -Seconds 3
        $process.Refresh()
        if ($process.HasExited) { throw "Launcher exited: $($process.ExitCode)" }
        if (!$process.CloseMainWindow() -or !$process.WaitForExit(15000) -or $process.ExitCode -ne 0) { throw 'Launcher did not exit cleanly' }
        $remaining = @(Get-Process -Name AchievementLauncher -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $Folder 'AchievementLauncher.exe') })
        if ($remaining.Count) { throw 'Launcher process left in background' }
        Write-Host "Startup and clean exit OK: $Folder"
    } finally {
        if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() }
        $process.Dispose()
    }
}
function Invoke-SetupCheck([string]$Path, [string]$Options) {
    $proc = Start-Process -FilePath $Path -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- $Options" -PassThru -Wait -WindowStyle Hidden
    if ($proc.ExitCode -ne 0) { throw "$Path exited with $($proc.ExitCode)" }
}

$download = (Resolve-Path './dist/AchievementLauncher-Download.exe').Path
# Check the actual shell icons in the binaries, not just the source .ico.
Add-Type -AssemblyName System.Drawing
function Test-LauncherIcon([string]$Path) {
    $expected = [Drawing.Icon]::new((Resolve-Path './Assets/AchievementLauncher.ico').Path, 32, 32)
    $actual = [Drawing.Icon]::ExtractAssociatedIcon($Path)
    if (!$actual) { throw "No icon in $Path" }
    $source = $expected.ToBitmap()
    $binary = $actual.ToBitmap()
    try {
        $errorSum = 0
        foreach ($y in 0..31) {
            foreach ($x in 0..31) {
                $a = $source.GetPixel($x, $y)
                $b = $binary.GetPixel([Math]::Floor($x * $binary.Width / 32), [Math]::Floor($y * $binary.Height / 32))
                $errorSum += [Math]::Abs($a.A - $b.A)
                foreach ($c in 'R','G','B') {
                    $errorSum += [Math]::Abs($a.$c * $a.A - $b.$c * $b.A) / 255
                }
            }
        }
        if ($errorSum / 4096 -gt 24) { throw "Unexpected shell icon in $Path" }
        Write-Host "AL icon OK: $Path"
    } finally {
        $source.Dispose()
        $binary.Dispose()
        $expected.Dispose()
        $actual.Dispose()
    }
}
Test-LauncherIcon $download
Test-LauncherIcon $setup.Path
Test-LauncherIcon (Join-Path $portable 'AchievementLauncher.exe')
$loader = Start-Process -FilePath $download -WindowStyle Hidden -PassThru
try {
    if (!$loader.WaitForInputIdle(15000)) { throw 'Downloader failed to start' }
    Start-Sleep -Seconds 2
    if ($loader.HasExited) { throw 'Downloader crashed' }
} finally {
    if (!$loader.HasExited) { $loader.Kill(); $loader.WaitForExit() }
    $loader.Dispose()
}
Write-Host 'Standalone downloader startup OK'
if (!(Test-Path -LiteralPath (Join-Path $portable 'Player/YouTube.html'))) { throw 'Embedded YouTube player missing' }
$worker = Start-Process -FilePath (Join-Path $portable 'AchievementLauncher.exe') -ArgumentList '--steam-session invalid 0' -PassThru
try {
    if (!$worker.WaitForExit(8000) -or $worker.ExitCode -ne 1) { throw 'Worker mode must reject invalid parameters without opening the UI' }
} finally {
    if (!$worker.HasExited) { $worker.Kill(); $worker.WaitForExit() }
    $worker.Dispose()
}
Write-Host 'Steam worker entry point OK'
function Test-InPlaceUpdate([string]$Folder, [string]$Mode, [string]$Source, [switch]$ManualClose) {
    $app = Join-Path $Folder 'AchievementLauncher.exe'
    $marker = Join-Path $Folder 'Player/YouTube.html'
    $expected = (Get-FileHash -LiteralPath $marker).Hash
    Set-Content -LiteralPath $marker -Value 'previous build'
    $userFile = Join-Path $Folder 'custom-user-note.txt'
    Set-Content -LiteralPath $userFile -Value 'preserve'
    $old = Start-Process -FilePath $app -WorkingDirectory $Folder -PassThru
    $ticket = [guid]::NewGuid().ToString('N')
    $work = Join-Path $env:LOCALAPPDATA "AchievementLauncher\updates\$ticket"
    New-Item -ItemType Directory -Path $work -Force | Out-Null
    $copy = Join-Path $work 'AchievementLauncher-Update.exe'
    Copy-Item (Join-Path $Folder 'AchievementLauncher-Update.exe') $copy
    $filename = if ($Mode -eq 'portable') { 'update.zip' } else { 'AchievementLauncher-Setup-win-x64.exe' }
    Copy-Item -LiteralPath $Source -Destination (Join-Path $work $filename)
    $hash = (Get-FileHash -LiteralPath $Source).Hash
    $event = [Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::ManualReset,"Local\AL-Update-$ticket")
    $proceed = [Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::ManualReset,"Local\AL-Apply-$ticket")
    $helper = $null
    try {
        if (!$old.WaitForInputIdle(15000)) { throw 'Launcher failed to start before update' }
        $bad = Start-Process -FilePath $copy -WorkingDirectory $work -ArgumentList "$($old.Id) $Mode $('0' * 64)" -PassThru
        if (!$bad.WaitForExit(15000) -or $bad.ExitCode -ne 1 -or $event.WaitOne(0) -or $old.HasExited) { throw 'Corrupt update was accepted' }
        $bad.Dispose()
        $helper = Start-Process -FilePath $copy -WorkingDirectory $work -ArgumentList "$($old.Id) $Mode $hash" -PassThru
        if (!$event.WaitOne(30000)) {
            if (Test-Path "$work\error.txt") { Get-Content "$work\error.txt" }
            throw 'Updater did not confirm preparation'
        }
        if ($old.HasExited -or (Get-FileHash -LiteralPath $marker).Hash -eq $expected) { throw 'Files changed before launcher exit' }
        for ($i = 0; $i -lt 50 -and !$old.MainWindowHandle.ToInt64(); $i++) { Start-Sleep -Milliseconds 150; $old.Refresh() }
        $old.Refresh()
        if (!$ManualClose) { $null = $proceed.Set() }
        if (!$old.CloseMainWindow() -or !$old.WaitForExit(16000)) { throw 'Original launcher did not exit' }
        if ($ManualClose) {
            if (!$helper.WaitForExit(15000) -or $helper.ExitCode -ne 3) { throw 'Unexpected replacement after manual exit' }
            if ((Get-FileHash -LiteralPath $marker).Hash -eq $expected) { throw 'Files changed on manual exit' }
            if (Get-Process -Name AchievementLauncher -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $app }) { throw 'Relaunched on manual exit' }
            Write-Host 'Manual exit during update preparation OK'
            return
        }
        if (!$helper.WaitForExit(90000) -or $helper.ExitCode -ne 0) { throw 'Automatic update failed' }
        if ((Get-FileHash -LiteralPath $marker).Hash -ne $expected) { throw 'Files were not replaced' }
        if ((Get-Content -LiteralPath $userFile -Raw).Trim() -ne 'preserve') { throw 'User file changed' }
        for ($i = 0; $i -lt 40 -and (Test-Path $work); $i++) { Start-Sleep -Milliseconds 250 }
        $restarted = @(Get-Process -Name AchievementLauncher -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $app })
        if ($restarted.Count -ne 1 -or !$restarted[0].WaitForInputIdle(15000)) { throw 'Automatic restart failed' }
        if (Test-Path $work) { throw 'Update temp directory still present' }
        Write-Host "Auto-update OK ($Mode) - verification, in-place replacement, relaunch and cleanup"
    } finally {
        $event.Dispose()
        $proceed.Dispose()
        foreach ($p in @($old, $helper)) {
            if ($null -ne $p) {
                if (!$p.HasExited) { $p.Kill(); $p.WaitForExit() }
                $p.Dispose()
            }
        }
        foreach ($p in @(Get-Process -Name AchievementLauncher -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $app })) {
            if (!$p.CloseMainWindow() -or !$p.WaitForExit(10000)) { $p.Kill(); $p.WaitForExit() }
        }
        Remove-Item -LiteralPath $userFile -Force
    }
}
Test-LauncherWindow $portable
Test-InPlaceUpdate $portable 'portable' $zip -ManualClose
Copy-Item './AchievementLauncher/Player/YouTube.html' (Join-Path $portable 'Player/YouTube.html') -Force
Test-InPlaceUpdate $portable 'portable' $zip
# Disposable previous all-users registration. Never use an existing installation for this test.
$legacy = Join-Path $env:ProgramFiles 'AchievementLauncher'
$reg = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Achievement Launcher_is1'
if ((Test-Path $legacy) -or (Test-Path $installed) -or (Test-Path "HKLM:\$reg") -or (Test-Path "HKCU:\$reg")) { throw 'Expected a clean runner' }
$compiler = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
if (!$compiler) { $compiler = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe' }
$fixture = Join-Path $testRoot 'old'
dotnet build Updater/Updater.csproj -c Release -p:Version=1.1.3 -o $fixture
if ($LASTEXITCODE) { throw 'Legacy fixture build failed' }
Set-Content -LiteralPath (Join-Path $fixture 'legacy.txt') 'Legacy fixture'
@'
[Setup]
AppId=Achievement Launcher
AppName=Achievement Launcher
AppPublisher=Guy3489
AppVersion=1.1.3
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
DefaultDirName={autopf}\AchievementLauncher
OutputBaseFilename=legacy-test
[Files]
Source: "AchievementLauncher-Update.exe"; DestDir: "{app}"; DestName: "AchievementLauncher.exe"
Source: "legacy.txt"; DestDir: "{app}"; DestName: "AchievementLauncher.dll"
'@ | Set-Content (Join-Path $fixture 'legacy.iss')
& $compiler /Q "/O$fixture" (Join-Path $fixture 'legacy.iss')
if ($LASTEXITCODE) { throw 'Legacy fixture setup compilation failed' }
Invoke-SetupCheck (Join-Path $fixture 'legacy-test.exe') ''
if (!(Test-Path "HKLM:\$reg") -or !(Test-Path "$legacy\AchievementLauncher.exe")) { throw 'Legacy fixture not installed' }
Set-Content "$legacy\unrelated-user-note.txt" 'preserve'
# Run the actual new installer directly, without any silent flags or test-driver clicks.
$installLog = Join-Path $testRoot 'install.log'
$direct = Start-Process $setup.Path -ArgumentList "/LOG=`"$installLog`"" -PassThru
if (!$direct.WaitForExit(40000) -or $direct.ExitCode -ne 0) {
    Get-Content $installLog -Tail 18
    Get-Process -Name 'AchievementLauncher*' | Select-Object Name,MainWindowTitle | Out-Host
    throw 'Installer required interaction or failed'
}
for ($i=0; $i -lt 100 -and (Test-Path "$legacy\AchievementLauncher.exe"); $i++) { Start-Sleep -Milliseconds 250 }
if (!(Test-Path "HKCU:\$reg") -or (Test-Path "$legacy\AchievementLauncher.exe") -or (Test-Path "HKLM:\$reg")) {
    Get-Content $installLog -Tail 14
    Get-ItemProperty "HKLM:\$reg" -ErrorAction SilentlyContinue | Select-Object Publisher,InstallLocation,UninstallString | Out-Host
    Get-Process -Name 'AchievementLauncher*' -ErrorAction SilentlyContinue | Select-Object Name,MainWindowTitle | Out-Host
    throw 'Per-user migration failed'
}
if ((Get-Content "$legacy\unrelated-user-note.txt") -ne 'preserve') { throw 'Unrelated file changed' }
Remove-Item "$legacy\unrelated-user-note.txt"
$running = @(Get-Process AchievementLauncher -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq "$installed\AchievementLauncher.exe" })
if ($running.Count -ne 1 -or !$running[0].CloseMainWindow() -or !$running[0].WaitForExit(15000)) { throw 'New per-user app did not start or shut down correctly' }
Write-Host 'Per-user automatic install and verified legacy cleanup OK'
Test-LauncherIcon (Join-Path $installed 'AchievementLauncher.exe')
Test-LauncherWindow $installed
Test-InPlaceUpdate $installed 'setup' $setup.Path
Invoke-SetupCheck $setup ''
$exe = Join-Path $installed 'AchievementLauncher.exe'
foreach ($file in Get-ChildItem $portable -Recurse -File) {
    $relative = [IO.Path]::GetRelativePath($portable, $file.FullName)
    $copy = Join-Path $installed $relative
    if ((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $copy).Hash) {
        throw "Installed file mismatch: $relative"
    }
}
function Test-FullRemoval([string]$Folder, [bool]$PortableMode) {
    $data = Join-Path $env:LOCALAPPDATA 'AchievementLauncher'
    $app = Join-Path $Folder 'AchievementLauncher.exe'
    $ticket = [guid]::NewGuid().ToString('N')
    $tool = Join-Path $Folder 'AchievementLauncher-Update.exe'
    if ($PortableMode) {
        $copy = Join-Path $testRoot "$ticket.tmp.exe"
        Copy-Item $tool $copy
        $tool = $copy
    }
    $note = Join-Path $Folder 'personal-note.txt'
    Set-Content $note 'keep'
    $ui = Start-Process $app -WorkingDirectory $Folder -PassThru
    if (!$ui.WaitForInputIdle(15000)) { throw 'Launcher not started' }
    Start-Sleep -Seconds 2
    $ui.Refresh()
    foreach ($dir in 'cache','webview2','updates') {
        New-Item -ItemType Directory -Force -Path "$data\$dir" | Out-Null
        Set-Content "$data\$dir\fixture" 'remove'
    }
    Set-Content "$data\routes.dat" 'remove'
    Set-Content "$data\progress.dat" 'remove'
    Set-Content "$data\personal.txt" 'keep'
    $ready = [Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::ManualReset,"Local\AL-Remove-$ticket")
    $proceed = [Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::ManualReset,"Local\AL-Confirm-$ticket")
    $worker = Start-Process $tool -ArgumentList "$($ui.Id) remove $ticket" -WorkingDirectory $testRoot -PassThru
    if (!$ready.WaitOne(12000) -or !(Test-Path $app) -or !(Test-Path "$data\routes.dat")) { throw 'Removal preparation failed' }
    $null = $proceed.Set()
    if (!$ui.CloseMainWindow() -or !$ui.WaitForExit(15000)) { throw 'UI did not close on removal' }
    if (!$worker.WaitForExit(30000) -or $worker.ExitCode -ne 0) { throw 'Removal helper failed' }
    $ready.Dispose()
    $proceed.Dispose()
    for ($i=0;$i -lt 100 -and @(Get-ChildItem $Folder -Recurse -File | Where-Object FullName -ne $note).Count;$i++) { Start-Sleep -Milliseconds 250 }
    $extra = @(Get-ChildItem $Folder -Recurse -File | Where-Object FullName -ne $note)
    if ($extra.Count) { $extra | Select-Object Name | Out-Host; throw 'Package files left behind' }
    if (!(Test-Path $note) -or !(Test-Path "$data\personal.txt")) { throw 'Unrelated file deleted' }
    foreach ($item in 'cache','webview2','updates','settings.dat','progress.dat','routes.dat') {
        if (Test-Path "$data\$item") { throw "Data left behind: $item" }
    }
    Remove-Item "$data\personal.txt"
    Remove-Item $note
    Write-Host "Application and profile removal OK, portable=$PortableMode"
}
Test-FullRemoval $portable $true
Test-FullRemoval $installed $false
if (Test-Path "HKCU:\$reg") { throw 'Uninstall registration still present' }
if (Test-Path -LiteralPath $exe) { throw 'Uninstall failed' }
Write-Host 'Install, repeat install, file hashes and uninstall OK'
