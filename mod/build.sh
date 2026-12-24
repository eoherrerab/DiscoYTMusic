#!/bin/sh
# Builds out/DiscoYTMusic.dll (BepInEx 5 plugin, .NET Framework 4.x / Unity Mono).
# REFS: folder with the game's Managed DLLs (Disco Simulator_Data/Managed) plus BepInEx.dll and 0Harmony.dll.
set -e
cd "$(dirname "$0")"
REFS=${REFS:-../../refs}
CSC=${CSC:-$(ls /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll | tail -1)}
mkdir -p out
refs=""
for f in mscorlib System System.Core System.Xml System.Windows.Forms System.Drawing \
         Assembly-CSharp Assembly-CSharp-firstpass Unity.TextMeshPro \
         UnityEngine UnityEngine.CoreModule UnityEngine.UI UnityEngine.UIModule UnityEngine.AudioModule \
         UnityEngine.TextRenderingModule UnityEngine.IMGUIModule UnityEngine.InputLegacyModule \
         UnityEngine.AnimationModule UnityEngine.PhysicsModule BepInEx 0Harmony; do
  refs="$refs -r:$REFS/$f.dll"
done
# Translations are embedded as DiscoYTMusic.lang.<code>.lang
resources=""
for f in lang/*.lang; do
  resources="$resources -resource:$f,DiscoYTMusic.lang.$(basename "$f")"
done
dotnet "$CSC" -nologo -nostdlib -noconfig -target:library -langversion:7.3 -optimize+ -warn:4 -warnaserror+ \
  -out:out/DiscoYTMusic.dll $refs $resources $(find src -name "*.cs" | sort)
ls -la out/DiscoYTMusic.dll
