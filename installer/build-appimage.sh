#!/usr/bin/env bash
# build-appimage.sh — local AppImage build script (run on Linux)
# Usage: ./installer/build-appimage.sh [version]
# Requires: appimagetool in PATH or downloaded to ./appimagetool

set -euo pipefail

VERSION="${1:-dev}"
RID="linux-x64"
STAGE="publish/appimage-stage"
APPDIR="AppDir"

# SKIP_PUBLISH=1: use an existing $STAGE (e.g. cross-published on Windows, then run in WSL without .NET)
if [ -z "${SKIP_PUBLISH:-}" ]; then
  echo "==> Publishing Skald.Terminal for $RID…"
  dotnet publish src/Skald.Terminal/Skald.Terminal.csproj \
    -c Release \
    -r "$RID" \
    --self-contained true \
    -p:PublishSingleFile=true \
    -p:DebugType=None \
    -p:DebugSymbols=false \
    -o "$STAGE"
fi

echo "==> Building AppDir…"
rm -rf "$APPDIR"
mkdir -p "$APPDIR/usr/bin"
mkdir -p "$APPDIR/usr/share/applications"
mkdir -p "$APPDIR/usr/share/icons/hicolor/256x256/apps"

cp "$STAGE/Skald" "$APPDIR/usr/bin/skald"   # AssemblyName is "Skald" (case-sensitive on Linux)
chmod +x "$APPDIR/usr/bin/skald"

APPID="io.github.feuster.Skald"   # AppStream id: desktop and metainfo file names must match it (appstreamcli)
cp installer/skald.desktop "$APPDIR/$APPID.desktop"
mkdir -p "$APPDIR/usr/share/doc/skald"
cp LICENSING.md COPYING LICENSE THIRD-PARTY-NOTICES.md docs/GAMES.md "$APPDIR/usr/share/doc/skald/"   # GPL-3.0-or-later binary + notices
cp installer/skald.desktop "$APPDIR/usr/share/applications/$APPID.desktop"
mkdir -p "$APPDIR/usr/share/metainfo"
cp installer/skald.appdata.xml "$APPDIR/usr/share/metainfo/$APPID.appdata.xml"   # AppStream (appimagetool warns without it)

# Icon: use PNG from assets if available, otherwise create a placeholder
if [ -f "assets/icons/skald-256.png" ]; then
  cp assets/icons/skald-256.png "$APPDIR/skald.png"
  cp assets/icons/skald-256.png "$APPDIR/usr/share/icons/hicolor/256x256/apps/skald.png"
else
  echo "  (No icon found — placeholder used)"
  touch "$APPDIR/skald.png"
  touch "$APPDIR/usr/share/icons/hicolor/256x256/apps/skald.png"
fi

# AppImage symlink for appimagetool
ln -sf usr/bin/skald "$APPDIR/AppRun"

echo "==> Creating AppImage (version $VERSION)…"
APPIMAGETOOL="${APPIMAGETOOL:-appimagetool}"

if ! command -v "$APPIMAGETOOL" &>/dev/null; then
  echo "  Downloading appimagetool…"
  wget -qO appimagetool \
    https://github.com/AppImage/AppImageKit/releases/download/continuous/appimagetool-x86_64.AppImage
  chmod +x appimagetool
  APPIMAGETOOL="./appimagetool"
fi

mkdir -p release
OUTPUT="release/skald-${VERSION}${GITREV:+-$GITREV}-linux-x64.AppImage"
# RUNTIME_FILE: pre-downloaded AppImage runtime (appimagetool cannot always fetch it itself, e.g. in WSL)
RUNTIME_ARGS=()
[ -n "${RUNTIME_FILE:-}" ] && RUNTIME_ARGS=(--runtime-file "$RUNTIME_FILE")
# GITREV (e.g. from build.ps1): embedded as X-AppImage-Version 1.2.0+<commit>
VERSION="${VERSION}${GITREV:++$GITREV}" ARCH=x86_64 "$APPIMAGETOOL" "${RUNTIME_ARGS[@]}" "$APPDIR" "$OUTPUT"

echo "==> Done: $OUTPUT"
