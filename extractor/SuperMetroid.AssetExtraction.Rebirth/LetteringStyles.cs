namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>
/// The styles of lettering the extractor completes the cartridge's letterings from (#4834), carried in itself
/// (<c>Styles/</c>): the fonts of Patrick H. Lauke's FontStruct collection that draw the cartridge's letterings, written as
/// pixels by <c>tools/fonts/write_styles.py</c>, and the two alphabets drawn for the game for the small letterings the
/// collection has none of, <c>thin</c> and <c>narrow</c>.
/// </summary>
internal static class LetteringStyles
{
    /// <summary>The name the styles are carried under, before each one's file name.</summary>
    private const string Resource = "Styles.";

    /// <summary>The styles drawn for the game, which no lettering is matched to: letters are taken from them by size.</summary>
    public const string Thin = "thin", Narrow = "narrow";

    /// <summary>The collection's bold style, which a bold lettering no font draws takes its letters from, by size.</summary>
    public const string Bold = "snes";

    private static readonly Lazy<IReadOnlyDictionary<string, LetteringStyle>> All = new(Read);

    /// <summary>The style named <paramref name="name"/>.</summary>
    public static LetteringStyle Named(string name) =>
        All.Value.TryGetValue(name, out LetteringStyle? style) ? style : throw new InvalidOperationException($"The extractor carries no style of lettering {name}.");

    /// <summary>The styles of the collection, which a lettering is matched to by the shapes of its letters.</summary>
    public static IEnumerable<LetteringStyle> Collection => All.Value.Values.Where(style => style.Name is not Thin and not Narrow);

    private static IReadOnlyDictionary<string, LetteringStyle> Read()
    {
        System.Reflection.Assembly carrier = typeof(LetteringStyles).Assembly;
        var styles = new SortedDictionary<string, LetteringStyle>(StringComparer.Ordinal);
        foreach (string resource in carrier.GetManifestResourceNames().Where(name => name.StartsWith(Resource, StringComparison.Ordinal)))
        {
            using Stream stream = carrier.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"The extractor's resource {resource} could not be opened.");
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
            string name = Path.GetFileNameWithoutExtension(resource[Resource.Length..]);
            styles[name] = LetteringStyle.Parse(name, reader.ReadToEnd());
        }

        if (styles.Count == 0)
            throw new InvalidOperationException("The extractor carries no styles of lettering.");
        return styles;
    }
}

/// <summary>A style of lettering: each character's shape, the pixels it draws, in rows of one height for the style.</summary>
internal sealed class LetteringStyle
{
    private readonly Dictionary<char, Shape> _shapes;

    private LetteringStyle(string name, int rows, Dictionary<char, Shape> shapes)
    {
        Name = name;
        Rows = rows;
        _shapes = shapes;
    }

    /// <summary>Its name.</summary>
    public string Name { get; }

    /// <summary>How many rows its characters are laid in.</summary>
    public int Rows { get; }

    /// <summary>The shape of <paramref name="character"/> in its rows, if it draws one.</summary>
    public Shape? ShapeOf(char character) => _shapes.TryGetValue(character, out Shape? shape) ? shape : null;

    /// <summary>
    /// Reads a style's file: "rows" and its count, then each character on a line of its own followed by a line of "#" and
    /// "." for each row; lines beginning "# " are comments.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is not so.</exception>
    public static LetteringStyle Parse(string name, string text)
    {
        // A comment is a line beginning with "# ", which no row of pixels does: they have no space.
        string[] lines = [.. text.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0 && !line.StartsWith("# ", StringComparison.Ordinal))];
        if (lines.Length == 0 || !lines[0].StartsWith("rows ", StringComparison.Ordinal) || !int.TryParse(lines[0][5..], out int rows) || rows <= 0)
            throw new InvalidDataException($"The style {name} does not begin with its rows.");
        var shapes = new Dictionary<char, Shape>();
        for (int at = 1; at < lines.Length; at += rows + 1)
        {
            if (lines[at].Length != 1 || at + rows > lines.Length - 1)
                throw new InvalidDataException($"The style {name} has \"{lines[at]}\" where a character belongs.");
            string[] grid = lines[(at + 1)..(at + 1 + rows)];
            if (grid.Length != rows || grid.Any(row => row.Any(pixel => pixel is not '#' and not '.')))
                throw new InvalidDataException($"The style {name} does not draw {lines[at]} in {rows} rows of \"#\" and \".\".");
            int across = grid.Max(row => row.Length);
            var drawn = new bool[rows, across];
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < grid[y].Length; x++)
                    drawn[y, x] = grid[y][x] == '#';
            }

            if (!shapes.TryAdd(lines[at][0], Shape.Of(drawn)))
                throw new InvalidDataException($"The style {name} draws {lines[at]} twice.");
        }

        return new LetteringStyle(name, rows, shapes);
    }
}

/// <summary>
/// The pixels a character draws, trimmed to where it draws: its rows and columns from its first drawn to its last, and
/// where in the rows it was drawn in its top-left lay.
/// </summary>
internal sealed class Shape(bool[,] drawn, int top, int left)
{
    private readonly bool[,] _drawn = drawn;

    /// <summary>The row its top lay at.</summary>
    public int Top { get; } = top;

    /// <summary>The column its left lay at.</summary>
    public int Left { get; } = left;

    /// <summary>How many rows it spans.</summary>
    public int Height => _drawn.GetLength(0);

    /// <summary>How many columns it spans.</summary>
    public int Width => _drawn.GetLength(1);

    /// <summary>Whether it draws the pixel at (<paramref name="x"/>, <paramref name="y"/>) of its span.</summary>
    public bool this[int x, int y] => _drawn[y, x];

    /// <summary>The shape of what <paramref name="drawn"/> draws, trimmed; null where it draws nothing.</summary>
    public static Shape? OfOrNone(bool[,] drawn)
    {
        int rows = drawn.GetLength(0), columns = drawn.GetLength(1);
        int top = -1, bottom = -1, left = int.MaxValue, right = -1;
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                if (!drawn[y, x])
                    continue;
                if (top < 0)
                    top = y;
                bottom = y;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
            }
        }

        if (top < 0)
            return null;
        var trimmed = new bool[bottom - top + 1, right - left + 1];
        for (int y = top; y <= bottom; y++)
        {
            for (int x = left; x <= right; x++)
                trimmed[y - top, x - left] = drawn[y, x];
        }

        return new Shape(trimmed, top, left);
    }

    /// <summary>The shape of what <paramref name="drawn"/> draws, trimmed.</summary>
    /// <exception cref="InvalidDataException">It draws nothing.</exception>
    public static Shape Of(bool[,] drawn) => OfOrNone(drawn) ?? throw new InvalidDataException("A character of a style draws nothing.");

    /// <summary>Whether it draws as <paramref name="other"/> does, pixel for pixel, wherever each lay.</summary>
    public bool SameAs(Shape other)
    {
        if (other.Height != Height || other.Width != Width)
            return false;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                if (_drawn[y, x] != other._drawn[y, x])
                    return false;
            }
        }

        return true;
    }

    /// <summary>This shape turned half a turn, lying where it lay: an inverted ¡ or ¿ of its ! or ?.</summary>
    public Shape Turned()
    {
        var drawn = new bool[Height, Width];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
                drawn[y, x] = _drawn[Height - 1 - y, Width - 1 - x];
        }

        return new Shape(drawn, Top, Left);
    }

    /// <summary>
    /// This shape <paramref name="height"/> rows high: rows taken out, or rows drawn twice, as <see cref="Rows"/> chooses,
    /// where it is not; its top kept.
    /// </summary>
    public Shape Fitted(int height)
    {
        int[] rows = Rows(Enumerable.Range(0, Height).Select(RowOf).ToArray(), height);
        var drawn = new bool[height, Width];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < Width; x++)
                drawn[y, x] = _drawn[rows[y], x];
        }

        return new Shape(drawn, Top, Left);
    }

    /// <summary>Row <paramref name="y"/>, as text of "#" and ".".</summary>
    private string RowOf(int y) => new([.. Enumerable.Range(0, Width).Select(x => _drawn[y, x] ? '#' : '.')]);

    /// <summary>
    /// Which of <paramref name="rows"/> make it <paramref name="height"/> rows high, top to bottom: taking out first a row
    /// the same as the one above it, the nearest the middle, then the row nearest the middle; drawing twice the row
    /// nearest three fifths of the way down that is neither the top nor the bottom.
    /// </summary>
    public static int[] Rows(IReadOnlyList<string> rows, int height)
    {
        var kept = Enumerable.Range(0, rows.Count).ToList();
        while (kept.Count > height)
        {
            double middle = (kept.Count - 1) / 2.0;
            int[] order = [.. Enumerable.Range(1, Math.Max(0, kept.Count - 2)).OrderBy(at => Math.Abs(at - middle)).ThenBy(at => at)];
            int drop = order.Where(at => rows[kept[at]] == rows[kept[at - 1]]).DefaultIfEmpty(order.Length > 0 ? order[0] : kept.Count - 1).First();
            kept.RemoveAt(drop);
        }

        while (kept.Count < height)
        {
            int at = Math.Clamp((int)Math.Round((kept.Count - 1) * 0.6), Math.Min(1, kept.Count - 1), Math.Max(0, kept.Count - 2));
            kept.Insert(at, kept[at]);
        }

        return [.. kept];
    }
}
