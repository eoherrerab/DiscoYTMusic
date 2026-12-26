# Changelog

## 1.0.1

- Fixed: short cuts in the music about once a minute, at about the same point of each song, since the WebView2
  Runtime 159 update. The hidden browser's audio ran 0.5–1.6 % slow; it now keeps exact time, with any output
  device.

## 1.0.0

First public release, for Disco Simulator 0.95.

- YT MUSIC category in the club's music widget: a YouTube Music playlist or album, with play/pause, next, previous,
  shuffle, volume and the song list.
- The music plays as the game's own sound (game volumes, Discord's per-application capture).
- YT Music tab in Options: the link and its check, sign-in, the WebView2 runtime, the activity log; in the game's
  13 languages.
- Falls back to the game's music without a connection, and comes back with it.
- Skips songs that cannot be played and live streams; handles ads, changes of audio output device, cookie consent
  and expired sessions.
- Turns itself off, with a notice in the main menu, if a game update changes what it relies on.
- Optional activity log (CSV), one file per game session.
