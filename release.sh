#!/bin/sh
# Builds the mod and the host, and packages the two release zips into release/:
#   DiscoYTMusic-<version>.zip               the mod only (for a game that already has BepInEx 5 x64)
#   DiscoYTMusic-<version>-with-BepInEx.zip  the mod plus BepInEx, extracted over the game's folder
# BEPINEX:  an extracted BepInEx 5 x64 release (winhttp.dll, doorstop_config.ini, .doorstop_version, changelog.txt,
#           BepInEx/core).
# WEBVIEW2: Microsoft.Web.WebView2.Core.dll, Microsoft.Web.WebView2.WinForms.dll, the x64 WebView2Loader.dll and
#           LICENSE-WebView2.txt.
set -e
cd "$(dirname "$0")"
: "${BEPINEX:?set BEPINEX to an extracted BepInEx 5 x64 release}"
: "${WEBVIEW2:?set WEBVIEW2 to the folder with the WebView2 SDK DLLs}"

sh mod/build.sh > /dev/null
sh host/build.sh > /dev/null
version=$(sed -n 's/.*public const string Version = "\(.*\)";.*/\1/p' mod/src/Plugin.cs)

work=$(mktemp -d)
mod="$work/mod"
mkdir -p "$mod/BepInEx/plugins" "$mod/BepInEx/DiscoYTMusic/Host"
cp mod/out/DiscoYTMusic.dll "$mod/BepInEx/plugins/"
cp host/out/DiscoYTMusicHost.exe host/out/DiscoYTMusicHost.exe.config "$mod/BepInEx/DiscoYTMusic/Host/"
for f in Microsoft.Web.WebView2.Core.dll Microsoft.Web.WebView2.WinForms.dll WebView2Loader.dll LICENSE-WebView2.txt; do
  cp "$WEBVIEW2/$f" "$mod/BepInEx/DiscoYTMusic/Host/"
done
cp LICENSE "$mod/BepInEx/DiscoYTMusic/LICENSE.txt"
cp THIRD-PARTY-NOTICES.md "$mod/BepInEx/DiscoYTMusic/"

full="$work/full"
mkdir -p "$full/BepInEx/core"
cp -R "$mod/." "$full/"
for f in winhttp.dll doorstop_config.ini .doorstop_version changelog.txt; do cp "$BEPINEX/$f" "$full/"; done
cp "$BEPINEX/BepInEx/core/"* "$full/BepInEx/core/"

mkdir -p release
out=$(pwd)/release
rm -f "$out/DiscoYTMusic-$version.zip" "$out/DiscoYTMusic-$version-with-BepInEx.zip"
(cd "$mod" && zip -qrX "$out/DiscoYTMusic-$version.zip" .)
(cd "$full" && zip -qrX "$out/DiscoYTMusic-$version-with-BepInEx.zip" .)
rm -rf "$work"
ls -la release
