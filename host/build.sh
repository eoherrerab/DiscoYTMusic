#!/bin/sh
# Builds out/DiscoYTMusicHost.exe (x64, .NET Framework 4.6.2+, WinForms + WebView2).
# REFS: folder with mscorlib/System/WinForms reference assemblies (the game's Managed folder works)
#       plus Microsoft.Web.WebView2.Core.dll and Microsoft.Web.WebView2.WinForms.dll (WebView2 SDK).
set -e
cd "$(dirname "$0")"
REFS=${REFS:-../../refs}
CSC=${CSC:-$(ls /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll | tail -1)}
mkdir -p out
refs=""
for f in mscorlib System System.Core System.Windows.Forms System.Drawing \
         Microsoft.Web.WebView2.Core Microsoft.Web.WebView2.WinForms; do
  refs="$refs -r:$REFS/$f.dll"
done
dotnet "$CSC" -nologo -nostdlib -noconfig -target:winexe -platform:x64 -langversion:7.3 -optimize+ \
  -out:out/DiscoYTMusicHost.exe $refs src/*.cs
cp DiscoYTMusicHost.exe.config out/
ls -la out
