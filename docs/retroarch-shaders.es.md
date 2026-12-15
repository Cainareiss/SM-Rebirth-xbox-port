# Filtros de shaders de RetroArch

[English](retroarch-shaders.md) · **Español**

Rebirth puede dibujar su imagen a través de los presets de shaders de RetroArch: pantallas CRT, scanlines, LCD de
portátiles, suavizado xBR y el resto. El juego no incluye ninguno. Los descargas de RetroArch e importas el zip tal
cual: el juego lo convierte en un [mod](mods.es.md). Importar el zip de un paquete tal cual requiere Rebirth 1.5.4 o
posterior.

## 1. Consigue los shaders

Descarga los paquetes de shaders de RetroArch. Son los mismos archivos que descarga el Online Updater de RetroArch:

- **Shaders Slang** (el formato actual de RetroArch; la colección más grande):
  [shaders_slang.zip](https://buildbot.libretro.com/assets/frontend/shaders_slang.zip)
- **Shaders GLSL** (el formato antiguo):
  [shaders_glsl.zip](https://buildbot.libretro.com/assets/frontend/shaders_glsl.zip)

Los mismos shaders están en GitHub, en [libretro/slang-shaders](https://github.com/libretro/slang-shaders) y
[libretro/glsl-shaders](https://github.com/libretro/glsl-shaders). Si tienes RetroArch instalado, su carpeta `shaders`
ya contiene `shaders_slang` y `shaders_glsl`; un zip de cualquiera de las dos, o de toda la carpeta `shaders`, también
sirve.

## 2. Impórtalo

En la pantalla de título, elige **MODS**, luego **IMPORT**, y elige el zip que descargaste. No lo descomprimas. El
juego instala el paquete como un mod propio, con el nombre del paquete (`shaders_slang`, `shaders_glsl`). Funciona en
todas las plataformas, Android incluido, y las actualizaciones del juego lo dejan como está.

- Importa un paquete o los dos; cada uno es su propio mod. Con los dos, un preset que está en ambos
  paquetes aparece dos veces en la lista, primero el de GLSL.
- Importar un paquete otra vez, una descarga más nueva por ejemplo, reemplaza al instalado.
- En la página del mod, en **INSTALLED**, **ENABLED** lo activa y lo desactiva. Mientras está desactivado, sus presets
  no aparecen en el menú.
- Un filtro es solo aspecto, así que un paquete de shaders sigue activo con **TAS SYNC** activado.

Un solo shader también sirve: importa con **IMPORT** un archivo `.slang` o `.glsl` por sí solo. El juego lo instala
como un mod con el nombre del archivo, con un preset de una pasada que lo dibuja, como hace RetroArch con un shader
cargado por sí solo. Aparece en la lista con su nombre, antes de los presets de los paquetes. Un preset (`.slangp`, `.glslp`) no se puede
importar solo, porque necesita los archivos de shader que nombra: importa el zip de su paquete.

## 3. Elige un preset

Abre **Options → GRAPHICS → FILTER**:

- Se muestran todos los presets que dan los mods, en el orden de sus carpetas. Cuando dos presets tienen el mismo
  nombre, cada uno muestra delante el de su carpeta (`crt/crt-geom`). La lista muestra `NONE` mientras ningún mod da un
  preset.
- **SEARCH**, arriba del todo, reduce la lista según escribes a los presets que tienen esas letras en su nombre o en el
  de sus carpetas: `crt`, por ejemplo. Intro conserva la búsqueda; Escape, o cancelar en un mando, recupera la anterior.
- Elige un preset para dibujar la imagen a través de él; `ON` aparece tras su nombre. Elígelo otra vez para desactivar el
  filtro.
- `CAN'T USE` aparece en lugar de `ON` cuando el preset no se puede dibujar. El motivo se escribe en el registro del
  juego (`logs/godot.log`).

Antes de la versión 2.0.0, la página tiene en su lugar tres filas: **FOLDER** y **PRESET** eligen un preset, y `OFF`,
antes del primero de una carpeta, desactiva el filtro; **STATUS** indica si la imagen se dibuja a través de él.

El filtro cubre toda la imagen, incluidos el HUD y los menús. El juego recuerda la elección como cualquier otra opción.

## Un paquete en un mod propio

Para publicar un paquete en un repositorio para **BROWSE**, o para poner varios paquetes en un mod como opciones, haz
el mod tú mismo ([Crear mods](modding.es.md)): sus archivos están en su carpeta `filters`, cada paquete en una carpeta
propia con todas sus subcarpetas, porque los presets encuentran sus shaders e imágenes por rutas relativas a sí mismos.

```
mis-shaders/
├── mod.json
└── filters/
    └── shaders_slang/
        ├── crt/
        │   ├── crt-royale.slangp
        │   └── ...
        ├── include/
        └── ...
```

Solo el preset se busca a través de los mods. Sus shaders e imágenes se leen del mod que da el preset, así que cuando
dos mods dan un preset en la misma ruta, se dibuja el del mod más alto con sus propios shaders, y un mod no puede
cambiar un shader del paquete de otro mod.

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
