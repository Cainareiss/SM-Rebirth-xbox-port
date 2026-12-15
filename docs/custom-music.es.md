# Música personalizada (packs MSU-1)

[English](custom-music.md) · **Español**

Cualquier pieza de la música del juego se puede sustituir por una pista propia: una **pista MSU-1** (`.pcm`), como las
que traen los packs de música MSU-1 para Super Metroid, o un **archivo WAV** (`.wav`). El juego reproduce tu pista en
lugar de la suya, desde un pack de música instalado como mod.

## Instalar un pack MSU-1

Un pack MSU-1 hecho para Super Metroid se instala tal como está. En la página **MODS** de la pantalla de título elige
**IMPORT**, y después:

- el **zip** del pack (si es un `.7z` o un `.rar`, vuelve a comprimirlo como zip); o
- **una pista cualquiera** (`.pcm`) de la carpeta del pack descomprimido, que trae el resto de la carpeta. En Android elige
  el zip: el sistema solo da al juego un archivo.

El juego lee el número de cada pista al final de su nombre (`supermetroid_msu1-11.pcm`, `sm-11.pcm`, `11.pcm`) y la
reproduce donde lo hace el parche MSU-1 del original:

| Pista | Pieza | Pista | Pieza |
| --- | --- | --- | --- |
| 1 | Fanfarria de Samus | 16 | Maridia oeste |
| 2 | Fanfarria de objeto | 17 | Tourian |
| 3 | Salas de objetos, ascensores | 18 | Mother Brain |
| 4 | Título, apertura | 19 | Ridley, Draygon, Torizos |
| 5 | Pantalla de título | 20 | Huida |
| 6 | Llegada a Crateria | 21 | Un Torizo despierta |
| 7 | Brinstar azul, al llegar | 22 | Kraid, Phantoon, Crocomire |
| 8 | Crateria inferior | 23 | Antes de un jefe |
| 9 | Estatuas de Tourian | 24 | Spore Spawn, Botwoon |
| 10 | Tema de Samus | 25 | Estación Ceres |
| 11 | Brinstar verde | 26 | Nave hundida, sin energía |
| 12 | Brinstar rojo | 27 | Nave hundida, con energía |
| 13 | Norfair superior | 28 | Introducción |
| 14 | Norfair inferior | 29 | Muerte de Samus |
| 15 | Maridia este | 30 | Créditos |

Una pieza cuya pista falta en el pack conserva la música del propio juego.

## Crear un pack de música

Un pack de música es un [mod](mods.es.md): un zip con un `mod.json` en la raíz y tus pistas en su carpeta `music`, con el
nombre de las piezas que sustituyen.

```
mi-musica.zip
├── mod.json
└── music/
    ├── crateria_arrival.pcm
    ├── item_fanfare.pcm
    └── samus_theme_upper_crateria/
        └── samus_theme.pcm
```

`mod.json` da el id, el nombre, la versión y las versiones del juego del pack (consulta
[Crear mods](modding.es.md#el-manifiesto)). Instálalo en la página **MODS** de la pantalla de título con **IMPORT**, o
publícalo en la carpeta `Mods` de un repositorio para **BROWSE** ([Crear mods](modding.es.md#publicarlo-en-un-repositorio)). Se guarda en los datos propios del
juego, así que las actualizaciones lo dejan como está; desinstálalo y vuelve a sonar la música del propio juego.

## Nombres

Pon a cada pista exactamente el mismo nombre que la pieza que sustituye, con su propia extensión: para sustituir
`crateria_arrival`, pon `music/crateria_arrival.pcm` (o `music/crateria_arrival.wav`).

- Una pieza puede tener un `.pcm` o un `.wav`, nunca los dos: el juego se niega a reproducir una pieza que tenga ambos.
- Una versión del tema de Samus está en una carpeta propia: para sustituirla, usa
  `music/samus_theme_upper_crateria/samus_theme.pcm`.

### Las piezas

- `baby_metroid_theme`
- `blue_brinstar_arrival`
- `boss_room_tension`
- `ceres_explosion`
- `ceres_explosion_with_samus_aboard`
- `ceres_flight`
- `ceres_station`
- `crateria_arrival`
- `crateria_arrival_zebes_awake`
- `credits`
- `east_maridia`
- `elevator`
- `escape`
- `galaxy_at_peace`
- `green_brinstar`
- `introduction`
- `item_fanfare`
- `kraid_and_phantoon_battle`
- `last_metroid_in_captivity`
- `lower_crateria`
- `lower_norfair`
- `mini_boss_battle`
- `mother_brain_battle`
- `red_brinstar`
- `ridley_and_draygon_battle`
- `samus_death`
- `samus_fanfare`
- `samus_theme`
- `samus_theme_upper_crateria/samus_theme`
- `silent_song`
- `statue_hall`
- `title_opening`
- `title_screen`
- `torizo_awakening`
- `tourian`
- `tourian_statues`
- `upper_norfair`
- `west_maridia`
- `wrecked_ship_powered_down`
- `wrecked_ship_powered_up`
- `zebes_explosion`

## Bucles

El juego decide qué piezas se repiten en bucle, como en el original; tu archivo no lo decide.

- **Pista MSU-1:** una pieza que se repite vuelve al punto de bucle que indica la cabecera de la pista. Una pieza que
  suena una sola vez lo ignora.
- **Archivo WAV:** una pieza que se repite vuelve a la marca de bucle del archivo, o a su inicio si no tiene ninguna.

## Formatos

- **`.pcm`:** una pista MSU-1 estándar: `MSU1`, el punto de bucle como número de muestra de 32 bits en little-endian, y
  después muestras estéreo de 16 bits a 44.100 Hz. El punto de bucle debe estar antes del final de la pista.
- **`.wav`:** WAV PCM de 8 o 16 bits.
