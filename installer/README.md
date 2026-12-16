# Skald Installer / Packaging

## Quick Start

### Windows — MSI Installer

```powershell
# Requires: WiX 5
dotnet tool install --global wix

.\installer\build-msi.ps1              # version from the VERSION file
.\installer\build-msi.ps1 -Version "1.0.0"
# Output: release\skald-<version>-<git describe>-win-x64.msi
```

### Linux — AppImage

```bash
chmod +x installer/build-appimage.sh
./installer/build-appimage.sh 1.0.0
# Output: skald-1.0.0-linux-x64.AppImage
```

### Any Platform — Self-Contained Binary

```bash
# Windows
dotnet publish src/Skald.Terminal/Skald.Terminal.csproj \
  -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -o dist/win-x64

# Linux
dotnet publish src/Skald.Terminal/Skald.Terminal.csproj \
  -c Release -r linux-x64 --self-contained true \
  -p:PublishSingleFile=true -o dist/linux-x64

# macOS
dotnet publish src/Skald.Terminal/Skald.Terminal.csproj \
  -c Release -r osx-x64 --self-contained true \
  -p:PublishSingleFile=true -o dist/osx-x64
```

## Release Process

1. Update `VERSION` file (the only place: `Skald.Terminal.csproj`, `build.ps1`, `build-msi.ps1` and CI read it)
2. Update `CHANGELOG.md`
3. Create GitHub release: `git tag v1.0.0 && git push --tags`
4. GitHub Actions automatically builds and attaches `.zip`, `.tar.gz`, `.msi`, `.AppImage`

## Directory Layout (installed)

```
skald.exe (or skald)      ← single binary, ~40 MB self-contained
GAME/                     ← place .z3/.z4/.z5/.z8 story files here
SAVE/                     ← Quetzal .qzl save files (auto-created)
DATA/
  config.json             ← user config (auto-created from template)
  themes/                 ← colour themes (*.json)
```
