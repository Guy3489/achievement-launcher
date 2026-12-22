param([string]$Version="1.0.2.0",[string]$Configuration="Release",[string]$ProjectPath="",[switch]$PublishReleaseAssets,[switch]$CommitArtifactsToRepo)
$ErrorActionPreference="Stop"
if(-not(Get-Command git -ErrorAction SilentlyContinue)){throw "Не найден git."}
if($PublishReleaseAssets -and -not(Get-Command gh -ErrorAction SilentlyContinue)){throw "Не найден gh (GitHub CLI)."}
$repoRoot=(git rev-parse --show-toplevel 2>$null); if(-not $repoRoot){$repoRoot=(Get-Location).Path}
Set-Location $repoRoot
if([string]::IsNullOrWhiteSpace($ProjectPath)){$proj=Get-ChildItem -Path $repoRoot -Filter "*.csproj" -Recurse|Where-Object{$_.FullName -notmatch "\\(bin|obj)\\"}|Select-Object -First 1; if(-not $proj){throw "Не найден .csproj."}; $ProjectPath=$proj.FullName}
if(Get-Command dotnet -ErrorAction SilentlyContinue){dotnet build $ProjectPath -c $Configuration -p:Version=$Version -p:AssemblyVersion=$Version -p:FileVersion=$Version}else{$vswhere="${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe";$msbuild=& $vswhere -latest -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\MSBuild.exe"|Select-Object -First 1;if(-not $msbuild){throw "Не найден dotnet/MSBuild."};& $msbuild $ProjectPath /t:Restore,Build /p:Configuration=$Configuration /p:Version=$Version /p:AssemblyVersion=$Version /p:FileVersion=$Version}
$projDir=Split-Path -Parent $ProjectPath
$outDir=Get-ChildItem -Path (Join-Path $projDir "bin\$Configuration") -Directory -Recurse|Sort-Object LastWriteTime -Descending|Select-Object -First 1
if(-not $outDir){$fallback=Join-Path $projDir "bin\$Configuration";if(-not(Test-Path $fallback)){throw "Не найдена папка сборки."};$outDir=Get-Item $fallback}
$distDir=Join-Path $repoRoot "artifacts"; New-Item -ItemType Directory -Force -Path $distDir|Out-Null
$zipPath=Join-Path $distDir "AchievementLauncher-v$Version.zip"; if(Test-Path $zipPath){Remove-Item $zipPath -Force}
Compress-Archive -Path (Join-Path $outDir.FullName "*") -DestinationPath $zipPath -Force
$tag="v$Version"
if($CommitArtifactsToRepo){$targetDir=Join-Path $repoRoot "releases/$tag";New-Item -ItemType Directory -Force -Path $targetDir|Out-Null;Copy-Item -Path (Join-Path $outDir.FullName "*") -Destination $targetDir -Recurse -Force;git add "releases/$tag";git commit -m "Release $tag";git push}
if($PublishReleaseAssets){git tag -f $tag;git push -f origin $tag;$exists=$false;try{gh release view $tag *> $null;$exists=$true}catch{$exists=$false};if($exists){gh release upload $tag $zipPath --clobber}else{gh release create $tag $zipPath --title "Release $tag" --notes "Build $Version"}}
Write-Host "Готово: $zipPath" -ForegroundColor Green
