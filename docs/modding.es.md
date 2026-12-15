# Crear mods

[English](modding.md) · **Español**

Un mod es una carpeta de archivos que el juego coloca sobre sus propios recursos. Puede cambiar las imágenes, la música,
los sonidos, los textos y los filtros del juego, y los valores de los que está hecha su jugabilidad. Esta guía es para
crear y publicar mods. Para buscarlos, instalarlos y activarlos, consulta [Mods](mods.es.md).

## Empieza por los recursos del juego

Los recursos del juego son todos los archivos que lee. Se crean a partir de tu ROM la primera vez que el juego arranca,
y se guardan en una carpeta llamada `assets`: junto al ejecutable del juego en Windows y Linux, y en la carpeta propia
del juego en el almacenamiento del dispositivo en Android. Son JSON, PNG y OGG sencillos, hechos para leerlos y
cambiarlos.

Un mod da archivos en las mismas rutas que los recursos. Para saber qué cambiar, busca en `assets` el archivo que lo
contiene. Los formatos de los archivos de datos se describen en [los formatos de los recursos](../godot/engine/content/asset-formats.md).

## Cómo se colocan los archivos de un mod sobre los del juego

- **Un archivo** (una imagen, un sonido, una pieza de música) se lee entero del primer mod que lo tiene.
- **Un archivo de datos** (`.json`) se lee valor por valor. Da solo los valores que cambias: cada valor viene del primer
  mod cuya copia del archivo lo da, y un valor que ningún mod da viene del propio juego. Un objeto se coloca clave por
  clave por profundo que esté, así que un mod cambia un valor dentro de él y deja el resto.
- **Una lista** (`[...]`) se toma entera del primer mod que la da. Donde un archivo da nombre a sus cosas, como
  `samus/samus.json` a sus `mediums` y un arma a sus `variants`, son un objeto, así que un mod cambia una por su nombre.
- **`null`** es un valor: un mod que da `null` para una clave da `null`, y no se pregunta por ella a los mods de debajo
  ni al juego.

Para cambiar cuánto salta Samus en el agua, por ejemplo, el `samus/samus.json` de un mod da solo ese valor:

```json
{ "mediums": { "water": { "jump_speed": 5.5 } } }
```

Un mod más arriba en la lista INSTALLED del jugador gana sobre los mods de debajo.

### Imágenes

El juego pide una imagen por su nombre, una ruta como `samus/body/running_aim_diagonal_down_left_pose_run_0.png`. Los
recursos guardan cada imagen una vez, en `pictures/<xx>/<id>.png`, y `pictures.json` enumera cada nombre con el id del
archivo que la muestra, cómo se gira a partir de él (`turn`: 1 volteada de izquierda a derecha, 2 boca abajo, 4 con los
ejes cambiados) y su tamaño en píxeles del juego. Un mod cambia imágenes de una de dos maneras:

- **Por nombre:** un PNG en la ruta del nombre de una imagen se muestra para ese nombre, tal cual.
- **Por lo que muestra:** el `pictures.json` de un mod da los nombres que cambia, colocado sobre el del juego como los
  valores de cualquier archivo de datos, y los archivos guardados que nombra, en `pictures/<xx>/<id>.png` dentro del mod.
  Un nombre al que el mod da un `id` nuevo muestra el archivo del mod, girado como dice su `turn`. Así un solo dibujo
  sirve para todos los nombres que lo muestran, entre ellos sus reflejos y giros.

## La carpeta de un mod

```
mi-mod/
├── mod.json
├── samus/
│   └── samus.json
├── previews/
│   ├── 1.png
│   └── 2.png
└── options/
    └── floaty/
        └── samus/
            └── samus.json
```

- `mod.json`: el manifiesto del mod, más abajo. Un mod publicado en un repositorio no tiene uno propio: lo describe el
  `mods.json` del repositorio.
- Todo lo demás va en la ruta de un recurso, salvo las vistas previas, que van donde el manifiesto las nombra, y
  `options/`, que lleva los archivos de cada opción.

## El manifiesto

```json
{
  "id": "mi-mod",
  "name": "Mi mod",
  "version": "1.0.0",
  "author": "Yo",
  "description": "Samus salta más alto en el agua, y flota como en la luna si quieres.",
  "game_versions": "[1.5.0, 1.6.0)",
  "source": "yo/mis-mods",
  "tags": ["physics", "water"],
  "previews": ["previews/1.png", "previews/2.png"],
  "options": [
    { "id": "floaty", "name": "Floaty", "description": "Samus cae más despacio.", "on": false }
  ]
}
```

| Clave | | Qué es |
| --- | --- | --- |
| `id` | obligatoria | Por lo que se conoce el mod: letras minúsculas, cifras, `-` y `_`, empezando por una letra o una cifra. Un mod instalado con un id ya instalado ocupa su lugar. |
| `name` | obligatoria | Su nombre, como lo muestra la página MODS. |
| `version` | obligatoria | Su versión, escrita como la escribe NuGet: `1.0.0`, `1.2.0-test.1`. |
| `author` | | Quién lo hizo. |
| `description` | | Lo que hace. |
| `game_versions` | obligatoria | Las [versiones del juego](#versiones-del-juego) para las que está hecho. |
| `source` | | El repositorio de GitHub, `propietario/repositorio`, cuya carpeta `Mods` lo lleva, para que **UPDATE** encuentre allí versiones más nuevas. El juego la escribe para un mod instalado desde un repositorio. |
| `tags` | | Palabras por las que se encuentra. |
| `previews` | | Sus imágenes de vista previa. |
| `options` | | Sus [opciones](#opciones). |

## Descripciones, etiquetas y vistas previas

- **Descripción.** Los **DETAILS** de un mod muestran su descripción entera, tras su versión, su autor y sus
  etiquetas, una página cada vez.
- **Etiquetas.** Los **DETAILS** de un mod enumeran sus etiquetas, **SEARCH** encuentra un mod por ellas, y **TAG** en
  SEARCH encuentra los mods con una de ellas. Da cada etiqueta una vez; las mayúsculas no cuentan.
- **Vistas previas.** Imágenes PNG del mod, por sus rutas en él, que **PREVIEWS** muestra una a una sobre toda la
  pantalla, en el orden dado. Una vista previa mide como mucho la pantalla del juego, 256 por 224 píxeles, y se muestra
  tal cual o ampliada el mayor número entero de veces que cabe: una imagen de 128 por 112 se muestra al doble. Una captura
  del juego a su propio tamaño mide 256 por 224. Una vista previa mayor que la pantalla se rechaza, no se reduce. En
  BROWSE las vistas previas de un mod se descargan al elegir **PREVIEWS**, así que el jugador las ve antes de instalarlo.

## Opciones

Las opciones son partes de un mod que el jugador activa y desactiva por separado, en la página del mod. Los archivos de
cada opción van en la carpeta del mod `options/<id>/`, ordenados como los archivos propios del mod, y se colocan sobre
el juego solo mientras el mod y la opción están activados.

```json
"options": [
  { "id": "heavy", "name": "Heavy", "description": "Samus cae con más fuerza.", "on": false },
  { "id": "floaty", "name": "Floaty", "description": "Samus salta más alto.", "on": true }
]
```

- **id**: letras minúsculas, cifras, `-` y `_`, empezando por una letra o una cifra; da nombre a la carpeta de la opción.
- **name**, **description** (opcional): como las muestra la página del mod. La descripción se muestra mientras el cursor
  está sobre la opción, en dos líneas como mucho.
- **on**: si la opción está activada cuando se instala el mod, hasta que el jugador la cambie.

Cada opción que el mod enumera tiene su carpeta, y `options/` no lleva nada más. Las opciones activadas se colocan
sobre los archivos propios del mod, y una opción más arriba en la lista sobre las de debajo cuando las dos dan un valor.
Lo que el jugador eligió se guarda cuando el mod se actualiza, para las opciones que sigue teniendo.

## TAS SYNC

Con **TAS SYNC** activado, el juego se ciñe al original fotograma a fotograma, y todo lo que pueda cambiar el juego queda
apartado. Los archivos propios de un mod, y cada una de sus opciones, se juzgan por separado. Una parte es solo de
aspecto o de sonido, y sigue activa con TAS SYNC, cuando todos sus archivos son de estos tipos:

- imágenes (`.png`);
- sonidos y música (`.ogg`), y pistas de música (`.pcm`, `.wav`);
- la lista de capas de un sonido (`.layers.json`);
- idiomas (`languages/`);
- filtros (`filters/`);
- los colores de Samus (`samus/colours.json`);
- los nombres de las imágenes (`pictures.json`).

Un mod con cualquier otra parte muestra CHANGES PLAY entre sus detalles. Para que los jugadores conserven el aspecto de
un mod con TAS SYNC, pon lo que cambia el juego en una opción.

## Versiones del juego

`game_versions` es un rango de versiones como lo escribe NuGet:

| Rango | Versiones del juego |
| --- | --- |
| `1.5.0` | la 1.5.0 y todas las posteriores |
| `[1.5.0, 2.0.0)` | desde la 1.5.0 hasta la 2.0.0, sin incluirla |
| `[1.5.0, 2.0.0]` | desde la 1.5.0 hasta la 2.0.0 |
| `(, 2.0.0]` | hasta la 2.0.0 |
| `[1.5.0]` | solo la 1.5.0 |

Un corchete incluye su extremo, y un paréntesis lo deja fuera. Una versión de prueba va antes que su lanzamiento, así que
`1.5.0-test.3` va antes que `1.5.0`: escribe `1.5.0-test` para incluir también las versiones de prueba de la 1.5.0. Un
juego que hayas compilado tú no tiene versión, y acepta cualquier mod.

## Probarlo

Comprime la carpeta del mod en un zip, con `mod.json` en la raíz del zip o en la raíz de su única carpeta, e
impórtalo con **IMPORT** en la página MODS. Vuelve a importarlo tras un cambio: un mod del mismo id ocupa el lugar del
instalado, y conserva su lugar en el orden, si está activado y cómo están sus opciones. Si no se puede instalar, la
página dice por qué, y lo instalado sigue como estaba.

## Publicarlo en un repositorio

Cualquier repositorio de GitHub lleva sus mods como el propio del juego, en una carpeta `Mods` en su raíz. Los jugadores
lo añaden en **REPOSITORIES** de BROWSE como `propietario/repositorio`.

```
Mods/
├── mods.json
└── mi-mod/
    ├── 1.0.0/
    │   ├── samus/
    │   │   └── samus.json
    │   └── previews/
    │       └── 1.png
    └── 1.1.0/
        └── ...
```

`Mods/mods.json`, el manifiesto de versiones del repositorio, nombra cada mod por su id, con cada versión suya y las
versiones del juego para las que está hecha. Los archivos de una versión están en `Mods/<id>/<versión>/`.

```json
{
  "mods": {
    "mi-mod": {
      "name": "Mi mod",
      "author": "Yo",
      "description": "Samus salta más alto en el agua.",
      "versions": {
        "1.0.0": "[1.5.0, 1.6.0)",
        "1.1.0": "1.6.0"
      },
      "tags": ["physics", "water"],
      "previews": ["previews/1.png"],
      "options": []
    }
  }
}
```

Las claves son las del manifiesto, salvo `versions`, que ocupa el lugar de `version` y `game_versions`. Las `previews`
son rutas en la carpeta de cada versión. El juego escribe el `mod.json` de un mod instalado a partir de esta entrada,
con `source` el repositorio.

El juego lee el repositorio en su commit más reciente, y comprueba cada archivo que descarga con el hash que GitHub da de
él. La carpeta de una versión no lleva `mod.json`, ni submódulos, ni archivos guardados con Git LFS. **BROWSE** ofrece
cada mod en su versión más reciente hecha para el juego del jugador, y **UPDATE** instala una más nueva.

## Compartirlo como archivo

Para compartir un mod como archivo, comprime su carpeta como para [probarlo](#probarlo). Dale un `source` para que
**UPDATE** encuentre versiones más nuevas en tu repositorio.

## Tipos de mods

- [Música personalizada (packs MSU-1)](custom-music.es.md)
- [Filtros de shaders de RetroArch](retroarch-shaders.es.md)
- [Conjuntos de sprites de Samus](samus-sprites.es.md): usa **IMPORT** con una hoja de SpriteSomething, que el juego
  convierte en un mod, o haz tú mismo un mod con sus imágenes y colores.
- Idiomas: un archivo en `languages/`, con el nombre del idioma, que tenga todos los nombres del archivo en inglés,
  entre ellos `language`, el nombre propio del idioma, y `language_flag`, la bandera de su país en Unicode (`"🇧🇷"`),
  que la opción LANGUAGE muestra a su lado.
- Física: el `samus/samus.json` de un mod da los valores del movimiento de Samus que cambia, y activa, en sus `rules`,
  cualquiera de las reglas que el juego tiene y el original no: `landing_holds_still`, `respin`, `quick_morph`,
  `backflip` y el resto de la lista del juego.
- Armas: el `samus/weapons/<arma>.json` de un mod da los valores de un arma que cambia, entre ellos sus esperas entre
  disparos. Las formas de un arma con cada conjunto de equipo, sus `variants`, se nombran por sus rayos (`wave_ice`,
  `spazer_plasma`, `hyper`), así que un mod cambia una por su nombre.
- El aleatorizador: el `randomizer/randomizer.json` de un mod enciende la página de las funciones del aleatorizador tras
  la dificultad, y da con qué se aleatorizan las partidas nuevas: con qué funciones empieza la página (`items`, `areas`, `map`)
  y en qué dificultad (`difficulty`: `easy`, `medium` o `hard`), las áreas cuyas puertas quedan como están
  (`kept_areas`), con qué cuenta cada una de las tres dificultades (`difficulties`, con las tres: las técnicas y las
  estrategias con nombre, `techniques` y `notables`, la pista más corta en que cargar el Speed Booster, `runway`, en una sala
  caliente, `heated_runway`, y para rodar después a toda velocidad, `ball_runway`, cuántas actualizaciones de la carga de un
  shinespark le perdona al jugador, `charge_spared`, cuántas veces la energía que el calor, la lava y el ácido quitan a quien
  no pierde tiempo se cuenta, `energy_share`, lo bueno que se cuenta que es el jugador en el combate con cada jefe, de 0 a 1,
  `phantoon`, `draygon`, `ridley`, `botwoon` y `mother_brain`, y cuántas veces los tiempos de
  Map Rando da un mundo de MAP para escapar, `escape_timer_multiplier`), las capacidades con que empieza
  el jugador (`starting`), cuántos pares de puertas de cada color se reparten en un mundo de MAP (`doors`: `red`, `green`, `yellow`), cómo se colocan los objetos (`placement`, cada objeto por su
  archivo de datos: cuántas veces su parte justa se colocan en cada paso los que aún no se han colocado, `rate`; cuáles
  tienden a salir pronto, `early`, y tarde, `late`, y cuál sale el último, `last`; cuáles llenan un lugar que no abre nada,
  `fillers`, y de cuáles se coloca uno en cuanto hay sitio, `early_fillers`; dos que salen en ese orden, `in_order`, y dos
  que se cambian el puesto al azar, `traded`; y la parte de la munición encontrada con la que cuenta la lógica,
  `ammunition_counted`), y cuántas disposiciones y segundos de procesador puede tomar (`attempts`, `seconds`). Su
  lógica es el `randomizer/logic.json` a su lado, los mapas de los que saca MAP, `randomizer/maps.json` (cada mapa: el
  lugar de cada sala, `places`, como su sala y `área|columna|fila`, y adónde lleva cada salida que lleva a alguna
  parte, `leads`, cada una como `sala|salida`, una sala nombrada por la ruta de su escena dentro de `res://game/rooms/`
  sin `.tscn`, como `crateria/landing_site`; una salida que no nombra no lleva a ninguna parte y se tapia; junto a los mapas, `shapes`, las celdas que una sala ocupa en ellos cuando no son las suyas, en filas de `#` y `.` separadas por `/`), y los
  tiempos de la huida con que se cronometra un mundo de MAP, `randomizer/escape.json` (dónde empieza, `start`, y acaba,
  `ship`, cada uno una `room`, nombrada como los mapas nombran las salas, y una `exit`, y los `ways` de cada sala de una salida a otra, `from` y `to`, en `seconds`,
  la parte que el multiplicador no escala, `unscaled`, y las condiciones de Map Rando con que vale, `requires`). El mod
  Randomizer del propio proyecto es uno.

## Ejemplos

La carpeta [`Mods`](../Mods) del repositorio propio del juego lleva tres:

- **Example** cambia un texto: el PLAY del título pasa a ser START.
- **Super Metroid Redux** está hecho de opciones, su **Physics**, su **Heavy Physics** (colocada sobre la física cuando
  las dos están activadas), su **Weapon Cooldown** y su **One-Shot Doors**, cada una una carpeta de archivos de datos
  que dan solo los valores que Redux cambia. One-Shot Doors da como 1 la `health` de cada tapa de puerta roja
  (`objects/door_cap_red_<lado>.json`), así que un misil la abre.
- **Randomizer** aleatoriza una partida nueva, desde la versión 2.0.0 del juego: su carpeta `randomizer` da la lógica,
  los mapas y los ajustes de la página, sus tres dificultades entre ellos.
