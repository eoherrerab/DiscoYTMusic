# Disco YT Music

[English](README.md) · **Español**

Un mod para **Disco Simulator** (Steam) que pone tu playlist o álbum de **YouTube Music** en tu club, como una
categoría de música más, **YT MUSIC**, junto a las del juego.

- Se maneja con el propio reproductor del juego: reproducir/pausar, siguiente, anterior, aleatorio, volumen y la
  lista de canciones.
- La música es sonido del juego: le aplican los volúmenes de Música y General del juego, y Discord la capta cuando
  transmites solo la ventana del juego.
- Inicia sesión con tu cuenta de YouTube Music para tus playlists privadas, o usa playlists públicas sin iniciar
  sesión.
- Se ve y se comporta como parte del juego: sus opciones son una pestaña nueva, **YT Music**, en las Opciones del
  juego, en sus 13 idiomas.
- Vuelve sola a la música del juego si se cae el internet, y regresa a YouTube Music cuando vuelve la conexión
  (salvo que mientras tanto hayas elegido otra categoría).
- Registro de actividad opcional (CSV) de todo lo que sonó.

## Requisitos

- **Disco Simulator 0.95** en Windows 10 u 11 (64 bits). Si una actualización del juego cambia algo de lo que el mod
  necesita, el mod se desactiva solo y lo avisa en el menú principal; el juego sigue funcionando como siempre.
- **Microsoft Edge WebView2 Runtime**: viene con Windows 11 y con Windows 10 actualizado. Si falta, la pestaña YT
  Music lo indica y su botón **Instalar** abre la página de descarga de Microsoft.
- Conexión a internet.
- Opcional: una cuenta de YouTube Music. Con **YouTube Music Premium** no hay anuncios; sin Premium, o sin iniciar
  sesión, YouTube Music pone sus anuncios como siempre.

## Instalación

Descarga la última versión desde la [página de versiones](https://github.com/eoherrerab/DiscoYTMusic/releases).
Hay dos archivos:

| Archivo | Para |
|---|---|
| `DiscoYTMusic-<versión>-with-BepInEx.zip` | Nunca has instalado mods en Disco Simulator. Incluye BepInEx 5, el cargador de mods. |
| `DiscoYTMusic-<versión>.zip` | Ya tienes BepInEx 5 (x64) en el juego. Solo el mod. |

1. En Steam, clic derecho en **Disco Simulator** > **Administrar** > **Ver archivos locales**. Se abre la carpeta del
   juego (la que tiene `Disco Simulator.exe`).
2. Descomprime todo el zip en esa carpeta, conservando sus carpetas.
3. Abre el juego. La primera vez tarda un poco más mientras BepInEx se prepara.

## Uso

1. En el juego, abre **Opciones** > **YT Music**.
2. Pega el enlace de una playlist o álbum de YouTube Music (o de YouTube) y pulsa **Guardar**. El mod comprueba el
   enlace y muestra su nombre.
3. Opcional: pulsa **Iniciar sesión** para usar tu cuenta. Se abre en una ventana la propia página de inicio de
   sesión de Google; el mod nunca lee tu contraseña y la sesión se guarda solo en tu computador.
4. En tu club, elige la categoría **YT MUSIC** en el reproductor de música.

No se pueden usar los mixes ("Mi mix", radios) ni canciones sueltas: no tienen fin o no son una lista. Las
transmisiones en vivo dentro de una playlist se saltan.

## Dónde se guarda cada cosa

| Qué | Dónde |
|---|---|
| Ajustes | `BepInEx/config/com.discosim.ytmusic.cfg` (la mayoría también en Opciones > YT Music) |
| Datos del navegador oculto (tu sesión) | `BepInEx/DiscoYTMusic/WebView2Profile`. **Cerrar sesión** los borra. |
| Registro de actividad (si está activo) | `%AppData%\DiscoYTMusic\Logs`, un archivo CSV por sesión de juego. Ver [el registro de actividad](docs/ACTIVITY_LOG.es.md). |
| Registro técnico | `BepInEx/LogOutput.log`, se reescribe cada vez que abres el juego |

## Avisos del antivirus

El mod abre un pequeño programa auxiliar, `DiscoYTMusicHost.exe`, que ejecuta YouTube Music en una ventana de
navegador oculta. No está firmado con un certificado de pago, así que algunos antivirus o Windows SmartScreen pueden
advertir sobre él. Todo el código fuente está en este repositorio, y puedes
[compilarlo tú mismo](docs/DEVELOPMENT.md).

## ¿Problemas?

Abre un [reporte](https://github.com/eoherrerab/DiscoYTMusic/issues/new/choose) y adjunta `BepInEx/LogOutput.log`
justo después del problema (se reescribe cada vez que se abre el juego).

## Limitaciones conocidas

- Con el juego abierto muchas horas seguidas, la memoria del navegador oculto crece unos 30 MB por hora (unos
  450 MB en 15 horas). Se libera toda al cerrar el juego.
- El mod depende de la página web de YouTube Music. Si YouTube la cambia, algo puede dejar de funcionar hasta que se
  actualice el mod; el mod revisa la página cada vez que abre una playlist y lo avisa en Opciones si falta algo.

## Desinstalación

Borra `BepInEx/plugins/DiscoYTMusic.dll` y la carpeta `BepInEx/DiscoYTMusic`. Si quieres, también
`BepInEx/config/com.discosim.ytmusic.cfg` y `%AppData%\DiscoYTMusic`.

Para quitar también BepInEx, borra de la carpeta del juego `winhttp.dll`, `doorstop_config.ini`,
`.doorstop_version`, `changelog.txt` y la carpeta `BepInEx`.

## Acerca de

Sin relación con Google, YouTube ni los desarrolladores de Disco Simulator. El mod reproduce la música con el propio
reproductor web de YouTube Music y con tu propia cuenta; no descarga música ni bloquea anuncios.

Publicado con la [licencia MIT](LICENSE). Componentes de terceros: ver [THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES.md).
Para saber cómo funciona por dentro y cómo compilarlo, ver [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) (en inglés).
