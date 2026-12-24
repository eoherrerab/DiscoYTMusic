# Third-party notices

Disco YT Music itself is released under the [MIT license](LICENSE). The release files also contain the following
third-party components, each under its own license.

## In both release files

**Microsoft Edge WebView2 SDK** (`Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.WinForms.dll`,
`WebView2Loader.dll`) — Copyright (C) Microsoft Corporation. Redistributed under its BSD-style license, included as
`BepInEx/DiscoYTMusic/Host/LICENSE-WebView2.txt`. The WebView2 Runtime itself is not included: it comes with Windows.

## Only in the "with BepInEx" release file

**BepInEx 5.4.23.6** (`BepInEx/core`, `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`) — LGPL-2.1.
Unmodified; source code at <https://github.com/BepInEx/BepInEx>. It includes:

| Component | License | Source |
|---|---|---|
| UnityDoorstop 4 | LGPL-2.1 | <https://github.com/NeighTools/UnityDoorstop> |
| HarmonyX | MIT | <https://github.com/BepInEx/HarmonyX> |
| MonoMod | MIT | <https://github.com/MonoMod/MonoMod> |
| Mono.Cecil | MIT | <https://github.com/jbevain/cecil> |

The full LGPL-2.1 text: <https://www.gnu.org/licenses/old-licenses/lgpl-2.1.html>.

## Not included

Disco Simulator and its files belong to their developers; the mod only reads the game at run time (for example, the
sign-in window takes the game's icon from the game's own executable). YouTube and YouTube Music are trademarks of
Google LLC. This project is not affiliated with either.
