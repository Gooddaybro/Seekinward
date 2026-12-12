#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
INSTALL_DIR="${1:-$HOME/Applications}"
APP_BUNDLE="$INSTALL_DIR/Seekinward.app"

echo "==> Building Seekinward & seekinward-hook (release)..."
cd "$PROJECT_DIR"
swift build -c release

BIN_DIR="$(swift build -c release --show-bin-path)"
APP_BIN="$BIN_DIR/Seekinward"
HOOK_BIN="$BIN_DIR/seekinward-hook"

if [[ ! -x "$APP_BIN" || ! -x "$HOOK_BIN" ]]; then
  echo "Error: expected binaries not found in $BIN_DIR" >&2
  exit 1
fi

echo "==> Assembling $APP_BUNDLE ..."
mkdir -p "$APP_BUNDLE/Contents/MacOS" "$APP_BUNDLE/Contents/Resources"
cp -f "$APP_BIN" "$APP_BUNDLE/Contents/MacOS/Seekinward"
cp -f "$HOOK_BIN" "$APP_BUNDLE/Contents/MacOS/seekinward-hook"
chmod +x "$APP_BUNDLE/Contents/MacOS/Seekinward" "$APP_BUNDLE/Contents/MacOS/seekinward-hook"

cat > "$APP_BUNDLE/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>zh_CN</string>
    <key>CFBundleExecutable</key>
    <string>Seekinward</string>
    <key>CFBundleIdentifier</key>
    <string>com.seekinward.app</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>Seekinward</string>
    <key>CFBundleDisplayName</key>
    <string>Seekinward</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>1.0.0</string>
    <key>CFBundleVersion</key>
    <string>1</string>
    <key>LSMinimumSystemVersion</key>
    <string>14.0</string>
    <key>LSUIElement</key>
    <true/>
    <key>NSHighResolutionCapable</key>
    <true/>
</dict>
</plist>
PLIST

echo "==> Ad-hoc signing $APP_BUNDLE ..."
codesign --force --deep --sign - "$APP_BUNDLE" >/dev/null 2>&1 || true

echo "==> Done!"
echo "App:  $APP_BUNDLE"
echo "Hook: $APP_BUNDLE/Contents/MacOS/seekinward-hook"
