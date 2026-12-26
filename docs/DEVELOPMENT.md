# Development

How the mod is built inside, and how to build and package it.

## Layout

```
README.md, README.es.md  for players (English, Spanish)
docs/                    the activity log (both languages) and this file
.github/                 issue templates
release.sh               packages the release zips (see below)
mod/                     the BepInEx plugin (DiscoYTMusic.dll)
  build.sh               builds out/DiscoYTMusic.dll
  lang/                  translations, embedded in the DLL (see lang/README.md)
  tools/                 check_translations.py
  src/
    Plugin.cs            entry point: settings, compatibility check, start-up
    Patches.cs           Harmony patches on the game (music widget, audio, options, loading screen)
    Club/                the music widget in the club
      Controller.cs        YT MUSIC category: switching between YouTube Music and the game's music
      Controller.*.cs      play controls and their locks, song list and time, category bar, health checks,
                           output-device changes, activity tracking, language
      Marquee.cs           scrolling two-line titles
      SongTooltip.cs       the game's tooltip on cut song names
      MusicPanelAccess.cs  access to the game's MusicPanel internals
    Options/             the YT MUSIC tab in the game's Options
      OptionsTab.cs        building the tab from the game's own rows
      OptionsTab.*.cs      layout, language, pending changes and Save/Default, and one file per section
                           (Playlist, Account, Log)
      TextTooltip.cs       the game's tooltip on cut texts
      FolderPicker.cs      Windows' folder dialog
    Player/              the hidden YouTube Music player
      YtPlayer.cs          player thread: commands, main loop, page helpers
      YtPlayer.*.cs        opening playlists, play queue, link checks, connection, account, self-check
      PlayerScripts.cs     the JavaScript run in the page (audio capture, controls, reading the page)
      HostProcess.cs       talks to the host process (JSON lines in, framed JSON and audio out)
      Playlist.cs          playlist and album links
      Models.cs            what the player reports, songs, commands
    Audio/               playing the captured audio
      YtAudio*.cs          ring buffer, speed control, fades, output thread
      WaveOut.cs           Windows audio output (winmm)
      DefaultAudioDevice.cs  watches Windows' default output device
    Common/
      ActivityLog.cs, ActivityFields.cs  the CSV activity log and its columns
      Text*.cs             texts and translations
      Compatibility.cs     the game-version check and its notice
      Json.cs, Ui.cs, Win32.cs  helpers
host/                    DiscoYTMusicHost.exe: WinForms + WebView2, hosts the hidden browser
  src/
    Program.cs           entry point
    HostForm.cs          the hidden window: commands, DevTools calls, sign-in window, memory log
    AudioSocket.cs       the local WebSocket the page's audio arrives on
    MiniJson.cs          JSON
```

## How the audio flows

1. The page's audio goes through an AudioWorklet that cuts 16-bit stereo chunks (about 21 ms each), tagged with a
   counter that changes with each song. A worker sends them to the host over a local WebSocket (127.0.0.1, random
   port and path), so the page's busy main thread (e.g. while shuffling a long queue) is not on the way; while that
   socket is not open, they go through the page instead.
2. The host forwards them to the mod over its standard output.
3. The mod keeps them in a ring buffer (0.25 s target). A PI controller nudges the playback speed (at most 0.3 %)
   to follow the clock difference between the browser and the sound card, with cubic interpolation.
4. A dedicated thread keeps about 0.2 s queued in Windows (winmm), so pauses of the game's C# code do not cut the
   sound. The game's Music and General volumes are applied there.

## Design choices

- **Hidden browser, not a downloader.** YouTube Music plays in its own web player (WebView2) with the user's own
  account, ads included; the mod only captures the page's sound and presses its buttons.
- **The game's sound.** The captured audio is played from the game's own process, so Windows, the game's volumes
  and Discord's per-application capture all treat it as the game's.
- **No output device for the page.** The page's AudioContext is made with `sinkId: { type: 'none' }`: it renders
  for the capture only, timed by the renderer, and opens no audio stream in Windows (nothing in the volume mixer).
  With a normal, muted output instead, WebView2 159 times the page's audio by its muted stream, which ran 0.5–1.6 %
  slow: the buffer ran dry about once a minute. The tab stays muted as a fallback, and an older runtime without
  `sinkId` gets the default device.
- **Vanilla look.** Every row, button, tooltip and notice is built from the game's own UI objects, not drawn by the
  mod.
- **Safe on game updates.** At start the mod checks that every game type, field and method it uses still exists
  (`Common/Compatibility.cs`); if not, it patches nothing and shows a notice in the main menu.

## Memory over long sessions

With the game open for many hours, the hidden browser's memory grows by about 30 MB per hour. Measured: it is not
in the page's JavaScript (stable at ~45 MB), its DOM (~20,000 elements, stable), nor the worker's heap (back to
~280 KB after each forced clean-up), and it does not happen when the audio goes through the page instead of the
WebSocket. It seems to be Chromium's own memory per WebSocket message (about 47 a second). Forcing garbage
collection does not free it; reloading the page would, but loses YouTube Music's queue and shuffle order. Sending
fewer, larger messages is the next thing to try if it ever matters.

## Building

Needs the .NET SDK (its Roslyn `csc.dll`) and a folder with the reference assemblies: the game's
`Disco Simulator_Data/Managed` DLLs, `BepInEx.dll`, `0Harmony.dll`, and for the host the WebView2 SDK DLLs.

```
REFS=/path/to/refs sh mod/build.sh
REFS=/path/to/refs sh host/build.sh
```

The mod builds with warnings as errors.

## Packaging a release

```
BEPINEX=/path/to/BepInEx_win_x64 WEBVIEW2=/path/to/webview2-dlls sh release.sh
```

- `BEPINEX`: an extracted BepInEx 5 x64 release (`winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`,
  `changelog.txt`, `BepInEx/core`). The releases ship BepInEx 5.4.23.6.
- `WEBVIEW2`: `Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.WinForms.dll` and the x64
  `WebView2Loader.dll` from the WebView2 SDK NuGet package, with its `LICENSE.txt`.

It writes `release/DiscoYTMusic-<version>.zip` (the mod only) and `release/DiscoYTMusic-<version>-with-BepInEx.zip`,
both laid out to be extracted into the game's folder.

## Translations

See [mod/lang/README.md](../mod/lang/README.md).
