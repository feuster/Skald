# build-msi.ps1 -- local Windows MSI build script
# Usage: .\installer\build-msi.ps1 [-Version "1.0.0"]
#
# WiX version is pinned to 5.0.0 via .config/dotnet-tools.json to avoid the
# Open Source Maintenance Fee (OSMF) introduced in WiX v6+.
# First-time setup: dotnet tool restore  (installs wix 5.0.0 locally)
# The build script calls dotnet tool run to use the pinned local version.

param(
    [string]$Version = "1.3.0"
)

$ErrorActionPreference = 'Stop'
$Stage  = "publish"                       # self-contained exe, also usable without the installer
$GitRev = (git describe --always --dirty --abbrev=7 2>$null)   # e.g. 3660c9f or 3660c9f-dirty
if (-not $GitRev) { $GitRev = "unknown" }
$Output = "release\skald-$Version-$GitRev-win-x64.msi"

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

# Licence dialog: LICENSING.md (why GPL-3.0-or-later) + full GPLv3 text, as plain RTF
$licText = (Get-Content LICENSING.md -Raw) + "`n`n" + (Get-Content COPYING -Raw)
$rtf = ($licText -replace '\\','\\' -replace '\{','\{' -replace '\}','\}' -replace "`r","" -replace [string][char]0xA9,'(c)') -split "`n" -join "\par`n"
Set-Content installer\License.rtf ("{\rtf1\ansi\deff0{\fonttbl{\f0 Segoe UI;}}\fs18`n" + $rtf + "`n}") -Encoding ascii

Write-Host "==> Building MSI (version $Version)..." -ForegroundColor Cyan
New-Item -ItemType Directory release -Force | Out-Null
dotnet tool run wix -- extension add WixToolset.UI.wixext/5.0.0   # dialogs; cached in .wix\
# English base MSI + German build; the German differences are embedded as language transform 1031,
# which Windows Installer applies automatically on German systems (any other language: English).
$DeMsi = Join-Path $env:TEMP "skald-$Version-de-DE.msi"
$DeMst = Join-Path $env:TEMP "skald-$Version-1031.mst"
foreach ($c in @(@{ Culture = 'en-US'; Lcid = 1033; Out = $Output }, @{ Culture = 'de-DE'; Lcid = 1031; Out = $DeMsi })) {
    dotnet tool run wix -- build installer/skald.wxs `
        -arch x64 `
        -pdbtype none `
        -ext WixToolset.UI.wixext `
        -culture $c.Culture `
        -d Lcid=$($c.Lcid) `
        -d StagingDir="$Stage" `
        -d Version="$Version" `
        -d GitRev="$GitRev" `
        -o $c.Out
    if ($LASTEXITCODE -ne 0) { throw "WiX build ($($c.Culture)) failed" }
}

Write-Host "==> Embedding German language transform..." -ForegroundColor Cyan
$wi    = New-Object -ComObject WindowsInstaller.Installer
$enDb  = $wi.OpenDatabase((Resolve-Path $Output).Path, 1)    # transact
$deDb  = $wi.OpenDatabase($DeMsi, 0)                          # read-only
[void]$deDb.GenerateTransform($enDb, $DeMst)
[void]$deDb.CreateTransformSummaryInfo($enDb, $DeMst, 0, 0)
$view  = $enDb.OpenView('SELECT `Name`,`Data` FROM _Storages')
$rec   = $wi.CreateRecord(2)
$rec.StringData(1) = '1031'
$rec.SetStream(2, $DeMst)
$view.Execute()
$view.Modify(3, $rec)                                         # msiViewModifyAssign
$view.Close()
$sum   = $enDb.SummaryInformation(1)
$sum.Property(7) = 'x64;1033,1031'                            # Template: languages offered
$sum.Persist()
$enDb.Commit()
$view = $rec = $sum = $enDb = $deDb = $null; [GC]::Collect(); [GC]::WaitForPendingFinalizers()   # release file handles
Remove-Item $DeMsi, $DeMst -Force

Write-Host "==> Done: $Output" -ForegroundColor Green
