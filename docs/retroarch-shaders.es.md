# Filtros de shaders de RetroArch

[English](retroarch-shaders.md) · **Español**

Rebirth puede dibujar su imagen a través de los presets de shaders de RetroArch: pantallas CRT, scanlines, LCD de
portátiles, suavizado xBR y el resto. El juego no incluye ninguno. Los obtienes de RetroArch y los instalas como un
[mod](mods.es.md). Esta guía es para Rebirth 1.5.0 y posteriores.

## 1. Consigue los shaders

Descarga los paquetes de shaders de RetroArch. Son los mismos archivos que descarga el Online Updater de RetroArch:

- **Shaders Slang** (el formato actual de RetroArch; la colección más grande):
  [shaders_slang.zip](https://buildbot.libretro.com/assets/frontend/shaders_slang.zip)
- **Shaders GLSL** (el formato antiguo):
  [shaders_glsl.zip](https://buildbot.libretro.com/assets/frontend/shaders_glsl.zip)

Los mismos shaders están en GitHub, en [libretro/slang-shaders](https://github.com/libretro/slang-shaders) y
[libretro/glsl-shaders](https://github.com/libretro/glsl-shaders). Si tienes RetroArch instalado, su carpeta `shaders`
ya contiene `shaders_slang` y `shaders_glsl`, y puedes copiar esas.

## 2. Convierte el paquete en un mod

Un paquete de shaders es un [mod](mods.es.md) cuyos archivos están en su carpeta `filters`. Descomprime cada paquete en
una carpeta propia dentro de ella, conservando todas sus subcarpetas. Los presets encuentran sus shaders e imágenes por
rutas relativas a sí mismos, así que un preset sacado de su paquete no se carga:

```
mis-shaders/
├── mod.json
└── filters/
    ├── shaders_slang/
    │   ├── crt/
    │   │   ├── crt-royale.slangp
    │   │   └── ...
    │   ├── handheld/
    │   ├── include/
    │   └── ...
    └── shaders_glsl/
        ├── crt/
        └── ...
```

Junto a `filters`, escribe el manifiesto del mod, `mod.json`:

```json
{
  "id": "retroarch-shaders",
  "name": "RetroArch Shaders",
  "version": "1.0.0",
  "description": "Los paquetes de shaders slang y GLSL de RetroArch, como filtros.",
  "game_versions": "1.5.0",
  "tags": ["filters", "shaders"]
}
```

`id`, `name`, `version` y `game_versions` son obligatorios; el resto no. `"1.5.0"` se instala en la 1.5.0 y en todas las
versiones posteriores. Las claves se describen en [Crear mods](modding.es.md#el-manifiesto).

Puedes instalar un paquete o los dos, en un mod o en dos. Con los dos, las carpetas con el mismo nombre (`crt`, por
ejemplo) aparecen dos veces en el menú, primero la de GLSL. Dos mods no deben tener un paquete en la misma ruta: donde lo
tienen, cada archivo se lee del mod más alto, y los paquetes se mezclan.

### Cada paquete como una opción

Para activar y desactivar los paquetes por separado en un solo mod, haz de cada uno una
[opción](modding.es.md#opciones). Sus archivos van en la carpeta `options/<id>/` del mod, organizados como los del propio
mod:

```
mis-shaders/
├── mod.json
└── options/
    ├── slang/
    │   └── filters/
    │       └── shaders_slang/
    │           └── ...
    └── glsl/
        └── filters/
            └── shaders_glsl/
                └── ...
```

```json
"options": [
  { "id": "slang", "name": "Slang", "description": "Los shaders slang de RetroArch.", "on": true },
  { "id": "glsl", "name": "GLSL", "description": "Los shaders GLSL de RetroArch.", "on": true }
]
```

Cada opción que el manifiesto lista necesita su carpeta, y `options/` no contiene nada más.

## 3. Instálalo

Comprime la carpeta del mod en un zip, con `mod.json` en la raíz del zip o en la raíz de su única carpeta. En la pantalla
de título, elige **MODS**, luego **IMPORT**, y elige el zip. Funciona en todas las plataformas, Android incluido, y las
actualizaciones del juego lo dejan como está. Para compartirlo, publícalo en la carpeta `Mods` de un repositorio para
**BROWSE** ([Crear mods](modding.es.md#publicarlo-en-un-repositorio)).

En la página del mod, en **INSTALLED**, **ENABLED** activa y desactiva todo el mod, y cada opción su propio paquete.
Mientras el mod o la opción están desactivados, sus presets no aparecen en el menú.

Un filtro es solo aspecto, así que un mod de shaders sigue activo con **TAS SYNC** activado, y sus detalles no dicen
CHANGES PLAY.

## 4. Elige un preset

Abre **Options → GRAPHICS → FILTER**:

- **FOLDER** recorre todas las carpetas que contienen presets, mostradas por su propio nombre (`CRT`, `HANDHELD`, ...).
  `FILTERS`, la propia carpeta de filtros, va primero, para los presets puestos directamente en ella. Muestra `NONE`
  mientras ningún mod da un preset.
- **PRESET** recorre los presets de esa carpeta. `OFF` va antes del primero y desactiva el filtro.
- **STATUS** muestra `ON` cuando la imagen se dibuja a través del preset, `OFF` sin ninguno, y `CAN'T USE` cuando el
  preset no se puede dibujar, o cuando el mod que lo dio está desactivado o desinstalado. El motivo se escribe en el
  registro del juego (`logs/godot.log`).

El filtro cubre toda la imagen, incluidos el HUD y los menús. El juego recuerda la elección como cualquier otra opción.

## Presets probados

Estos se instalaron de los paquetes de arriba y se comprobaron en el juego el 2026-12-07:

| Paquete | Presets |
| --- | --- |
| Slang | `crt/crt-royale`, `crt/crt-guest-advanced`, `crt/zfast-crt`, `edge-smoothing/xbrz/xbrz-freescale`, `ntsc/ntsc-adaptive`, `handheld/lcd-grid-v2` |
| GLSL | `crt/crt-geom`, `crt/crt-easymode`, `xbr/xbr-lv2`, `scanlines/scanline` |

La mayoría de los demás presets también se cargan. Algunos necesitan funciones que el renderizador de Godot no tiene, y
esos muestran `CAN'T USE`. Si un preset se carga pero se ve distinto que en RetroArch, repórtalo en
[GitHub Issues](https://github.com/MrJackSpade/SuperMetroidDecomp/issues) e indica la ruta del preset dentro del
paquete.
