#!/bin/bash
# Baut Rasterpunkte.app (eigenständig, ohne installiertes .NET lauffähig).
set -euo pipefail
cd "$(dirname "$0")"

case "$(uname -m)" in
  arm64)  RID=osx-arm64 ;;
  x86_64) RID=osx-x64 ;;
  *) echo "Unbekannte Architektur: $(uname -m)"; exit 1 ;;
esac

rm -rf build
dotnet publish -c Release -r "$RID" --self-contained true -p:UseAppHost=true -o build/publish

APP="build/Rasterpunkte.app"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R build/publish/. "$APP/Contents/MacOS/"

cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>Rasterpunkte</string>
  <key>CFBundleDisplayName</key><string>Rasterpunkte</string>
  <key>CFBundleIdentifier</key><string>local.rasterpunkte</string>
  <key>CFBundleExecutable</key><string>Rasterpunkte</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>1.0.0</string>
  <key>CFBundleVersion</key><string>1</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST

# Ad-hoc-Signatur – auf Apple-Silicon-Macs nötig, damit die App startet
codesign --force --deep --sign - "$APP"

echo ""
echo "Fertig: $(pwd)/$APP"
echo "Zum Installieren:  cp -R \"$APP\" /Applications/"
