# Mods

[English](mods.md) · **Español**

Un mod cambia lo que el juego muestra, reproduce o usa: sus imágenes, su música, sus sonidos, sus textos, sus filtros o
los valores de los que está hecho su juego. Los mods se buscan, se instalan, se activan y desactivan, se ordenan, se
actualizan y se desinstalan en la página **MODS** de la pantalla de título. Se guardan en los datos propios del juego,
así que una actualización del juego, y los recursos creados de nuevo a partir de tu ROM, los dejan tal como están.

## La página MODS

En la pantalla de título, elige **MODS**. La página lee lo que ofrecen los repositorios al abrirse; en **INSTALLED**,
**BROWSE** y **SEARCH**, un mod instalado del que se ofrece una versión más nueva muestra una flecha hacia arriba (↑)
antes de su nombre.

- **INSTALLED** lista los mods que has instalado, de arriba abajo del orden, cada uno **ON** u **OFF**. Elige uno para
  ver su página:
  - **ENABLED** lo activa o lo desactiva.
  - Cada una de sus opciones, si tiene, con el nombre que le da el mod, activa o desactiva esa parte del mod por sí
    sola. Con el cursor sobre una opción, la página dice lo que hace.
  - **DETAILS** muestra sus detalles, una página cada vez: **MORE** pasa la página.
  - **PREVIEWS**, para un mod con vistas previas, las muestra sobre toda la pantalla. Confirma, toca, o pulsa o desliza
    a izquierda y derecha para la siguiente y la anterior; cancelar vuelve atrás.
  - **MOVE UP** y **MOVE DOWN** cambian su puesto en el orden. Un mod más arriba en la lista gana a los de debajo.
  - **UPDATE**, para un mod de un repositorio, instala la versión más reciente de allí hecha para tu juego, si es más
    nueva que la instalada.
  - **UNINSTALL** lo quita.
- **BROWSE** lista todos los mods que los repositorios ofrecen a tu juego: el repositorio propio del juego, siempre, y
  los que añadas. Elige uno para ver sus **DETAILS** y sus **PREVIEWS**, e instálalo con **INSTALL**,
  actualízalo a una versión más nueva con **UPDATE**, o quítalo con **UNINSTALL**.
- **SEARCH** busca mods entre ellos:
  - **SEARCH** pide palabras, y encuentra los mods cuyo nombre, autor, descripción o alguna etiqueta las contiene.
    Escríbelas y pulsa Intro; Escape, o cancelar en un mando, deja de pedirlas.
  - **TAG** encuentra los mods con una etiqueta; elígelo otra vez para la siguiente, y tras la última, **ALL**.
  - Hasta que des una de las dos, no lista ninguno. Elige un mod de los que encuentra como en BROWSE.
- **REPOSITORIES** lista los repositorios. **ADD REPOSITORY** pide un repositorio de GitHub, como
  `propietario/repositorio` (también sirve una dirección `https://github.com/...`); elige uno que añadiste para quitarlo
  con **REMOVE**. Los mods que instalaste de él se quedan.
- **IMPORT** abre el selector de archivos de tu sistema. Elige el archivo de un mod (`.zip`); el zip de un paquete de
  shaders de RetroArch tal como lo descargaste, o un solo shader (`.slang`, `.glsl`), que el juego instala como un mod
  propio
  ([Filtros de shaders de RetroArch](retroarch-shaders.es.md)); o una hoja de sprites de SpriteSomething (`.png`), que
  el juego convierte en un conjunto de sprites y instala como un mod propio
  ([Conjuntos de sprites de Samus](samus-sprites.es.md)); o un pack de música MSU-1, en su zip o eligiendo una de sus
  pistas (`.pcm`), que trae el resto de su carpeta ([Música personalizada](custom-music.es.md)).

Los **DETAILS** de un mod dan su versión y su autor, las versiones del juego para las que está hecho, el repositorio del
que viene, si cambia el juego, sus etiquetas, y lo que hace.

Un mod instalado con el mismo id que uno ya instalado ocupa su lugar, y conserva su puesto en el orden y si está
activado. Si un mod no se puede instalar, la página dice por qué, y lo que estaba instalado queda como estaba. No se
descarga nada a menos que lo pidas: un repositorio se lee cuando abres **BROWSE**.

## Cómo se ponen los mods sobre el juego

Cada archivo que el juego lee se busca en los mods activados, de arriba abajo de la lista, y después en los recursos
propios del juego.

- **Un archivo** (una imagen, un sonido, una pieza de música) se lee del primer mod que lo tiene.
- **Un archivo de datos** (`.json`) se lee valor por valor: cada valor viene del primer mod cuya copia del archivo lo da,
  y un valor que ningún mod da viene del propio juego. Un mod cambia solo los valores que nombra, por profundo que estén
  en el archivo. Un valor que un mod da como `null` es `null`: no se pregunta por él a los mods de debajo ni al juego.

Las opciones activadas de un mod se colocan sobre los archivos propios del mod, una opción más arriba en la lista del mod
sobre las de debajo.

## TAS SYNC

Con **TAS SYNC** activado, el juego se ciñe al original fotograma a fotograma. Un mod que pueda cambiar el juego queda
apartado entonces. Los archivos propios de un mod, y cada una de sus opciones, se juzgan por separado: una parte es solo
de aspecto o de sonido cuando todos sus archivos son de estos tipos, y solo esas partes siguen activas con TAS SYNC:

- imágenes (`.png`);
- sonidos y música (`.ogg`), y tus propias pistas de música (`.pcm`, `.wav`);
- la lista de capas de un sonido (`.layers.json`);
- idiomas (`languages/`);
- filtros (`filters/`);
- los colores de Samus (`samus/colours.json`), que da un conjunto de sprites;
- los nombres de las imágenes (`pictures.json`).

Los detalles de un mod dicen CHANGES PLAY de un mod con alguna parte que lleva cualquier otra cosa.

## Versiones del juego

Un mod dice para qué versiones del juego está hecho como NuGet escribe un rango de versiones:

| Rango | Versiones del juego |
| --- | --- |
| `1.5.0` | la 1.5.0 y todas las posteriores |
| `[1.5.0, 2.0.0)` | desde la 1.5.0, hasta la 2.0.0 sin incluirla |
| `[1.5.0, 2.0.0]` | desde la 1.5.0 hasta la 2.0.0 |
| `(, 2.0.0]` | hasta la 2.0.0 |
| `[1.5.0]` | solo la 1.5.0 |

Un corchete incluye su extremo, y un paréntesis lo deja fuera. Una versión de prueba va antes que su versión final, así
que `1.5.0-test.3` va antes que `1.5.0`: escribe `1.5.0-test` para incluir también las versiones de prueba de la 1.5.0.
**BROWSE** ofrece cada mod en su versión más reciente hecha para tu juego, e **IMPORT** instala solo un mod hecho para
él. Un juego que hayas compilado tú no tiene versión, y acepta cualquier mod.

## Crear mods

Cómo crear un mod, darle opciones, etiquetas y vistas previas, y publicarlo: [Crear mods](modding.es.md).
