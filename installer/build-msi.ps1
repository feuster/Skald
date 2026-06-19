# build-msi.ps1 -- local Windows MSI build script
# Usage: .\installer\build-msi.ps1 [-Version "1.0.0"]
#
# WiX version is pinned to 5.0.0 via .config/dotnet-tools.json to avoid the
# Open Source Maintenance Fee (OSMF) introduced in WiX v6+.
# First-time setup: dotnet tool restore  (installs wix 5.0.0 locally)
# The build script calls dotnet tool run to use the pinned local version.

param(
    [string]$Version = "1.1.0"
)

$ErrorActionPreference = 'Stop'
$Stage  = "publish\msi-stage"
$Output = "skald-$Version-win-x64.msi"

# Ensure WiX 5.0.0 (pinned in .config/dotnet-tools.json) is available locally.
# This avoids using a globally-installed WiX 6/7 which requires OSMF EULA.
Write-Host "==> Restoring local .NET tools (WiX 5.0.0)..." -ForegroundColor Cyan
dotnet tool restore

Write-Host "==> Checking for icon file..." -ForegroundColor Cyan
if (-not (Test-Path "assets\icons\icon.ico")) {
    Write-Warning "assets\icons\icon.ico not found -- shortcuts will use the default icon."
    Write-Warning "Convert assets\icons\icon-512.svg to ICO and place it at assets\icons\icon.ico"
}

Write-Host "==> Publishing Skald.Terminal for win-x64..." -ForegroundColor Cyan
dotnet publish src/Skald.Terminal/Skald.Terminal.csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true `
    -p:PublishReadyToRun=true `
    -o $Stage

Write-Host "==> Building MSI (version $Version)..." -ForegroundColor Cyan
dotnet tool run wix -- build installer/skald.wxs `
    -d StagingDir="$Stage" `
    -d Version="$Version" `
    -o $Output

Write-Host "==> Done: $Output" -ForegroundColor Green
