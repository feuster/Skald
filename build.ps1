# build.ps1 -- publish Skald and build all setups
# Usage: .\build.ps1 [-Version 1.2.0] [-SkipAppImage]
#   publish\                 self-contained Skald.exe (win-x64, no debug symbols)
#   release\*.msi            Windows installer (installer\build-msi.ps1)
#   release\*.AppImage       Linux AppImage, built in WSL (needs a WSL distro with the 'file' package)
param(
    [string]$Version = (Get-Content "$PSScriptRoot\VERSION" -Raw).Trim(),
    [switch]$SkipAppImage
)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

# ── Windows: publish + MSI ───────────────────────────────────────────────────
$GitRev = (git describe --always --dirty --abbrev=7 2>$null); if (-not $GitRev) { $GitRev = "unknown" }
& .\installer\build-msi.ps1 -Version $Version
if (-not (Test-Path "release\skald-$Version-$GitRev-win-x64.msi")) { throw "MSI build failed" }

# ── Linux: cross-publish here, package in WSL (no .NET needed there) ─────────
if ($SkipAppImage) { Write-Host "==> AppImage skipped" -ForegroundColor Yellow; return }
if (-not (Get-Command wsl -ErrorAction SilentlyContinue)) {
    Write-Warning "WSL not found -- AppImage skipped (run installer/build-appimage.sh on Linux)"; return
}

Write-Host "==> Publishing Skald.Terminal for linux-x64..." -ForegroundColor Cyan
dotnet publish src/Skald.Terminal/Skald.Terminal.csproj -c Release -r linux-x64 --self-contained true `
    -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o publish\appimage-stage
if ($LASTEXITCODE -ne 0) { throw "linux-x64 publish failed" }

# appimagetool + runtime, downloaded once into .tools\ (ignored by git)
$tools = Join-Path $PSScriptRoot ".tools"
New-Item -ItemType Directory $tools -Force | Out-Null
$downloads = @{
    "appimagetool-x86_64.AppImage" = "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage"
    "runtime-x86_64"               = "https://github.com/AppImage/type2-runtime/releases/download/continuous/runtime-x86_64"
}
foreach ($name in $downloads.Keys) {
    if (-not (Test-Path "$tools\$name")) {
        Write-Host "==> Downloading $name..." -ForegroundColor Cyan
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest $downloads[$name] -OutFile "$tools\$name" -UseBasicParsing
    }
}

function ConvertTo-WslPath([string]$p) { '/mnt/' + $p.Substring(0,1).ToLower() + ($p.Substring(2) -replace '\\','/') }
$repo = ConvertTo-WslPath $PSScriptRoot
$wt   = ConvertTo-WslPath $tools

# Tools are copied to /tmp: files on /mnt/c are usually not executable in WSL.
$cmd = "set -e; command -v file >/dev/null || { echo 'WSL needs the file package: sudo apt-get install file'; exit 3; }; " +
       "cp '$wt/appimagetool-x86_64.AppImage' /tmp/skald-appimagetool; cp '$wt/runtime-x86_64' /tmp/skald-runtime; " +
       "chmod +x /tmp/skald-appimagetool; cd '$repo'; " +
       "GITREV='$GitRev' SKIP_PUBLISH=1 APPIMAGETOOL=/tmp/skald-appimagetool RUNTIME_FILE=/tmp/skald-runtime APPIMAGE_EXTRACT_AND_RUN=1 " +
       "bash installer/build-appimage.sh '$Version'"
wsl -- bash -c $cmd
if ($LASTEXITCODE -ne 0) { throw "AppImage build failed (exit $LASTEXITCODE)" }

Write-Host "==> Done:" -ForegroundColor Green
Get-ChildItem release | ForEach-Object { "    release\$($_.Name)" }
