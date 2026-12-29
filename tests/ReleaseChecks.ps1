# Run on Windows against locally built packages. Never upload samples or change antivirus settings.
$ErrorActionPreference = 'Stop'
$dist = (Resolve-Path (Join-Path $PSScriptRoot '../dist')).Path
foreach ($line in Get-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt')) {
    if ($line -notmatch '^([a-f0-9]{64})  (AchievementLauncher-[a-zA-Z0-9.-]+\.(exe|zip))$') { throw 'Unexpected release manifest entry' }
    $digest = $Matches[1]
    $file = Join-Path $dist $Matches[2]
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $digest) { throw "Digest mismatch: $file" }
    if ($file.EndsWith('.exe')) {
        $sig = Get-AuthenticodeSignature -LiteralPath $file
        Write-Host "$file - Authenticode: $($sig.Status)"
        if ($sig.Status -notin 'Valid','NotSigned') { throw "Invalid Authenticode signature: $file" }
        if ($env:AL_SIGNING_THUMBPRINT -and $sig.SignerCertificate.Thumbprint -ne $env:AL_SIGNING_THUMBPRINT) { throw 'Unexpected signing certificate' }
    }
}
Write-Host 'Local release hashes OK'
$defender = Get-Command Get-MpComputerStatus -ErrorAction SilentlyContinue
$scanner = Join-Path $env:ProgramFiles 'Windows Defender\MpCmdRun.exe'
if ($defender -and (Test-Path -LiteralPath $scanner)) {
    $enabled = $false
    try { $enabled = (Get-MpComputerStatus).AntivirusEnabled } catch { Write-Warning $_ }
    if ($enabled) {
        & $scanner -Scan -ScanType 3 -File $dist
        if ($LASTEXITCODE -ne 0) { throw "Defender scan failed with code $LASTEXITCODE" }
        Write-Host 'Microsoft Defender package scan completed'
        return
    }
}
Write-Warning 'Defender is unavailable on this build runner. No Defender scan result.'