# Disco YT Music

**English** · [Español](README.es.md)

A mod for **Disco Simulator** (Steam) that plays your **YouTube Music** playlist or album in your club, as one
more music category, **YT MUSIC**, next to the game's own.

- Plays through the game's own music widget: play/pause, next, previous, shuffle, volume and the song list.
- The music is the game's sound: the game's Music and General volumes apply to it, and Discord picks it up when you
  stream only the game's window.
- Sign in with your YouTube Music account for your private playlists, or use public ones without signing in.
- Looks and behaves like part of the game: its options are a new **YT Music** tab in the game's Options, in the
  game's 13 languages.
- Goes back to the game's music by itself if the internet connection drops, and back to YouTube Music when it
  returns (unless you picked another category meanwhile).
- Optional activity log (CSV) of everything that played.

## Requirements

- **Disco Simulator 0.95** on Windows 10 or 11 (64-bit). If a game update changes what the mod relies on, the mod
  turns itself off and says so in the main menu; the game keeps working as always.
- **Microsoft Edge WebView2 Runtime**: comes with Windows 11 and current Windows 10. If it is missing, the YT Music
  tab says so and its **Install** button opens Microsoft's download page.
- An internet connection.
- Optional: a YouTube Music account. With **YouTube Music Premium** there are no ads; without Premium, or without
  signing in, YouTube Music plays its ads as usual.

## Installing

Download the latest release from the [Releases page](https://github.com/eoherrerab/DiscoYTMusic/releases). There
are two files:

| File | For |
|---|---|
| `DiscoYTMusic-<version>-with-BepInEx.zip` | You have never installed mods in Disco Simulator. It includes BepInEx 5, the mod loader. |
| `DiscoYTMusic-<version>.zip` | You already have BepInEx 5 (x64) in the game. Only the mod. |

1. In Steam, right-click **Disco Simulator** > **Manage** > **Browse local files**. This opens the game's folder
   (the one with `Disco Simulator.exe`).
2. Extract the whole zip into that folder, keeping its folders.
3. Start the game. The first start takes a little longer while BepInEx prepares itself.

## Using it

1. In the game, open **Options** > **YT Music**.
2. Paste the link of a playlist or album from YouTube Music (or YouTube) and press **Save**. The mod checks the link
   and shows its name.
3. Optional: press **Sign in** to use your account. Google's own sign-in page opens in a window; the mod never reads
   your password, and the session is kept on your computer only.
4. In your club, pick the **YT MUSIC** category in the music widget.

Mixes ("My Mix", radio) and single songs cannot be used: they are endless or have no list. Live streams in a
playlist are skipped.

## Where things are kept

| What | Where |
|---|---|
| Settings | `BepInEx/config/com.discosim.ytmusic.cfg` (most of them also in Options > YT Music) |
| The hidden browser's data (your sign-in) | `BepInEx/DiscoYTMusic/WebView2Profile`. **Sign out** clears it. |
| Activity log (if on) | `%AppData%\DiscoYTMusic\Logs`, one CSV file per game session. See [the activity log](docs/ACTIVITY_LOG.md). |
| Technical log | `BepInEx/LogOutput.log`, rewritten at each game start |

## Antivirus warnings

The mod starts a small helper program, `DiscoYTMusicHost.exe`, that runs YouTube Music in a hidden browser window.
It is not signed with a paid certificate, so some antivirus programs or Windows SmartScreen may warn about it. The
whole source code is in this repository, and you can [build it yourself](docs/DEVELOPMENT.md).

## Problems?

Open an [issue](https://github.com/eoherrerab/DiscoYTMusic/issues/new/choose) and attach `BepInEx/LogOutput.log`
from right after the problem (it is rewritten each time the game starts).

## Known limitations

- With the game open for many hours in a row, the hidden browser's memory grows by about 30 MB per hour (about
  450 MB over 15 hours). It is all freed when the game closes.
- The mod relies on YouTube Music's web page. If YouTube changes it, something may stop working until the mod is
  updated; the mod checks the page each time it opens a playlist and says so in Options if something is missing.

## Uninstalling

Delete `BepInEx/plugins/DiscoYTMusic.dll` and the folder `BepInEx/DiscoYTMusic`. Optionally, also
`BepInEx/config/com.discosim.ytmusic.cfg` and `%AppData%\DiscoYTMusic`.

To remove BepInEx too, delete `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`, `changelog.txt` and the
`BepInEx` folder from the game's folder.

## About

Not affiliated with Google, YouTube or the developers of Disco Simulator. The mod plays music through YouTube
Music's own web player, with your own account; it does not download music or block ads.

Released under the [MIT license](LICENSE). Third-party components: see [THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES.md).
For how the mod works inside and how to build it, see [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).
