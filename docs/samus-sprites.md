# Samus sprite sets

**English** · [Español](samus-sprites.es.md)

A sprite set changes how Samus looks: her body in every pose, in every suit and every glow. It is a [mod](mods.md),
installed, switched on and off and uninstalled on the title screen's **MODS** page. You can import a sprite sheet made
with SpriteSomething, and the game makes the mod for you, or you can make the mod yourself.

## Importing a SpriteSomething sheet

Sheets made for the original game with [SpriteSomething](https://github.com/Artheau/SpriteSomething/) are read as they
are. **IMPORT** takes the sheet as a PNG. If you have a sprite in another format, open it in SpriteSomething and save
it as a PNG first.

1. On the title screen, choose **MODS**, then **IMPORT**.
2. Choose the sheet's `.png`.
3. The game cuts the sheet into Samus's pictures and installs them as a mod named for the file. A sheet named
   `Dread Samus.png` becomes the mod **Dread Samus**, with the id `sprite-dread-samus`. Samus takes it up at once.

- The sheet's own colours are used: its palettes give her suits' and glows' colours, as the original game with the
  sheet patched in would show them.
- The import makes her body. A picture the sheet does not draw stays the game's own, as do her arm cannon, the grapple
  beam, her shots and her death.
- On the mod's page under **INSTALLED**, **ENABLED** switches it on and off. While it is off, Samus is the game's own.
- Importing a sheet of the same file name again takes the place of the mod installed, keeping its place in the order
  and whether it is on.
- A sprite set is only look, so it stays on with **TAS SYNC** on.
- The mod is made for every game version. Its pictures are coloured from the assets made from your ROM.

## Making a sprite set yourself

A sprite set is an ordinary mod ([Making mods](modding.md)). To publish one in a repository for **BROWSE**, to give it
options (a second look, say), or to draw pictures SpriteSomething's layout has no place for, make it by hand.

### Her pictures

Samus's body is the pictures named `samus/body/...` in the assets' `pictures.json`, one for each pose and each frame of
it: `samus/body/running_aim_diagonal_down_left_pose_run_0.png`, for one. Each is 72 by 72 of the game's pixels, her
middle at the middle of the picture. A mod changes one by giving a PNG at its name:

```
my-samus/
├── mod.json
└── samus/
    └── body/
        ├── running_aim_diagonal_down_left_pose_run_0.png
        ├── running_aim_diagonal_down_left_pose_run_1.png
        └── ...
```

Many of her names show one drawing, as it is or turned over: a pose held for several frames, or facing left and facing
right. To draw such a picture once for every name that shows it, give the mod a `pictures.json` and the stored file
instead ([Pictures](modding.md#pictures)).

A picture may be drawn larger than its size in the game: it is shown at that size, so a picture of 288 by 288 shows four
times the detail.

### Her colours

Her pictures are stored in the Power Suit's colours (a few, the crystal flash's, in their own). Every other look of her, the Varia and Gravity Suits, a hurt's
flash, the speed booster's glow, a charged shot's flash and the rest, is a change of those colours, listed in
`samus/colours.json`. Draw in the colours the game's own picture uses, and every suit and glow colours your picture as it
colours the game's.

To change the colours themselves, give `samus/colours.json` in the mod with the values you change. Its `shades` list each
colouring by its name, and in each, for the place `samus/body`, each colour as her pictures are stored in it and the
colour it becomes, as six hexadecimal digits:

```json
{ "shades": { "suit_varia_0": { "samus/body": { "5a5a00": "732100", "adad00": "f76b00", "efef00": "ffbd00" } } } }
```

Where two parts of a picture have one colour but must be coloured apart, the picture has a map of regions beside it,
named as it is with `.regions.png` in place of `.png`: greys of the picture's size, each pixel as far from white as the
number of its region (white, 255, is region 0; a grey of 250 is region 5). A colour changed in one region only names it
after a stroke: `"5a5a00/5": "732100"`. The import writes a map of regions for every picture it makes, numbering each
pixel by the colour of the sheet's palette it is drawn in, and colours her ink by ink.

Pictures, `pictures.json` and `samus/colours.json` are all only look: a sprite set made of them alone stays on with
**TAS SYNC** on ([TAS SYNC](modding.md#tas-sync)).
