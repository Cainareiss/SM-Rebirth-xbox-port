# Conjuntos de sprites de Samus

[English](samus-sprites.md) · **Español**

Un conjunto de sprites cambia el aspecto de Samus: su cuerpo en cada pose, con cada traje y cada brillo. Es un
[mod](mods.es.md), que se instala, se activa y desactiva y se desinstala en la página **MODS** de la pantalla de título.
Puedes importar una hoja de sprites hecha con SpriteSomething, y el juego crea el mod por ti, o puedes crear el mod tú
mismo.

## Importar una hoja de SpriteSomething

Las hojas hechas para el juego original con [SpriteSomething](https://github.com/Artheau/SpriteSomething/) se leen tal
cual. **IMPORT** toma la hoja como PNG. Si tienes un sprite en otro formato, ábrelo en SpriteSomething y guárdalo antes
como PNG.

1. En la pantalla de título, elige **MODS** y luego **IMPORT**.
2. Elige el `.png` de la hoja.
3. El juego corta la hoja en las imágenes de Samus y las instala como un mod con el nombre del archivo. Una hoja llamada
   `Dread Samus.png` se convierte en el mod **Dread Samus**, con el id `sprite-dread-samus`. Samus lo adopta al momento.

- Se usan los colores de la propia hoja: sus paletas dan los colores de sus trajes y brillos, tal como los mostraría el
  juego original con la hoja aplicada.
- La importación crea su cuerpo. Una imagen que la hoja no dibuja sigue siendo la del juego, igual que su cañón, el rayo
  de enganche, sus disparos y su muerte.
- En la página del mod en **INSTALLED**, **ENABLED** lo activa y desactiva. Mientras está desactivado, Samus es la del
  juego.
- Importar de nuevo una hoja con el mismo nombre de archivo sustituye al mod instalado, conservando su lugar en el orden
  y si está activado.
- Un conjunto de sprites es solo aspecto, así que sigue activado con **TAS SYNC** activado.
- El mod sirve para todas las versiones del juego. Sus imágenes se colorean a partir de los recursos creados con tu ROM.

## Crear un conjunto de sprites tú mismo

Un conjunto de sprites es un mod corriente ([Crear mods](modding.es.md)). Para publicarlo en un repositorio para
**BROWSE**, darle opciones (un segundo aspecto, por ejemplo) o dibujar imágenes para las que el formato de
SpriteSomething no tiene sitio, créalo a mano.

### Sus imágenes

El cuerpo de Samus son las imágenes con nombres `samus/body/...` del `pictures.json` de los recursos, una para cada pose
y cada fotograma de ella: `samus/body/running_aim_diagonal_down_left_pose_run_0.png`, por ejemplo. Cada una mide 72 por
72 píxeles del juego, con su centro en el centro de la imagen. Un mod cambia una dando un PNG en su nombre:

```
my-samus/
├── mod.json
└── samus/
    └── body/
        ├── running_aim_diagonal_down_left_pose_run_0.png
        ├── running_aim_diagonal_down_left_pose_run_1.png
        └── ...
```

Muchos de sus nombres muestran un mismo dibujo, tal cual o girado: una pose que se mantiene varios fotogramas, o mirando
a la izquierda y a la derecha. Para dibujar una imagen así una sola vez para todos los nombres que la muestran, da al mod
un `pictures.json` y el archivo guardado ([Imágenes](modding.es.md#imágenes)).

Una imagen puede dibujarse más grande que su tamaño en el juego: se muestra a ese tamaño, así que una imagen de 288 por
288 muestra cuatro veces más detalle.

### Sus colores

Sus imágenes se guardan con los colores del Power Suit (unas pocas, las del crystal flash, con los suyos). Cualquier otro
aspecto suyo, los trajes Varia y Gravity, el destello al recibir daño, el brillo del speed booster, el destello de un
disparo cargado y el resto, es un cambio de esos colores, enumerado en `samus/colours.json`. Dibuja con los colores que
usa la imagen del juego, y cada traje y brillo colorea tu imagen como colorea la del juego.

Para cambiar los colores mismos, da `samus/colours.json` en el mod con los valores que cambias. Sus `shades` enumeran
cada coloración por su nombre y, en cada una, para el lugar `samus/body`, cada color tal como se guardan sus imágenes y
el color en que se convierte, en seis dígitos hexadecimales:

```json
{ "shades": { "suit_varia_0": { "samus/body": { "5a5a00": "732100", "adad00": "f76b00", "efef00": "ffbd00" } } } }
```

Donde dos partes de una imagen tienen un mismo color pero deben colorearse por separado, la imagen tiene a su lado un
mapa de regiones, con su nombre y `.regions.png` en lugar de `.png`: grises del tamaño de la imagen, cada píxel tan lejos
del blanco como el número de su región (el blanco, 255, es la región 0; un gris de 250 es la región 5). Un color que
cambia solo en una región la nombra tras una barra: `"5a5a00/5": "732100"`. La importación escribe un mapa de regiones
para cada imagen que crea, numerando cada píxel por el color de la paleta de la hoja con que está dibujado, y da sus colores
tinta a tinta.

Las imágenes, `pictures.json` y `samus/colours.json` son todos solo aspecto: un conjunto de sprites hecho solo de ellos
sigue activado con **TAS SYNC** activado ([TAS SYNC](modding.es.md#tas-sync)).
