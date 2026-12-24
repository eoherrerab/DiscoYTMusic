# Activity log (CSV)

**English** · [Español](ACTIVITY_LOG.es.md)

Optional (Options > YT Music), on by default, in `%AppData%\DiscoYTMusic\Logs` unless another folder is chosen. It
follows YouTube Music only (not the game's own categories). One file per game session,
`DiscoYTMusic-activity-<session.id>.csv`, UTF-8 with a BOM, every field quoted (RFC 4180). The file is opened for each
line and closed again: it can be opened, moved or deleted while the game runs, and is made again (with its header)
if it is gone. Lines that cannot be written (e.g. the file is open in Excel) are kept and written at the next try.

Each line is one event. Empty = does not apply or not known. Booleans `true`/`false`; dates ISO 8601 with the offset;
durations and positions in seconds, with a decimal point.

## Columns

| Column | Type | Filled in |
|---|---|---|
| `_id` | UUID v4 | every line |
| `timestamp` | date | every line |
| `eventType` | text | every line (see below) |
| `session.id` | text (`yyyy-MM-dd_HH-mm-ss`, when the game started) | every line |
| `mod.version` | text | every line |
| `mod.statusReason` | `user`, `defaults`, `playlist_changed`, `playlist_available`, `playlist_unavailable`, `no_playable`, `player_kept_closing`, `self_check_failed`, `other` | `mod.enable`, `mod.disable` |
| `track.id` | text (YouTube video id) | song events |
| `track.title`, `track.artist` | text | song events |
| `track.duration` | seconds | song events (empty for live streams) |
| `track.position` | seconds | song events (where in the song it happened) |
| `track.startReason` | `auto`, `next`, `previous`, `selected`, `open` (first song after a playlist opens) | `track.start` |
| `track.pauseDuration` | seconds | `track.resume` |
| `playlist.id` | text | when a playlist is saved or being checked |
| `playlist.type` | `playlist`, `album` | with `playlist.id` |
| `playlist.title`, `playlist.author` | text | with `playlist.id` |
| `playlist.lastCheck` | date | with `playlist.id`, once Google has confirmed it |
| `playlist.isAvailable`, `playlist.isPlayable` | boolean | with `playlist.id`, once checked this session |
| `buffering.duration` | seconds | `buffering.end` |
| `ad.duration` | seconds | `ad.end` |
| `connection.offlineDuration` | seconds | `connection.restored` |
| `player.webViewVersion` | text | once the player has started |
| `player.ytMusicVersion` | text (YouTube Music's page version) | once the page has been checked |
| `player.restartAttempt` | number | `player.restart` |
| `audioDevice.name` | text (Windows' default output) | every line |
| `account.isSignedIn` | boolean | every line, once known |
| `account.lastCheck` | date | once Google has confirmed the session |
| `game.version` | text | every line |
| `game.scene` | text (Unity scene: `MainMenu`, `LoadingScreen`, the club's map...) | every line |
| `log.folder` | text | every line |

## Events

| Event | When |
|---|---|
| `track.start` | A song starts: a new one, or the same one back at its start by Previous or by picking it again |
| `track.pause`, `track.resume` | The user pauses or resumes (pauses YouTube makes and undoes by itself are not logged) |
| `track.select` | A song is picked from the song list; written when it starts, with the player's title and artist and the time of the click (each click is logged) |
| `playback.next`, `playback.previous`, `playback.shuffle` | The widget's buttons |
| `buffering.start`, `buffering.end` | A wait for the song of more than 1.5 s |
| `ad.start`, `ad.end` | An ad |
| `playlist.open` | The playlist opens (every time, the same one again too) |
| `playlist.refresh` | Refresh in Options updates the song list of the playlist that is playing |
| `playlist.unavailable`, `playlist.unplayable` | It no longer exists or is private; none of its songs can be played |
| `connection.lost`, `connection.restored` | No internet: the club falls back to the game's music; and back |
| `audioDevice.lost`, `audioDevice.change` | Windows' default output device goes away (the song holds); a new one is in use |
| `player.restart` | The hidden browser closed unexpectedly and is started again |
| `player.cookieConsentBlocked` | YouTube asks to accept cookies and it could not be answered |
| `account.signIn`, `account.signOut` | Signing in and out |
| `mod.enable`, `mod.disable` | The mod is turned on or off (by the user or by itself, see `mod.statusReason`) |
| `log.enable`, `log.folderChange` | This log is turned on or moved to another folder |
| `game.quit` | The game closes |
