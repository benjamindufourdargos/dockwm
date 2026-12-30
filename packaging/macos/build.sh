#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/../.."
case "$(uname -m)" in
  arm64) arch=arm64 ;;
  x86_64) arch=x64 ;;
  *) echo "Unsupported Mac architecture" >&2; exit 1 ;;
esac
out="artifacts/osx-$arch"
mkdir -p "$out"
stage=$(mktemp -d "$out/build.XXXXXX")
app="$stage/DockWM.app"
bin="$app/Contents/MacOS"
mkdir -p "$bin"
dotnet publish src/DockWM.Mac -c Release -r "osx-$arch" --self-contained true \
  -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o "$bin"
xcrun clang -dynamiclib -fobjc-arc -fblocks -mmacosx-version-min=14.0 \
  -framework Cocoa -framework ApplicationServices -framework ScreenCaptureKit -framework ServiceManagement \
  -framework AVFoundation -framework CoreMedia -framework QuartzCore src/DockWM.Mac/DockMac.m \
  -o "$bin/libDockMac.dylib"
cp packaging/macos/Info.plist "$app/Contents/"
version=$(dotnet msbuild src/DockWM.Mac/DockWM.Mac.csproj -getProperty:Version)
plutil -replace CFBundleShortVersionString -string "$version" "$app/Contents/Info.plist"
plutil -replace CFBundleVersion -string "$version" "$app/Contents/Info.plist"
for library in "$bin"/*.dylib; do
  codesign --force --sign - "$library"
done
codesign --force --sign - "$app"
codesign --verify --strict "$app"
"$bin/DockWM.Mac" --check-bridge
archive="$out/DockWM-macOS-$arch.zip"
ditto -c -k --keepParent "$app" "$archive"
ditto -x -k "$archive" "$stage/check"
codesign --verify "$stage/check/DockWM.app"
"$stage/check/DockWM.app/Contents/MacOS/DockWM.Mac" --check-bridge
echo "Built $app and $archive"
