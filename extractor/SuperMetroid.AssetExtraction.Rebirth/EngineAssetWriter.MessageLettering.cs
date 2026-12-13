using SuperMetroid.AssetExtraction.Cartridge;
using SuperMetroid.AssetExtraction.Hud;
using SuperMetroid.Core.Assets;
using SuperMetroid.Core.Hud;
using SuperMetroid.Core.Input;
using SuperMetroid.Core.Rooms;

namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>
/// The lettering the Godot game writes its item messages in (#4480 to #4500), in place of the cartridge's pictures of
/// them: each item's message is its name over the manual's description of it and how it is used in the control style
/// set, the box sized to its words. The letters are the cartridge's own capitals, the characters its message boxes'
/// titles are spelled in, in the ink of the titles and in the ink of the panels' words; the buttons and the items' icons
/// are those the cartridge's panels show. The cartridge has no letters of the panels' small words to spell other words
/// with: those are drawn two letters to a character, whole words of them.
/// </summary>
public sealed partial class EngineAssetWriter
{
    /// <summary>The folder of the lettering.</summary>
    private const string LetteringFolder = "messages/lettering";

    /// <summary>The width of a written box, in pixels: the cartridge's panels'.</summary>
    private const int WrittenBoxWidth = 208;

    /// <summary>The edge of a written box about its words, in pixels: a character's cell.</summary>
    private const int WrittenBoxMargin = 8;

    /// <summary>The size of a character of the cartridge's messages, in pixels each way.</summary>
    private const int Cell = 8;

    /// <summary>
    /// Each character of the lettering, the character of the HUD's that draws it, and which of its four inks is the
    /// letter's; the others show nothing. The letters, the hyphen and the stops are the titles' (their letter is the
    /// first ink, the box the last); the figures are the HUD's small ones (their letter is the first ink, their edge
    /// the second); the ampersand is the panels' (its letter is the second ink).
    /// </summary>
    private static IReadOnlyList<(char Character, int Tile, int Ink)> LetteringCharacters()
    {
        var characters = new List<(char, int, int)>();
        for (int letter = 0; letter < GameplayMessageTitleDefinitions.LetterCount; letter++)
            characters.Add(((char)('A' + letter), GameplayMessageTitleDefinitions.FirstLetterTile + letter, 1));
        // The HUD's small figures run 1 to 9, then 0.
        for (int figure = 0; figure < 10; figure++)
            characters.Add(((char)('0' + figure), figure == 0 ? 0x45 : 0x3B + figure, 1));
        characters.AddRange([('.', 0xFA, 1), (',', 0xFB, 1), ('\'', 0xFD, 1), ('?', 0xFE, 1), ('!', 0xFF, 1), ('-', 0xCF, 1), ('&', 0xC8, 2)]);
        return characters;
    }

    /// <summary>
    /// The cells of each item's icon in its panel, the cartridge's "select [icon]", and the Bombs' picture of Samus
    /// rolling up (#4787): its first column, how many columns it takes, its first row and how many rows.
    /// </summary>
    private static readonly IReadOnlyDictionary<GameplayMessageId, (int Column, int Columns, int Row, int Rows)> IconCells =
        new Dictionary<GameplayMessageId, (int, int, int, int)>
        {
            [GameplayMessageId.MissileTank] = (9, 3, 3, 2),
            [GameplayMessageId.SuperMissileTank] = (10, 2, 3, 2),
            [GameplayMessageId.PowerBombTank] = (8, 2, 3, 2),
            [GameplayMessageId.GrappleBeam] = (8, 2, 3, 2),
            [GameplayMessageId.XrayScope] = (8, 2, 3, 2),
            [GameplayMessageId.Bombs] = (5, 4, 2, 3),
        };

    /// <summary>
    /// PlayStation's face-button shapes, by the name a message's glyph is kept under: the cartridge letter whose colour
    /// is drawn with (cross blue as X, circle orange as B, its nearest to red, square pink as A, triangle green as Y),
    /// and each row of a character's cell, <c>#</c> inked, mostly two pixels thick, in the top six rows and seven columns as
    /// the cartridge draws its letters.
    /// </summary>
    private static readonly (string Shape, ControllerButton InkOf, string[] Rows)[] PlayStationGlyphs =
    [
        ("cross", ControllerButton.X, ["##...##", ".##.##.", "..###..", "..###..", ".##.##.", "##...##"]),
        ("circle", ControllerButton.B, [".#####.", "##...##", "##...##", "##...##", "##...##", ".#####."]),
        ("square", ControllerButton.A, ["#######", "##...##", "##...##", "##...##", "##...##", "#######"]),
        ("triangle", ControllerButton.Y, ["...#...", "..###..", ".##.##.", ".#...#.", "##...##", "#######"]),
    ];

    /// <summary>
    /// Xbox's face-button colours, by the cartridge letter each recolours, kept under <c>xbox_</c> and the letter: A green,
    /// B red, X blue, Y yellow, each a colour the console can show.
    /// </summary>
    private static readonly (ControllerButton Letter, string Name, RgbaPixel Ink)[] XboxColours =
    [
        (ControllerButton.A, "a", new RgbaPixel(64, 184, 48)),
        (ControllerButton.B, "b", new RgbaPixel(232, 48, 40)),
        (ControllerButton.X, "x", new RgbaPixel(40, 104, 232)),
        (ControllerButton.Y, "y", new RgbaPixel(248, 200, 24)),
    ];

    /// <summary>The cell of each panel's button: where the missile's panel shows it.</summary>
    private const int ButtonColumn = 21, ButtonRow = 4;

    /// <summary>
    /// Writes the lettering of the written messages, once for all the sets of graphics, as the pictures it is cut from
    /// are the same in each (which this checks): the two fonts, a cell of the box, each button's glyph and each item's icon.
    /// Gives back the part of how a message is shown that names them.
    /// </summary>
    /// <exception cref="InvalidDataException">The sets of graphics do not all show the messages alike, or a picture is not as the lettering takes it to be.</exception>
    private MessageLetteringData WriteMessageLettering(string family, IReadOnlyList<string> graphicsSets)
    {
        string first = graphicsSets[0];
        // What the lettering is cut from is drawn alike for every set of graphics, or one lettering could not serve them all.
        (RgbaPixel[] Pixels, int Width, int Height) Picture(string set, ShownMessage form)
        {
            var picture = _sheets.PictureOf(family, "Messages." + set, form.FrameName);
            foreach (string other in graphicsSets.Where(other => other != set))
            {
                if (!_sheets.PictureOf(family, "Messages." + other, form.FrameName).Pixels.AsSpan().SequenceEqual(picture.Pixels))
                    throw new InvalidDataException($"The message {form.FrameName} is drawn otherwise for {other} than for {set}: one lettering cannot be cut from it for both.");
            }

            return picture;
        }

        var energyTank = Picture(first, new ShownMessage(GameplayMessageId.EnergyTank, null, null));
        var speedBooster = Picture(first, new ShownMessage(GameplayMessageId.SpeedBooster, ControllerButton.B, null));
        // The box is the colour the title's border row shows in its middle; the titles' ink is the title's one other
        // colour; the words' ink is the one colour the speed booster's line of words shows besides the box and its button.
        RgbaPixel box = energyTank.Pixels[energyTank.Width / 2];
        RgbaPixel titleInk = OnlyOtherColour(energyTank.Pixels, box, "the energy tank's title");
        var line = new List<RgbaPixel>();
        for (int y = ButtonRow * Cell; y < (ButtonRow + 1) * Cell; y++)
        {
            for (int x = 0; x < speedBooster.Width; x++)
            {
                if (x / Cell != 16)
                    line.Add(speedBooster.Pixels[y * speedBooster.Width + x]);
            }
        }

        RgbaPixel wordInk = OnlyOtherColour([.. line.Where(pixel => pixel.A != 0)], box, "the speed booster's words");

        string Cut(string name, (RgbaPixel[] Pixels, int Width, int Height) picture, int column, int columns, int row, int rows)
        {
            var pixels = new RgbaPixel[columns * Cell * rows * Cell];
            for (int y = 0; y < rows * Cell; y++)
                picture.Pixels.AsSpan((row * Cell + y) * picture.Width + column * Cell, columns * Cell).CopyTo(pixels.AsSpan(y * columns * Cell, columns * Cell));
            string path = $"{LetteringFolder}/{name}.png";
            _tree.WritePicture(path, columns * Cell, rows * Cell, pixels, PictureSource.Made($"the lettering {name}, cut in cells from a message's picture"));
            return path;
        }

        var glyphs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ControllerButton button in GameplayMessageBoxDefinitions.Buttons.GlyphOrder)
        {
            glyphs[ControlName(button)] = Cut(
                "button_" + ButtonPictureName(button), Picture(first, new ShownMessage(GameplayMessageId.MissileTank, button, null)), ButtonColumn, 1, ButtonRow, 1);
        }

        // A letter's cell, its ground (its bottom row, all ground) and its ink (the cell's one other colour).
        (RgbaPixel[] Cell, RgbaPixel Ground, RgbaPixel Ink) LetterCell(ControllerButton button)
        {
            var letter = Picture(first, new ShownMessage(GameplayMessageId.MissileTank, button, null));
            RgbaPixel ground = letter.Pixels[((ButtonRow + 1) * Cell - 1) * letter.Width + ButtonColumn * Cell];
            RgbaPixel[] cell = [.. Enumerable.Range(0, Cell * Cell).Select(at => letter.Pixels[(ButtonRow * Cell + at / Cell) * letter.Width + ButtonColumn * Cell + at % Cell])];
            return (cell, ground, OnlyOtherColour(cell, ground, $"the {button} glyph"));
        }

        void Drawn(string name, RgbaPixel[] pixels, string source)
        {
            string path = $"{LetteringFolder}/button_{name}.png";
            _tree.WritePicture(path, Cell, Cell, pixels, PictureSource.Made(source));
            glyphs[name] = path;
        }

        // PlayStation's shapes, which the cartridge has none of, drawn on the grid of its letters, each in the ink and
        // ground of the letter whose colour is nearest the shape's own.
        foreach ((string shape, ControllerButton inkOf, string[] rows) in PlayStationGlyphs)
        {
            (_, RgbaPixel glyphGround, RgbaPixel glyphInk) = LetterCell(inkOf);
            var pixels = new RgbaPixel[Cell * Cell];
            for (int y = 0; y < Cell; y++)
            {
                for (int x = 0; x < Cell; x++)
                    pixels[y * Cell + x] = y < rows.Length && x < rows[y].Length && rows[y][x] == '#' ? glyphInk : glyphGround;
            }

            Drawn(shape, pixels, $"PlayStation's {shape}, drawn on the grid of the cartridge's button letters");
        }

        // The cartridge's letters in Xbox's colours: each letter's ink made the colour of its button on an Xbox pad.
        foreach ((ControllerButton letter, string name, RgbaPixel colour) in XboxColours)
        {
            (RgbaPixel[] cell, _, RgbaPixel ink) = LetterCell(letter);
            Drawn("xbox_" + name, [.. cell.Select(pixel => pixel == ink ? colour : pixel)], $"the cartridge's {name}, in Xbox's colour for it");
        }

        var icons = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((GameplayMessageId message, (int column, int columns, int row, int rows)) in IconCells)
        {
            var form = new ShownMessage(message, ControllerButton.X, null);
            // The Bombs' picture of Samus is drawn otherwise in Crocomire's set of graphics, a room the Bombs' message is
            // never shown in: it is cut in the usual colours.
            var picture = message == GameplayMessageId.Bombs ? _sheets.PictureOf(family, "Messages." + first, form.FrameName) : Picture(first, form);
            icons[MessageName(message)] = Cut(MessageName(message) + "_icon", picture, column, columns, row, rows);
        }

        return new MessageLetteringData
        {
            TitleFont = WriteLettering("title_font", titleInk),
            TextFont = WriteLettering("text_font", wordInk),
            Box = Cut("box", energyTank, energyTank.Width / 2 / Cell, 1, 0, 1),
            Width = WrittenBoxWidth,
            Margin = WrittenBoxMargin,
            Glyphs = glyphs,
            Icons = icons,
        };
    }

    /// <summary>
    /// Writes a lettering of the cartridge's message letters (<see cref="LetteringCharacters"/>) in <paramref name="ink"/>,
    /// named <paramref name="name"/>, and gives back its data file: each letter its character's ink, all else clear.
    /// </summary>
    private string WriteLettering(string name, RgbaPixel ink)
    {
        CartridgeAddressSpace cartridge = _cartridge.Cartridge;
        IReadOnlyList<(char Character, int Tile, int Ink)> characters = LetteringCharacters();
        var strip = new RgbaPixel[Cell * characters.Count * Cell];
        for (int index = 0; index < characters.Count; index++)
        {
            (_, int tile, int letterInk) = characters[index];
            int address = CartridgeTables.MapSourceDefinitions.Artwork.HudCharacters + tile * 16;
            for (int y = 0; y < Cell; y++)
            {
                byte low = cartridge.ReadCartridgeByte(address + y * 2), high = cartridge.ReadCartridgeByte(address + y * 2 + 1);
                for (int x = 0; x < Cell; x++)
                {
                    int bit = 7 - x;
                    int inkOf = ((low >> bit) & 1) | (((high >> bit) & 1) << 1);
                    strip[y * Cell * characters.Count + index * Cell + x] = inkOf == letterInk ? ink : default;
                }
            }
        }

        return Lettering.FromStrip(strip, new string([.. characters.Select(character => character.Character)]), Cell, Cell)
            .Write(_tree, $"{LetteringFolder}/{name}.json");
    }

    /// <summary>The one colour of <paramref name="pixels"/> besides the clear and <paramref name="box"/>.</summary>
    /// <exception cref="InvalidDataException">There is not exactly one.</exception>
    private static RgbaPixel OnlyOtherColour(IEnumerable<RgbaPixel> pixels, RgbaPixel box, string what)
    {
        RgbaPixel[] others = [.. pixels.Where(pixel => pixel.A != 0 && pixel != box).Distinct()];
        return others.Length == 1 ? others[0]
            : throw new InvalidDataException($"The lettering takes its ink from {what}, which shows {others.Length} colours besides its box, not one.");
    }
}
