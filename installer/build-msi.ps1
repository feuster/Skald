# build-msi.ps1 -- local Windows MSI build script
# Usage: .\installer\build-msi.ps1 [-Version "1.0.0"]
#
# WiX version is pinned to 5.0.0 via .config/dotnet-tools.json to avoid the
# Open Source Maintenance Fee (OSMF) introduced in WiX v6+.
# First-time setup: dotnet tool restore  (installs wix 5.0.0 locally)
# The build script calls dotnet tool run to use the pinned local version.

param(
    [string]$Version = "1.2.0"
)

$ErrorActionPreference = 'Stop'
$Stage  = "publish"                       # self-contained exe, also usable without the installer
$Output = "release\skald-$Version-win-x64.msi"

# Ensure WiX 5.0.0 (pinned in .config/dotnet-tools.json) is available locally.
# This avoids using a globally-installed WiX 6/7 which requires OSMF EULA.
Write-Host "==> Restoring local .NET tools (WiX 5.0.0)..." -ForegroundColor Cyan
dotnet tool restore

Write-Host "==> Checking for icon file..." -ForegroundColor Cyan
if (-not (Test-Path "assets\icons\icon.ico")) {
    Write-Warning "assets\icons\icon.ico not found -- shortcuts will use the default icon."
    Write-Warning "Generate it with: py -3.13 assets\make-assets.py"
}

Write-Host "==> Publishing Skald.Terminal for win-x64..." -ForegroundColor Cyan
if (Test-Path $Stage) { Remove-Item $Stage -Recurse -Force }   # drop stale files (old .pdb, stages)
dotnet publish src/Skald.Terminal/Skald.Terminal.csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true `
    -p:PublishReadyToRun=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $Stage

Write-Host "==> Building MSI (version $Version)..." -ForegroundColor Cyan
New-Item -ItemType Directory release -Force | Out-Null
dotnet tool run wix -- build installer/skald.wxs `
    -arch x64 `
    -pdbtype none `
    -d StagingDir="$Stage" `
    -d Version="$Version" `
    -o $Output

Write-Host "==> Done: $Output" -ForegroundColor Green
