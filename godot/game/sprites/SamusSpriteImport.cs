using Engine.Content;

namespace Game.Sprites;

/// <summary>
/// Makes a sprite of Samus from a sprite sheet made for the cartridge (#4757): her body's every picture as the cartridge
/// with the sheet patched in shows it, and her colours file, which colours them as it would. What the cartridge does is
/// read from the assets made from the player's own ROM (the cartridge section of her colours file, by which a picture is
/// known by the poses and animation frames that draw it and a colouring by the inks it gives colours and the addresses
/// it reads them from); what the sheet changes is read from the sheet by SpriteSomething's layout and rules
/// (<see cref="SpriteSheetLayout"/>, <see cref="SpriteSheetPalettes"/>).
/// </summary>
/// <remarks>
/// Each picture is stored in the colours its body is stored in by the assets (the power suit's, or those a picture
/// stored already coloured is pictured in), as the sheet gives them, with a map of regions beside it that numbers each
/// pixel by the ink it is drawn in: the cartridge's palette row times sixteen and the colour's place in the row. Her
/// colours file gives each colouring's colours of her body, ink by ink, each its colour in the patched cartridge: the
/// word the sheet writes at the colouring's address, or the cartridge's own where the sheet writes none. It gives
/// nothing else, so the rest of the file is the assets' own as the game has it, after an update too. A picture the
/// sheet draws no image of is not made: the assets' own is shown.
/// </remarks>
public sealed class SamusSpriteImport
{
    /// <summary>Her colours file, within the assets.</summary>
    public const string ColoursFile = "samus/colours.json";

    /// <summary>What a mod made of a sprite sheet is, the start of its id (<see cref="InstalledMods.MadeManifest"/>).</summary>
    private const string Kind = "sprite";

    /// <summary>
    /// The frames of the grapple's swing SpriteSomething turns about her middle as it patches them in, by the pose: those
    /// that hang upside down, which the cartridge drew so and the sheet draws upright.
    /// </summary>
    private static readonly Dictionary<int, HashSet<int>> TurnedFrames = new()
    {
        [0xB2] = [.. Enumerable.Range(0, 9), .. Enumerable.Range(25, 16), .. Enumerable.Range(57, 7)],
        [0xB3] = [.. Enumerable.Range(0, 8), .. Enumerable.Range(24, 16), .. Enumerable.Range(56, 8)],
    };

    /// <summary>
    /// What names the images SpriteSomething lays four times, mirrored each way about her middle: the crystal flash's
    /// bubble, which the sheet draws a quarter of.
    /// </summary>
    private const string QuarteredImages = "crystal_bubble";

    private readonly SpriteSheetLayout _layout;
    private readonly IReadOnlyDictionary<int, int> _writes;
    private readonly List<(int R, int G, int B)> _sheetColours = [];
    private readonly Dictionary<string, int[]> _imageInks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SheetPixels> _images;
    private readonly SamusColoursData _colours;
    private readonly SamusCartridgeColoursData _cartridge;
    private readonly int _width, _height;

    /// <summary>Each ink drawn in the pictures made, with every colour its pixels are stored in.</summary>
    private readonly SortedDictionary<int, SortedSet<string>> _drawn = [];

    private SamusSpriteImport(SheetPixels sheet, ContentLibrary assets)
    {
        _layout = SpriteSheetLayout.Read();
        _images = _layout.Cut(sheet);
        SheetPixels block = _images[SpriteSheetLayout.PaletteBlock];
        _writes = SpriteSheetPalettes.Writes(block);
        for (int y = 0; y < block.Height; y++)
        {
            for (int x = 0; x < block.Width; x++)
            {
                (int r, int g, int b, _) = block.Colour(x, y);
                _sheetColours.Add((r, g, b));
            }
        }

        _colours = new SamusColoursData();
        assets.ReadData(ColoursFile, _colours.Deserialize);
        _cartridge = _colours.Cartridge;

        // Her pictures are all of one size, her middle at the middle.
        string anyPicture = Frames.First().Key;
        Godot.Image picture = assets.ReadPicture(anyPicture);
        (_width, _height) = (picture.GetWidth(), picture.GetHeight());
    }

    private Dictionary<string, List<List<int>>> Frames => _cartridge.Frames;

    /// <summary>
    /// Makes the sprite drawn by the sprite sheet <paramref name="sheetPng"/>, a PNG file's bytes, into a mod of its own
    /// named <paramref name="name"/>, in <paramref name="folder"/>, an absolute path, as files laid over
    /// <paramref name="assets"/>, the assets made from the player's ROM, by their names there: the folder of a sprite
    /// set's mod, laid over the assets while it is switched on (<see cref="ContentLibrary.LayOver"/>, #4860), with its
    /// manifest (<see cref="InstalledMods.MadeManifest"/>). What was in the folder goes.
    /// </summary>
    public static void MakeMod(byte[] sheetPng, string name, ContentLibrary assets, string folder)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        string manifest = InstalledMods.MadeManifest(Kind, name).Serialize();
        var import = new SamusSpriteImport(SheetPixels.FromPng(sheetPng), assets);
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
        import.WritePictures(folder);
        import.WriteColours(folder);
        File.WriteAllText(InstalledMods.PlaceIn(folder, InstalledMods.ManifestFile), manifest);
    }

    /// <summary>Writes each body picture the sheet draws an image of, as the cartridge's poses draw it.</summary>
    private void WritePictures(string folder)
    {
        foreach ((string picture, List<List<int>> frames) in Frames)
        {
            if (frames.All(frame => _layout.Drawing(frame[0], frame[1]).Count == 0))
                continue;
            Write(folder, picture, Composed(picture, frames), ColouringsOf(picture));
        }
    }

    /// <summary>
    /// The colourings a picture is stored in, the first that gives an ink its colour the one it is stored in: those the
    /// assets store it already coloured in, over the rows they colour, then her body's own.
    /// </summary>
    private string[] ColouringsOf(string picture) =>
    [
        .. _cartridge.Pictured.TryGetValue(picture, out List<string>? pictured) ? pictured : [],
        _cartridge.Unpictured,
    ];

    /// <summary>
    /// The inks of a picture as the patched cartridge draws it, each pixel's ink or 0 where it draws nothing: the images
    /// the layout names for the poses and animation frames <paramref name="drawnBy"/> lists, which all draw it alike.
    /// </summary>
    private int[] Composed(string picture, List<List<int>> drawnBy)
    {
        int[]? composed = null;
        foreach (List<int> frame in drawnBy)
        {
            int[] drawn = Composed(frame[0], frame[1]);
            if (composed is null)
                composed = drawn;
            else if (!composed.AsSpan().SequenceEqual(drawn))
                throw new InvalidDataException($"The sheet draws Samus's picture {picture} differently for the cartridge's frames that show it alike.");
        }

        return composed ?? throw new ContentException(ColoursFile, $"names no frame that draws {picture}.");
    }

    /// <summary>
    /// The inks of the cartridge's pose <paramref name="pose"/> at its animation frame <paramref name="frame"/>, as the
    /// patched cartridge draws it: each image the layout names for it laid as SpriteSomething lays its tiles, the lower
    /// half of her under the rest.
    /// </summary>
    private int[] Composed(int pose, int frame)
    {
        var canvas = new int[_width * _height];
        bool turned = TurnedFrames.TryGetValue(pose, out HashSet<int>? frames) && frames.Contains(frame);
        foreach (string image in _layout.Drawing(pose, frame).OrderBy(image => !_layout.IsLower(image)))
        {
            int[] inks = InksOf(image);
            int imageWidth = _images[image].Width, imageHeight = _images[image].Height;
            (int cornerX, int cornerY) = _layout.Corner(image);
            (bool Across, bool Down)[] mirrors = image.StartsWith(QuarteredImages, StringComparison.Ordinal)
                ? [(true, true), (true, false), (false, true), (false, false)]
                : [(false, false)];
            foreach ((bool across, bool down) in mirrors)
            {
                foreach ((int tileX, int tileY, int size) in Tiles(image))
                {
                    for (int v = 0; v < size; v++)
                    {
                        for (int u = 0; u < size; u++)
                        {
                            int fromX = tileX + u - cornerX, fromY = tileY + v - cornerY;
                            if (fromX < 0 || fromY < 0 || fromX >= imageWidth || fromY >= imageHeight || inks[fromY * imageWidth + fromX] == 0)
                                continue;

                            // A tile mirrored about her middle stands as far the other side of it, its pixels flipped.
                            int x = across ? -16 - tileX + size - 1 - u : tileX + u;
                            int y = down ? -16 - tileY + size - 1 - v : tileY + v;
                            if (turned)
                                (x, y) = (-1 - x, -1 - y);
                            (x, y) = (x + _width / 2, y + _height / 2);
                            if (x < 0 || y < 0 || x >= _width || y >= _height)
                                throw new InvalidDataException($"The sheet's image {image} draws past the edge of Samus's pictures.");
                            canvas[y * _width + x] = inks[fromY * imageWidth + fromX];
                        }
                    }
                }
            }
        }

        return canvas;
    }

    /// <summary>
    /// The tiles SpriteSomething lays an image in, each its top-left corner relative to her middle and its size: for
    /// each of its boxes, its whole tiles of sixteen pixels, then the tiles of eight along its right and bottom edges
    /// where it is not whole tiles of sixteen.
    /// </summary>
    private IEnumerable<(int X, int Y, int Size)> Tiles(string image)
    {
        var big = new List<(int, int, int)>();
        var small = new List<(int, int, int)>();
        foreach (SpriteSheetLayout.Box box in _layout.Boxes(image))
        {
            bool rightEdge = (box.Right - box.Left) % 16 != 0, bottomEdge = (box.Bottom - box.Top) % 16 != 0;
            for (int y = box.Top; y < box.Bottom - 15; y += 16)
            {
                for (int x = box.Left; x < box.Right - 15; x += 16)
                    big.Add((x, y, 16));
                if (rightEdge)
                    small.AddRange([(box.Right - 8, y, 8), (box.Right - 8, y + 8, 8)]);
            }

            if (bottomEdge)
            {
                for (int x = box.Left; x < box.Right - 7; x += 8)
                    small.Add((x, box.Bottom - 8, 8));
            }
        }

        return big.Concat(small);
    }

    /// <summary>
    /// The ink of each pixel of an image of the sheet, 0 for one not wholly opaque: the palette row the image is drawn in
    /// times sixteen, and one past the place of the sheet's colour nearest the pixel's among those the image is drawn in,
    /// the first of them where two are as near.
    /// </summary>
    private int[] InksOf(string image)
    {
        if (_imageInks.TryGetValue(image, out int[]? known))
            return known;
        SheetPixels pixels = _images[image];
        int row = _layout.PaletteRow(image) * 16;
        (int from, int to) = _layout.Colours(image);
        var inks = new int[pixels.Width * pixels.Height];
        for (int y = 0; y < pixels.Height; y++)
        {
            for (int x = 0; x < pixels.Width; x++)
            {
                (int r, int g, int b, int a) = pixels.Colour(x, y);
                if (a != 255)
                    continue;
                int nearest = 0, least = int.MaxValue;
                for (int i = from; i < to; i++)
                {
                    (int cr, int cg, int cb) = _sheetColours[i];
                    int distance = (r - cr) * (r - cr) + (g - cg) * (g - cg) + (b - cb) * (b - cb);
                    if (distance < least)
                        (nearest, least) = (i - from, distance);
                }

                inks[y * pixels.Width + x] = row + nearest + 1;
            }
        }

        return _imageInks[image] = inks;
    }

    /// <summary>The colour of <paramref name="ink"/> in the colouring <paramref name="shade"/>, as the patched cartridge shows it; null where the colouring gives the ink none.</summary>
    private string? ColourOf(string shade, int ink)
    {
        if (!_cartridge.Shades.TryGetValue(shade, out Dictionary<string, CartridgeInkData>? inks))
            throw new ContentException(ColoursFile, $"has no cartridge colours for the colouring {shade}.");
        if (!inks.TryGetValue(ink.ToString(System.Globalization.CultureInfo.InvariantCulture), out CartridgeInkData? entry))
            return null;
        if (entry.Address is { } address && _writes.TryGetValue(Convert.ToInt32(address, 16), out int word))
            return SpriteSheetPalettes.Shown(word);
        return entry.Colour ?? throw new ContentException(ColoursFile, $"gives the colouring {shade} no colour for its ink {ink}.");
    }

    /// <summary>The colour a pixel of <paramref name="ink"/> is stored in, in a picture stored in <paramref name="colourings"/>: the first that gives the ink one.</summary>
    private string BaseColour(string[] colourings, int ink) =>
        colourings.Select(shade => ColourOf(shade, ink)).FirstOrDefault(colour => colour is not null)
            ?? throw new InvalidDataException($"The sheet draws in the ink {ink}, which none of the colourings {string.Join(", ", colourings)} gives a colour.");

    /// <summary>Writes a picture of inks into the folder: the picture in the colours it is stored in, and its map of regions, each pixel's ink.</summary>
    private void Write(string folder, string picture, int[] inks, string[] colourings)
    {
        var colours = new byte[_width * _height * 4];
        var regions = new byte[_width * _height];
        for (int i = 0; i < inks.Length; i++)
        {
            if (inks[i] == 0)
            {
                regions[i] = 255;
                continue;
            }

            string colour = BaseColour(colourings, inks[i]);
            if (!_drawn.TryGetValue(inks[i], out SortedSet<string>? stored))
                _drawn[inks[i]] = stored = new SortedSet<string>(StringComparer.Ordinal);
            stored.Add(colour);

            // A region is as far from white as its number.
            regions[i] = (byte)(255 - inks[i]);
            (colours[i * 4], colours[i * 4 + 1], colours[i * 4 + 2], colours[i * 4 + 3]) =
                ((byte)Convert.ToInt32(colour[..2], 16), (byte)Convert.ToInt32(colour[2..4], 16), (byte)Convert.ToInt32(colour[4..], 16), 255);
        }

        string file = Path.Combine(folder, picture.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        Save(Godot.Image.CreateFromData(_width, _height, false, Godot.Image.Format.Rgba8, colours), file);
        Save(Godot.Image.CreateFromData(_width, _height, false, Godot.Image.Format.L8, regions), Path.ChangeExtension(file, null) + ContentLibrary.RegionMapEnding);
    }

    private static void Save(Godot.Image image, string file)
    {
        Godot.Error saved = image.SavePng(file);
        if (saved != Godot.Error.Ok)
            throw new IOException($"The picture {file} could not be written: {saved}.");
    }

    /// <summary>
    /// Writes her colours file: each colouring's colours of her body for the pictures made, ink by ink and region by
    /// region, each the colour of the ink in the patched cartridge, and nothing else of the assets' file, which the mod's
    /// is laid over key by key.
    /// </summary>
    private void WriteColours(string folder)
    {
        const string body = "samus/body";
        var given = new SamusSpriteColoursData();
        foreach (string shade in _colours.Shades.Keys)
        {
            var swaps = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((int ink, SortedSet<string> stored) in _drawn)
            {
                if (ColourOf(shade, ink) is not { } colour)
                    continue;
                foreach (string from in stored)
                    swaps[$"{from}/{ink}"] = colour;
            }

            if (swaps.Count > 0)
                given.Shades[shade] = new ColourChangeData { [body] = swaps };
        }

        string file = Path.Combine(folder, ColoursFile.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, given.Serialize());
    }
}
