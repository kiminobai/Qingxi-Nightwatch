#!/bin/bash
set -euo pipefail

root="$(cd "$(dirname "$0")" && pwd)"
if [[ "$(uname -s)" != Darwin ]]; then
    echo '请在 macOS 上运行此脚本。' >&2
    exit 1
fi
if ! command -v dotnet >/dev/null && [[ -x "$HOME/.dotnet/dotnet" ]]; then
    export PATH="$HOME/.dotnet:$PATH"
fi
if ! command -v dotnet >/dev/null || ! dotnet --list-sdks | awk '/^10\./ {found=1} END {exit !found}'; then
    echo '构建需要 .NET 10 SDK。' >&2
    exit 1
fi
if ! xcrun --find clang >/dev/null; then
    echo '构建需要 Xcode Command Line Tools。' >&2
    exit 1
fi

runtime_line="$(dotnet --list-runtimes | awk '/^Microsoft\.NETCore\.App 10\./ { line=$0 } END { print line }')"
runtime_version="$(awk '{print $2}' <<< "$runtime_line")"
runtime_parent="${runtime_line#*[}"
runtime_parent="${runtime_parent%]}"
if [[ -z "$runtime_version" ]]; then
    echo '找不到 .NET 10 运行时。' >&2
    exit 1
fi
runtime_root="$(cd "$runtime_parent/../.." && pwd)"
host_library="$runtime_root/host/fxr/$runtime_version/libhostfxr.dylib"
if [[ ! -f "$host_library" ]]; then
    echo '找不到 .NET 10 运行时或其配套的 hostfxr。' >&2
    exit 1
fi
arch="$(uname -m)"
rid=osx-arm64
if [[ "$arch" == x86_64 ]]; then rid=osx-x64; fi
if ! lipo -verify_arch "$arch" "$host_library"; then
    echo '请使用与当前终端架构一致的 .NET 10 SDK。' >&2
    exit 1
fi

stage="$(mktemp -d "${TMPDIR:-/tmp}/Qingxi.XXXXXXXX")"
trap 'rm -rf "$stage"' EXIT
app="$stage/青溪守夜.app"
contents="$app/Contents"
managed="$contents/MacOS"
runtime="$contents/Resources/dotnet"
mkdir -p "$managed" "$contents/Resources" "$runtime/host/fxr/$runtime_version" "$runtime/shared/Microsoft.NETCore.App"

# Use the SDK's installed runtime so the app can be built offline and run without .NET preinstalled.
dotnet publish "$root/mac/Qingxi.csproj" -c Release -r "$rid" --self-contained false \
    -p:PublishSingleFile=true -p:EnableSingleFileAnalyzer=false -p:DebugType=None -p:NuGetAudit=false -o "$managed" >&2
cp "$host_library" "$runtime/host/fxr/$runtime_version/"
cp -R "$runtime_parent/$runtime_version" "$runtime/shared/Microsoft.NETCore.App/"
cp "$runtime_root/LICENSE.txt" "$runtime_root/ThirdPartyNotices.txt" "$runtime/"
xcrun clang -arch "$arch" -mmacosx-version-min=14.0 -fobjc-arc -O2 -Wall -Wextra -Werror -dynamiclib \
    "$root/mac/Native.m" -framework AppKit -framework ImageIO -o "$managed/libQingxiMac.dylib"
cp "$root/mac/Info.plist" "$contents/Info.plist"

# Generate a Finder icon from the existing Windows artwork.
sips -s format png "$root/src/icon.ico" --out "$stage/icon.png" >/dev/null
sips -s format icns "$stage/icon.png" --out "$contents/Resources/Qingxi.icns" >/dev/null
codesign --force --sign - "$managed/libQingxiMac.dylib"
codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"

mkdir -p "$root/dist"
output="$root/dist/青溪守夜-$arch.app"
staged_output="$root/dist/.青溪守夜-$arch-$$.app"
ditto "$app" "$staged_output"
if [[ -e "$output" ]]; then
    mv "$output" "$stage/previous.app"
fi
if ! mv "$staged_output" "$output"; then
    if [[ -e "$stage/previous.app" ]]; then mv "$stage/previous.app" "$output"; fi
    exit 1
fi
printf '%s\n' "$output"
