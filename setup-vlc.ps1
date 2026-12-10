# setup-vlc.ps1 - Fetch the official VLC (libVLC) runtime for DvdPlayer.
# Downloads the zip from VideoLAN, verifies SHA-256, extracts to bin\vlc.
$ErrorActionPreference = "Stop"

$version = "3.0.24"
$arch = "win64"
$baseDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$binDir = Join-Path $baseDir "bin"
$vlcDir = Join-Path $binDir "vlc"
$zipPath = Join-Path $binDir "vlc-$version-$arch.zip"

$libvlc = Join-Path $vlcDir "libvlc.dll"
if (Test-Path $libvlc) {
    Write-Host "VLC runtime already present: $vlcDir" -ForegroundColor Green
    exit 0
}

New-Item -ItemType Directory -Force -Path $binDir | Out-Null

$url = "https://get.videolan.org/vlc/$version/$arch/vlc-$version-$arch.zip"
Write-Host "Downloading: $url"
$curl = Join-Path $env:SystemRoot "System32\curl.exe"
& $curl -L --fail --retry 3 -o $zipPath $url
if ($LASTEXITCODE -ne 0) { throw "curl download failed: $url" }

# Verify SHA-256 against the official .sha256 file.
& $curl -sL --fail -o "$zipPath.sha256" "$url.sha256"
if ($LASTEXITCODE -ne 0) { throw "curl download failed for .sha256" }
$expected = (Get-Content "$zipPath.sha256" -Raw).Trim().Split(" ")[0].ToLowerInvariant()
Remove-Item "$zipPath.sha256"
$actual = (Get-FileHash -Path $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($expected -ne $actual) {
    throw "SHA-256 mismatch. expected=$expected actual=$actual"
}
Write-Host "SHA-256 OK: $actual" -ForegroundColor Green

Write-Host "Extracting to: $vlcDir"
Expand-Archive -Path $zipPath -DestinationPath $vlcDir -Force

# The zip contains a single top-level folder (vlc-<version>); flatten it.
$inner = Get-ChildItem -Path $vlcDir -Directory | Select-Object -First 1
if ($inner -ne $null -and -not (Test-Path $libvlc)) {
    $innerLib = Join-Path $inner.FullName "libvlc.dll"
    if (Test-Path $innerLib) {
        Get-ChildItem -Path $inner.FullName | Move-Item -Destination $vlcDir -Force
        Remove-Item -Recurse -Force $inner.FullName
    }
}

Remove-Item $zipPath

if (-not (Test-Path $libvlc)) {
    throw "libvlc.dll not found after extraction."
}

Write-Host "Done: $vlcDir" -ForegroundColor Green
