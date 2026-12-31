#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/../.."
case "$(uname -m)" in
  arm64) host=arm64 ;;
  x86_64) host=x64 ;;
  *) echo "Unsupported Mac architecture" >&2; exit 1 ;;
esac
arch=${1:-$host}
case "$arch" in
  arm64) cpu=arm64 ;;
  x64) cpu=x86_64 ;;
  *) echo "Use arm64 or x64" >&2; exit 1 ;;
esac
verify_app() {
  local bundle="$1"
  codesign --verify --strict "$bundle"
  xcrun lipo "$bundle/Contents/MacOS/DockWM.Mac" -verify_arch "$cpu"
  xcrun lipo "$bundle/Contents/MacOS/libDockMac.dylib" -verify_arch "$cpu"
  if [[ "$arch" == "$host" ]]; then
    DOCKWM_MAC_LIBRARY="$PWD/$bundle/Contents/MacOS/libDockMac.dylib" \
      dotnet test tests/DockWM.Mac.Tests -c Release --filter FullyQualifiedName~NativeTests.Bridge
  else
    echo "Cross-build for $arch. Native bridge execution requires a matching Mac."
  fi
}
out="artifacts/osx-$arch"
mkdir -p "$out"
stage=$(mktemp -d "$out/build.XXXXXX")
app="$stage/DockWM.app"
bin="$app/Contents/MacOS"
mkdir -p "$bin"
dotnet publish src/DockWM.Mac -c Release -r "osx-$arch" --self-contained true \
  -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o "$bin"
xcrun clang -arch "$cpu" -dynamiclib -fobjc-arc -fblocks -mmacosx-version-min=14.0 \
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
verify_app "$app"
archive="$out/DockWM-macOS-$arch.zip"
ditto -c -k --keepParent "$app" "$archive"
ditto -x -k "$archive" "$stage/check"
verify_app "$stage/check/DockWM.app"
echo "Built $app and $archive"
