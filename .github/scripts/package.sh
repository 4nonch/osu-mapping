#!/usr/bin/env bash
# Builds one osu!mapping unofficial package with Velopack (vpk) for one runtime.
# Used by .github/workflows/release-packaging.yml; also runs locally (Linux on Linux, macOS on macOS,
# Windows in Git Bash), with vpk installed as a global dotnet tool in the Velopack package's version.
#
#   .github/scripts/package.sh <rid> <version> [output dir, default: packages]
#
# rid: win-x64, linux-x64, osx-arm64 or osx-x64. version: the release tag, e.g. 2026.1117.0-lazer-mapping.1.
# The output dir gets the files to attach to the GitHub release: Velopack's update files
# (releases.<channel>.json and the .nupkg, which the in-game updater reads) and the download
# (install.exe, osu-mapping.AppImage or osu-mapping.app.<arch>.zip).
set -euo pipefail

rid=${1:?runtime identifier}
version=${2:?version}
out=${3:-packages}

readonly pack_id=osu-mapping
readonly title='osu!mapping unofficial'
readonly authors='osu!mapping unofficial'
readonly bundle_id=io.github.4nonch.osu-mapping

if [[ $version == v* || $version == *-lazer || $version != *mapping.* ]]; then
    echo "Version '$version' doesn't follow the fork's scheme (<official tag>-mapping.<n>, no 'v', never ending in -lazer)." >&2
    exit 1
fi

root=$(cd "$(dirname "$0")/../.." && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
publish=$work/publish
mkdir -p "$out"
out=$(cd "$out" && pwd)

case $rid in
    win-x64) os=win; main_exe='osu!.exe' ;;
    linux-x64) os=linux; main_exe='osu!' ;;
    osx-arm64 | osx-x64) os=osx; main_exe='osu!' ;;
    *) echo "Unknown runtime '$rid'." >&2; exit 1 ;;
esac

echo "::group::Publish $rid $version"
dotnet publish "$root/osu.Desktop" -c Release -r "$rid" --self-contained -o "$publish" -p:Version="$version"
echo "::endgroup::"

# Licences: osu!, Beat This! (the timing detection is ported from it) and ONNX Runtime (runs the model).
ort_version=$(sed -n 's/.*"Microsoft.ML.OnnxRuntime" Version="\([^"]*\)".*/\1/p' "$root/osu.Game/osu.Game.csproj")
ort_package=$(dotnet nuget locals global-packages --list | sed 's/^global-packages: //')/microsoft.ml.onnxruntime/$ort_version
mkdir -p "$publish/licences"
cp "$root/LICENCE" "$publish/licences/osu-LICENCE.txt"
cp "$root/packaging/licences/beat-this-LICENSE.txt" "$publish/licences/"
cp "$ort_package/LICENSE" "$publish/licences/onnxruntime-LICENSE.txt"
cp "$ort_package/ThirdPartyNotices.txt" "$publish/licences/onnxruntime-ThirdPartyNotices.txt"

echo "::group::Native libraries in $rid"
(cd "$publish" && find . -maxdepth 1 -type f \( -iname '*.so' -o -iname '*.so.*' -o -iname '*.dylib' \
    -o -iname 'onnxruntime*.dll' -o -iname 'SDL*.dll' -o -iname 'bass*.dll' -o -iname 'realm*.dll' -o -iname '*sqlite3*.dll' \
    -o -iname 'veldrid*.dll' -o -iname 'av*.dll' -o -iname 'sw*.dll' -o -iname 'libEGL.dll' -o -iname 'libGLESv2.dll' \) | sort)
echo "::endgroup::"

# grep -E: the macOS runner's BSD grep doesn't take GNU's \? and \| in basic expressions.
ort_pattern='^(lib)?onnxruntime\.(dll|so|dylib)$'
if ls "$publish" | grep -qiE "$ort_pattern"; then
    echo "ONNX Runtime: $(ls "$publish" | grep -iE "$ort_pattern")"
elif [[ $rid == osx-x64 ]]; then
    echo "ONNX Runtime: none for osx-x64 (not shipped since 1.24); Detect timing says it isn't available."
else
    echo "ONNX Runtime native library missing from the $rid package." >&2
    exit 1
fi

args=(
    --packId "$pack_id"
    --packVersion "$version"
    --packTitle "$title"
    --packAuthors "$authors"
    --packDir "$publish"
    --mainExe "$main_exe"
    --runtime "$rid"
    --channel "$rid"
    --outputDir "$work/releases"
    --delta None
)

echo "::group::vpk pack $rid"
case $os in
    win)
        vpk "[win]" pack "${args[@]}" --icon "$root/osu.Desktop/lazer.ico" --noPortable
        ;;
    linux)
        vpk "[linux]" pack "${args[@]}" --icon "$root/assets/lazer.png" --categories Game
        ;;
    osx)
        iconset=$work/AppIcon.iconset
        mkdir -p "$iconset"
        for size in 16 32 128 256 512; do
            sips -z $size $size "$root/assets/lazer.png" --out "$iconset/icon_${size}x${size}.png" > /dev/null
            sips -z $((size * 2)) $((size * 2)) "$root/assets/lazer.png" --out "$iconset/icon_${size}x${size}@2x.png" > /dev/null
        done
        iconutil -c icns "$iconset" -o "$work/AppIcon.icns"
        vpk "[osx]" pack "${args[@]}" --icon "$work/AppIcon.icns" --bundleId "$bundle_id" --noInst
        ;;
esac
echo "::endgroup::"

# Velopack's update files keep their names: the updater looks them up by name.
cp "$work/releases/releases.$rid.json" "$work/releases/$pack_id-$version-$rid-full.nupkg" "$out/"

case $rid in
    win-x64) cp "$work/releases/$pack_id-$rid-Setup.exe" "$out/install.exe" ;;
    linux-x64) cp "$work/releases/$pack_id-$rid.AppImage" "$out/$pack_id.AppImage" ;;
    osx-arm64) cp "$work/releases/$pack_id-$rid-Portable.zip" "$out/$pack_id.app.Apple.Silicon.zip" ;;
    osx-x64) cp "$work/releases/$pack_id-$rid-Portable.zip" "$out/$pack_id.app.Intel.zip" ;;
esac

echo "Packaged $rid:"
ls -l "$out"
