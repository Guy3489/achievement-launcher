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

Test-LauncherWindow $portable
Invoke-SetupCheck $setup "/DIR=`"$installed`""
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
