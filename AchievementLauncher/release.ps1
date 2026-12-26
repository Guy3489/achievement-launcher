# Run in PowerShell 7 from any directory. Build only, never change tags or publish.
[CmdletBinding()]
param([string]$Compiler = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe")
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $PSScriptRoot 'AchievementLauncher.csproj'
$version = ([xml](Get-Content -Raw $project)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected a three-part project version' }
if (!(Test-Path -LiteralPath $Compiler)) {
    $Compiler = (Get-Command ISCC.exe -ErrorAction Stop).Source
}

# Use a fresh directory, even when re-running the same build.
$build = Join-Path $root "artifacts/$([guid]::NewGuid().ToString('N'))"
$publish = Join-Path $build 'app'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $publish, $dist | Out-Null
try {
    dotnet publish $project -c Release -r win-x64 --self-contained true -o $publish -p:DebugType=None -p:DebugSymbols=false -p:PublishTrimmed=false -p:SatelliteResourceLanguages=ru
    if ($LASTEXITCODE) { throw 'dotnet publish failed' }
    foreach ($file in @('AchievementLauncher.exe','AchievementLauncher.dll','AchievementLauncher.runtimeconfig.json',
        'AchievementLauncher.deps.json','coreclr.dll','hostfxr.dll','PresentationFramework.dll',
        'steam_api64.dll','Microsoft.Web.WebView2.Wpf.dll','WebView2Loader.dll')) {
        if (!(Test-Path -LiteralPath (Join-Path $publish $file) -PathType Leaf)) { throw "Missing $file" }
    }
    if (!(Get-ChildItem -LiteralPath $publish -Filter 'Facepunch.Steamworks*.dll')) { throw 'Missing Steamworks' }
    if ($env:HlsDir -and !(Test-Path (Join-Path $publish 'hls.LICENSE.txt'))) { throw 'HLS license missing' }
    $actual = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $publish 'AchievementLauncher.exe')).FileVersion
    if ([version]$actual -ne [version]"$version.0") { throw "Version mismatch: $actual vs $version" }

    & $Compiler /Qp "/DPublishDir=$publish" "/O$build" (Join-Path $root 'installer.iss')
    if ($LASTEXITCODE) { throw 'Inno Setup failed' }
    $downloader = 'AchievementLauncher-Download.exe'
    dotnet build (Join-Path $root 'Downloader/Downloader.csproj') -c Release "-p:Version=$version" -o $build
    if ($LASTEXITCODE) { throw 'Downloader build failed' }
    $setup = 'AchievementLauncher-Setup-win-x64.exe'
    $portable = "AchievementLauncher-v$version-win-x64.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($publish, (Join-Path $build $portable))
    $hashes = foreach ($name in $downloader, $setup, $portable) {
        $path = Join-Path $build $name
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        Copy-Item -LiteralPath $path -Destination $dist -Force
        "$hash  $name"
    }
    [IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS.txt'), ($hashes -join "`n") + "`n", [Text.Encoding]::ASCII)
} finally {
    $parent = [IO.Path]::GetFullPath((Join-Path $root 'artifacts'))
    if ((Split-Path -Parent $build) -eq $parent -and (Split-Path -Leaf $build) -match '^[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $build -Recurse -Force
    }
}
