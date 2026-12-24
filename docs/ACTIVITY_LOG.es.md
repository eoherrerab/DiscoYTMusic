# Registro de actividad (CSV)

[English](ACTIVITY_LOG.md) · **Español**

Opcional (Opciones > YT Music) y activado por defecto. Se guarda en `%AppData%\DiscoYTMusic\Logs`, salvo que elijas
otra carpeta. Sigue solo a YouTube Music, no a las categorías del juego. Un archivo por sesión de juego,
`DiscoYTMusic-activity-<session.id>.csv`, en UTF-8 con BOM y con cada campo entre comillas (RFC 4180). El archivo se
abre para cada línea y se vuelve a cerrar: puedes abrirlo, moverlo o borrarlo con el juego abierto, y se vuelve a
crear (con su encabezado) si ya no está. Las líneas que no se pueden escribir (por ejemplo, porque el archivo está
abierto en Excel) se guardan y se escriben en el siguiente intento.

Cada línea es un evento. Vacío = no aplica o no se conoce. Booleanos `true`/`false`; fechas en ISO 8601 con la zona
horaria; duraciones y posiciones en segundos, con punto decimal.

## Columnas

| Columna | Tipo | Se llena en |
|---|---|---|
| `_id` | UUID v4 | todas las líneas |
| `timestamp` | fecha | todas las líneas |
| `eventType` | texto | todas las líneas (ver abajo) |
| `session.id` | texto (`yyyy-MM-dd_HH-mm-ss`, cuando se abrió el juego) | todas las líneas |
| `mod.version` | texto | todas las líneas |
| `mod.statusReason` | `user`, `defaults`, `playlist_changed`, `playlist_available`, `playlist_unavailable`, `no_playable`, `player_kept_closing`, `self_check_failed`, `other` | `mod.enable`, `mod.disable` |
| `track.id` | texto (id del video en YouTube) | eventos de canción |
| `track.title`, `track.artist` | texto | eventos de canción |
| `track.duration` | segundos | eventos de canción (vacío en transmisiones en vivo) |
| `track.position` | segundos | eventos de canción (en qué punto de la canción ocurrió) |
| `track.startReason` | `auto`, `next`, `previous`, `selected`, `open` (primera canción al abrir una playlist) | `track.start` |
| `track.pauseDuration` | segundos | `track.resume` |
| `playlist.id` | texto | cuando hay una playlist guardada o en comprobación |
| `playlist.type` | `playlist`, `album` | con `playlist.id` |
| `playlist.title`, `playlist.author` | texto | con `playlist.id` |
| `playlist.lastCheck` | fecha | con `playlist.id`, una vez que Google la confirmó |
| `playlist.isAvailable`, `playlist.isPlayable` | booleano | con `playlist.id`, una vez comprobada en la sesión |
| `buffering.duration` | segundos | `buffering.end` |
| `ad.duration` | segundos | `ad.end` |
| `connection.offlineDuration` | segundos | `connection.restored` |
| `player.webViewVersion` | texto | una vez iniciado el reproductor |
| `player.ytMusicVersion` | texto (versión de la página de YouTube Music) | una vez revisada la página |
| `player.restartAttempt` | número | `player.restart` |
| `audioDevice.name` | texto (salida de audio predeterminada de Windows) | todas las líneas |
| `account.isSignedIn` | booleano | todas las líneas, una vez que se sabe |
| `account.lastCheck` | fecha | una vez que Google confirmó la sesión |
| `game.version` | texto | todas las líneas |
| `game.scene` | texto (escena de Unity: `MainMenu`, `LoadingScreen`, el mapa del club...) | todas las líneas |
| `log.folder` | texto | todas las líneas |

## Eventos

| Evento | Cuándo |
|---|---|
| `track.start` | Empieza una canción: una nueva, o la misma que vuelve al inicio por Anterior o por elegirla otra vez |
| `track.pause`, `track.resume` | Pausas o reanudas (no se registran las pausas que YouTube hace y deshace por su cuenta) |
| `track.select` | Eliges una canción de la lista; se escribe cuando empieza, con el título y artista del reproductor y la hora del clic (se registra cada clic) |
| `playback.next`, `playback.previous`, `playback.shuffle` | Los botones del reproductor |
| `buffering.start`, `buffering.end` | Una espera por la canción de más de 1,5 s |
| `ad.start`, `ad.end` | Un anuncio |
| `playlist.open` | Se abre la playlist (cada vez, también si es la misma) |
| `playlist.refresh` | Actualizar, en Opciones, renueva la lista de canciones de la playlist que está sonando |
| `playlist.unavailable`, `playlist.unplayable` | Ya no existe o es privada; ninguna de sus canciones se puede reproducir |
| `connection.lost`, `connection.restored` | Sin internet: el club pasa a la música del juego; y la vuelta |
| `audioDevice.lost`, `audioDevice.change` | Desaparece la salida de audio predeterminada de Windows (la canción espera); se usa una nueva |
| `player.restart` | El navegador oculto se cerró inesperadamente y se vuelve a abrir |
| `player.cookieConsentBlocked` | YouTube pide aceptar cookies y no se pudo responder |
| `account.signIn`, `account.signOut` | Inicio y cierre de sesión |
| `mod.enable`, `mod.disable` | Se activa o desactiva el mod (por ti o por sí solo, ver `mod.statusReason`) |
| `log.enable`, `log.folderChange` | Se activa este registro o se cambia su carpeta |
| `game.quit` | Se cierra el juego |
