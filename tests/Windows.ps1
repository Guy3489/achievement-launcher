$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Installation tests are restricted to disposable GitHub runners'
}
$testRoot = Join-Path $env:RUNNER_TEMP "Launcher тест $([guid]::NewGuid())"
$installed = Join-Path $testRoot 'Setup'
$portable = Join-Path $testRoot 'Portable'
$setup = Resolve-Path './dist/AchievementLauncher-Setup-win-x64.exe'
$zip = (Get-Item './dist/*.zip').FullName
[IO.Compression.ZipFile]::ExtractToDirectory($zip, $portable)

function Test-LauncherWindow([string]$Folder) {
    $process = Start-Process -FilePath (Join-Path $Folder 'AchievementLauncher.exe') -WorkingDirectory $Folder -PassThru -WindowStyle Hidden
    try {
        if (!$process.WaitForInputIdle(20000)) { throw 'No input loop' }
        Start-Sleep -Seconds 3
        $process.Refresh()
        if ($process.HasExited) { throw "Launcher exited: $($process.ExitCode)" }
        Write-Host "Startup OK: $Folder"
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
Test-LauncherWindow $portable
Invoke-SetupCheck $setup "/DIR=`"$installed`""
Test-LauncherIcon (Join-Path $installed 'AchievementLauncher.exe')
Test-LauncherWindow $installed
Invoke-SetupCheck $setup ''
$exe = Join-Path $installed 'AchievementLauncher.exe'
foreach ($file in Get-ChildItem $portable -Recurse -File) {
    $relative = [IO.Path]::GetRelativePath($portable, $file.FullName)
    $copy = Join-Path $installed $relative
    if ((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $copy).Hash) {
        throw "Installed file mismatch: $relative"
    }
}
Invoke-SetupCheck (Join-Path $installed 'unins000.exe') ''
if (Test-Path -LiteralPath $exe) { throw 'Uninstall failed' }
Write-Host 'Install, repeat install, file hashes and uninstall OK'
