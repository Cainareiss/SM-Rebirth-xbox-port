using SuperMetroid.Core.Assets;

namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>
/// Completes a lettering before it is written (#4834), so that it draws every letter a language needs: the cartridge's
/// letterings hold only the characters it drew in them. A lettering with any letter gets every capital, A to Z, the
/// stops its style draws, the inverted ¡ and ¿ of its ! and ?, and the accented capitals of the western languages; one
/// with any figure gets every figure.
/// What the cartridge drew is kept as it drew it; only what is missing is added, in the lettering's own colours.
/// </summary>
/// <remarks>
/// <para>
/// A lettering's look is read from its letters (<see cref="Look"/>): which of its colours draw a letter's shape (all of
/// them; one; or all but one, the others an outline or a shadow), the colour of each row of a shape, and the outline or
/// shadow as the shape moved a pixel each of some ways, in the colour of each row. A character it lacks is drawn as a
/// shape in that look. The shape comes, first, from the style of the collection the lettering's shapes are the same as,
/// pixel for pixel (<see cref="LetteringStyles"/>), laid where that style's shapes lie in its cells; else from a lettering
/// of the same hand that draws it (the pause screen's names in each of their colours); else, for a letter, from an
/// alphabet drawn for the game, as high as the lettering's capitals: the collection's bold style for a lettering of bold
/// strokes, <c>narrow</c> for one of letters mostly three across, <c>thin</c> for the rest.
/// </para>
/// <para>
/// An accented capital is its letter with the mark above it, or the cedilla below, in the lettering's look: a mark of two
/// rows where three rows lie clear above the letter, else of one row, the letter made shorter, by the rows
/// <see cref="Shape.Rows"/> takes out, to leave the mark and a row between clear. A mark is as wide a stroke as the
/// lettering's letters; a mark of one row tells the accents apart by where it stands: the grave left of the middle, the
/// acute right of it, the circumflex on it, the tilde across it and the diaeresis either side.
/// </para>
/// </remarks>
internal static class LetteringCompletion
{
    private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const string Figures = "0123456789";

    /// <summary>The stops a lettering with letters gets where its style draws them.</summary>
    private const string Stops = ".,!?'-:()";

    /// <summary>The inverted stops a lettering with letters gets where it has their stop, each with that stop.</summary>
    private static readonly (char Inverted, char Stop)[] InvertedStops = [('¡', '!'), ('¿', '?')];

    /// <summary>A mark an accented capital has.</summary>
    private enum Mark
    {
        Grave,
        Acute,
        Circumflex,
        Tilde,
        Diaeresis,
        Cedilla,
    }

    /// <summary>The accented capitals of the western languages, each with its letter and its mark.</summary>
    private static readonly (char Accented, char Letter, Mark Mark)[] AccentedLetters =
    [
        ('À', 'A', Mark.Grave), ('Á', 'A', Mark.Acute), ('Â', 'A', Mark.Circumflex), ('Ã', 'A', Mark.Tilde), ('Ä', 'A', Mark.Diaeresis),
        ('Ç', 'C', Mark.Cedilla),
        ('È', 'E', Mark.Grave), ('É', 'E', Mark.Acute), ('Ê', 'E', Mark.Circumflex), ('Ë', 'E', Mark.Diaeresis),
        ('Ì', 'I', Mark.Grave), ('Í', 'I', Mark.Acute), ('Î', 'I', Mark.Circumflex), ('Ï', 'I', Mark.Diaeresis),
        ('Ñ', 'N', Mark.Tilde),
        ('Ò', 'O', Mark.Grave), ('Ó', 'O', Mark.Acute), ('Ô', 'O', Mark.Circumflex), ('Õ', 'O', Mark.Tilde), ('Ö', 'O', Mark.Diaeresis),
        ('Ù', 'U', Mark.Grave), ('Ú', 'U', Mark.Acute), ('Û', 'U', Mark.Circumflex), ('Ü', 'U', Mark.Diaeresis),
        ('Ý', 'Y', Mark.Acute),
    ];

    /// <summary>
    /// Each mark's pixels, two rows high and one: each a step across from the letter's middle, a stroke wide, and its
    /// row. The cedilla's rows go down from below the letter; the others' down to the row above the clear one.
    /// </summary>
    private static readonly IReadOnlyDictionary<Mark, ((int Across, int Row)[] Tall, (int Across, int Row)[] Short)> Marks =
        new Dictionary<Mark, ((int, int)[], (int, int)[])>
        {
            [Mark.Grave] = ([(-1, 0), (0, 1)], [(-1, 0)]),
            [Mark.Acute] = ([(1, 0), (0, 1)], [(1, 0)]),
            [Mark.Circumflex] = ([(0, 0), (-1, 1), (1, 1)], [(0, 0)]),
            [Mark.Tilde] = ([(0, 0), (1, 0), (-1, 1), (0, 1)], [(-1, 0), (0, 0), (1, 0)]),
            [Mark.Diaeresis] = ([(-1, 0), (1, 0)], [(-1, 0), (1, 0)]),
            [Mark.Cedilla] = ([(0, 0), (-1, 1)], [(0, 0)]),
        };

    /// <summary>
    /// Completes <paramref name="lettering"/>: every letter, stop and accented capital for one with letters, every figure
    /// for one with figures, taking what its style lacks from <paramref name="family"/>, letterings of the same hand.
    /// </summary>
    /// <exception cref="InvalidDataException">A character cannot be laid in the lettering's cells.</exception>
    public static void Complete(Lettering lettering, IReadOnlyList<Lettering> family)
    {
        ArgumentNullException.ThrowIfNull(lettering);
        ArgumentNullException.ThrowIfNull(family);
        bool letters = Letters.Any(lettering.Has), figures = Figures.Any(lettering.Has);
        if (!letters && !figures)
            return;
        Look look = Look.Of(lettering);
        Look[] relatives = [.. family.Where(other => other != lettering).Select(Look.Of)];
        if (letters)
            Fill(lettering, look, Letters + Stops, Letters, relatives);
        if (figures)
            Fill(lettering, look, Figures, Figures, relatives);
        if (letters)
        {
            AddInvertedStops(lettering, look);
            AddAccents(lettering, look);
        }
    }

    /// <summary>
    /// Adds each inverted stop <paramref name="lettering"/> lacks whose stop it has: Spanish's ¡ and ¿, which open what
    /// ! and ? close, each its stop turned half a turn where it lay.
    /// </summary>
    private static void AddInvertedStops(Lettering lettering, Look look)
    {
        foreach ((char inverted, char stop) in InvertedStops)
        {
            if (lettering.Has(inverted) || !lettering.Has(stop))
                continue;
            Shape shape = look.ShapeIn(lettering.CellOf(stop)) ?? throw new InvalidDataException($"The lettering's {stop} draws nothing in its letters' colours.");
            Lay(lettering, look, inverted, shape.Turned(), shape.Top, lettering.IsProportional ? look.Left : shape.Left);
        }
    }

    /// <summary>Adds each of <paramref name="wanted"/> <paramref name="lettering"/> lacks that a source draws, a character of <paramref name="kind"/> being one a style may be matched by.</summary>
    private static void Fill(Lettering lettering, Look look, string wanted, string kind, IReadOnlyList<Look> relatives)
    {
        (LetteringStyle Style, int Across, int Down)? matched = look.MatchedStyle(kind);
        foreach (char character in wanted)
        {
            if (lettering.Has(character))
                continue;
            (Shape Shape, int Top, int Left)? laid = null;
            if (matched is { } style && style.Style.ShapeOf(character) is { } styled)
                laid = (styled, styled.Top + style.Down, lettering.IsProportional ? look.Left : styled.Left + style.Across);
            else if (relatives.FirstOrDefault(relative => relative.Lettering.Has(character)) is { } relative
                && relative.ShapeIn(relative.Lettering.CellOf(character)) is { } drawn)
                laid = (drawn, drawn.Top, lettering.IsProportional ? look.Left : drawn.Left);
            else if (Letters.Contains(character) && look.CapitalHeight > 0)
            {
                LetteringStyle hand = LetteringStyles.Named(look.Stroke >= 2 ? LetteringStyles.Bold : look.LetterWidth <= 3 ? LetteringStyles.Narrow : LetteringStyles.Thin);
                Shape handDrawn = hand.ShapeOf(character)?.Fitted(look.CapitalHeight)
                    ?? throw new InvalidDataException($"The style {hand.Name} draws no {character}.");
                laid = (handDrawn, look.CapitalTop, look.Left);
            }

            if (laid is not { } place)
                continue;
            Lay(lettering, look, character, place.Shape, place.Top, place.Left);
        }
    }

    /// <summary>Draws <paramref name="shape"/> in <paramref name="lettering"/>'s look as <paramref name="character"/>, its top-left at (<paramref name="left"/>, <paramref name="top"/>) of a cell.</summary>
    /// <exception cref="InvalidDataException">It does not lie within a cell's rows, or a cell a letter wide is too narrow for it.</exception>
    private static void Lay(Lettering lettering, Look look, char character, Shape shape, int top, int left)
    {
        if (top < 0 || top + shape.Height > lettering.CellHeight || left < 0)
            throw new InvalidDataException($"The {character} the lettering lacks lies at ({left}, {top}), {shape.Width} by {shape.Height}, outside its cells of {lettering.CellWidth} by {lettering.CellHeight}.");
        // A letter a cell wide that its style lays past the cell's right moves left within it, as far as it can; an
        // outline it then reaches past the cell with is cut at the cell's edge.
        int reach = left + shape.Width + look.Extents.Right;
        if (!lettering.IsProportional && reach > lettering.CellWidth)
        {
            left = Math.Max(0, left - (reach - lettering.CellWidth));
            if (left + shape.Width > lettering.CellWidth)
                throw new InvalidDataException($"The {character} the lettering lacks is {shape.Width} pixels across, wider than its cells of {lettering.CellWidth}.");
        }

        // A letter as wide as it is takes the gap its lettering leaves after it, within a cell.
        int advance = left + shape.Width + look.Extents.Right + look.Gap;
        if (lettering.IsProportional && advance > lettering.CellWidth)
            lettering.Widen(advance);

        var drawn = new bool[lettering.CellHeight, lettering.CellWidth];
        for (int y = 0; y < shape.Height; y++)
        {
            for (int x = 0; x < shape.Width; x++)
                drawn[top + y, left + x] = shape[x, y];
        }

        RgbaPixel[] cell = look.Render(drawn, lettering.CellWidth, lettering.CellHeight);
        lettering.Add(character, cell, lettering.IsProportional ? advance : null);
    }

    /// <summary>Adds each accented capital <paramref name="lettering"/> lacks whose letter it has.</summary>
    private static void AddAccents(Lettering lettering, Look look)
    {
        foreach ((char accented, char letter, Mark mark) in AccentedLetters)
        {
            if (lettering.Has(accented) || !lettering.Has(letter))
                continue;
            int width = lettering.CellWidth, height = lettering.CellHeight;
            RgbaPixel[] cell = (RgbaPixel[])lettering.CellOf(letter).Clone();
            Shape shape = look.ShapeIn(cell) ?? throw new InvalidDataException($"The lettering's {letter} draws nothing in its letters' colours.");
            int top = shape.Top, bottom = shape.Top + shape.Height - 1;
            (int Across, int Row)[] pixels;
            int firstRow;
            if (mark == Mark.Cedilla)
            {
                int below = height - 1 - bottom;
                if (below < 1)
                {
                    cell = Shortened(cell, width, top, bottom, 1, keepTop: true, look);
                    bottom--;
                    below = 1;
                }

                pixels = below >= 2 ? Marks[mark].Tall : Marks[mark].Short;
                firstRow = bottom + 1;
            }
            else
            {
                // A mark of two rows where three lie clear above the letter, else of one; a clear row under it.
                bool tall = top >= 3 && mark != Mark.Diaeresis;
                int need = tall ? 3 : 2;
                if (top < need)
                {
                    cell = Shortened(cell, width, top, bottom, need - top, keepTop: false, look);
                    top = need;
                }

                pixels = tall ? Marks[mark].Tall : Marks[mark].Short;
                firstRow = top - need;
            }

            int stroke = Math.Clamp(look.Stroke, 1, 2);
            int middle = shape.Left + (shape.Width - 1) / 2 - (stroke - 1) / 2;
            var marked = new List<(int X, int Y)>();
            foreach ((int across, int row) in pixels)
            {
                for (int wide = 0; wide < stroke; wide++)
                    marked.Add((middle + across * stroke + wide, firstRow + row));
            }

            // A mark that reaches past the left of the letter's cell moves the letter over, and one past its right makes
            // the cells wider, for a letter as wide as it is; in a letter a cell wide the mark moves across to lie within
            // the cell, cut at its edge if it is wider.
            if (!lettering.IsProportional)
            {
                int over = marked.Max(pixel => pixel.X) - (width - 1), under = -marked.Min(pixel => pixel.X);
                int by = over > 0 ? -Math.Min(over, Math.Max(0, marked.Min(pixel => pixel.X))) : under > 0 ? Math.Min(under, Math.Max(0, width - 1 - marked.Max(pixel => pixel.X))) : 0;
                marked = [.. marked.Select(pixel => (pixel.X + by, pixel.Y)).Where(pixel => pixel.Item1 >= 0 && pixel.Item1 < width)];
            }

            int pad = Math.Max(0, -marked.Min(pixel => pixel.X));
            int inked = Enumerable.Range(0, width).Where(x => Enumerable.Range(0, height).Any(y => cell[y * width + x].A != 0)).DefaultIfEmpty(-1).Max();
            int reach = Math.Max(marked.Max(pixel => pixel.X), inked) + 1 + pad;
            int advance = lettering.IsProportional ? lettering.WidthOf(letter) : 0;
            if (pad > 0 || reach > width)
            {
                if (!lettering.IsProportional)
                    throw new InvalidDataException($"The mark of {accented} reaches past the lettering's cells of {width}.");
                if (reach > lettering.CellWidth)
                    lettering.Widen(reach);
                cell = Shifted(cell, lettering.CellWidth, height, pad, width);
                width = lettering.CellWidth;
                marked = [.. marked.Select(pixel => (pixel.X + pad, pixel.Y))];
                advance += pad;
            }

            if (lettering.IsProportional && advance > width)
            {
                lettering.Widen(advance);
                cell = Shifted(cell, advance, height, 0, width);
                width = advance;
            }

            look.Draw(cell, width, height, marked);
            lettering.Add(accented, cell, lettering.IsProportional ? advance : null);
        }
    }

    /// <summary><paramref name="cell"/>, <paramref name="from"/> wide, laid in a cell <paramref name="width"/> wide, moved <paramref name="shift"/> right.</summary>
    private static RgbaPixel[] Shifted(RgbaPixel[] cell, int width, int height, int shift, int from)
    {
        var moved = new RgbaPixel[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < from && x + shift < width; x++)
                moved[y * width + x + shift] = cell[y * from + x];
        }

        return moved;
    }

    /// <summary>
    /// <paramref name="cell"/> with its letter, from row <paramref name="top"/> to <paramref name="bottom"/>, made
    /// <paramref name="by"/> rows shorter by the rows <see cref="Shape.Rows"/> takes out; its top or its bottom kept.
    /// </summary>
    private static RgbaPixel[] Shortened(RgbaPixel[] cell, int width, int top, int bottom, int by, bool keepTop, Look look)
    {
        int rows = bottom - top + 1;
        if (by >= rows)
            throw new InvalidDataException($"A letter {rows} rows high cannot be made {by} rows shorter for its mark.");
        string[] texts = [.. Enumerable.Range(top, rows).Select(y => new string([.. Enumerable.Range(0, width).Select(x => look.IsShape(cell[y * width + x]) ? '#' : '.')]))];
        int[] kept = Shape.Rows(texts, rows - by);
        var shortened = (RgbaPixel[])cell.Clone();
        for (int y = top; y <= bottom; y++)
            shortened.AsSpan(y * width, width).Clear();
        int first = keepTop ? top : top + by;
        for (int index = 0; index < kept.Length; index++)
            cell.AsSpan((top + kept[index]) * width, width).CopyTo(shortened.AsSpan((first + index) * width, width));
        return shortened;
    }

    /// <summary>
    /// A lettering's look, read from the characters it has: which pixels draw a shape, the colour of each row of a shape
    /// and of its outline or shadow, the ways a shape is moved to make that outline or shadow, the style of the
    /// collection it matches, and where and how its letters lie.
    /// </summary>
    private sealed class Look
    {
        /// <summary>The ways, a pixel each, a shape may be moved to make its outline or shadow.</summary>
        private static readonly (int X, int Y)[] Neighbours = [(1, 0), (0, 1), (1, 1), (-1, 0), (0, -1), (-1, -1), (1, -1), (-1, 1)];

        private readonly Func<RgbaPixel, bool> _isShape;
        private readonly Dictionary<int, RgbaPixel> _shapeColours = [];
        private readonly Dictionary<int, RgbaPixel> _outlineColours = [];
        private readonly List<(int X, int Y)> _outline = [];

        /// <summary>
        /// How many pixels of its characters the outline, its shapes moved its ways, gets wrong: drawn where none is, none
        /// where one is, or moved off the cell.
        /// </summary>
        private int _outlineMisses;
        private readonly Dictionary<string, (LetteringStyle Style, int Across, int Down)> _matches = [];

        private Look(Lettering lettering, Func<RgbaPixel, bool> isShape)
        {
            Lettering = lettering;
            _isShape = isShape;
        }

        /// <summary>The lettering it is the look of.</summary>
        public Lettering Lettering { get; }

        /// <summary>The row its capitals' tops lie on, and how many rows high they are; no rows for a lettering of no letters.</summary>
        public int CapitalTop { get; private set; }

        /// <summary>How many rows high its capitals are.</summary>
        public int CapitalHeight { get; private set; }

        /// <summary>The column its letters begin at, in a cell of a letter as wide as it is.</summary>
        public int Left { get; private set; }

        /// <summary>How many pixels a letter as wide as it is leaves clear after its last.</summary>
        public int Gap { get; private set; }

        /// <summary>How wide its letters mostly are.</summary>
        public int LetterWidth { get; private set; }

        /// <summary>How wide its strokes mostly are.</summary>
        public int Stroke { get; private set; } = 1;

        /// <summary>How far its outline or shadow reaches to the right of a shape.</summary>
        public (int Right, int Down) Extents => (_outline.Count == 0 ? 0 : Math.Max(0, _outline.Max(way => way.X)), _outline.Count == 0 ? 0 : Math.Max(0, _outline.Max(way => way.Y)));

        /// <summary>Whether <paramref name="pixel"/> draws a shape.</summary>
        public bool IsShape(RgbaPixel pixel) => _isShape(pixel);

        /// <summary>The style of the collection its characters of <paramref name="kind"/> match, and how far from that style's cells its own lie.</summary>
        public (LetteringStyle Style, int Across, int Down)? MatchedStyle(string kind) => _matches.TryGetValue(kind, out var match) ? match : null;

        /// <summary>The shape <paramref name="cell"/> draws, where it lies in the cell; null where it draws none.</summary>
        public Shape? ShapeIn(RgbaPixel[] cell)
        {
            int width = Lettering.CellWidth, height = Lettering.CellHeight;
            var drawn = new bool[height, width];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                    drawn[y, x] = _isShape(cell[y * width + x]);
            }

            return Shape.OfOrNone(drawn);
        }

        /// <summary>A cell of <paramref name="drawn"/>, a shape where it lies, in this look.</summary>
        public RgbaPixel[] Render(bool[,] drawn, int width, int height)
        {
            var cell = new RgbaPixel[width * height];
            var marked = new List<(int X, int Y)>();
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (drawn[y, x])
                        marked.Add((x, y));
                }
            }

            Draw(cell, width, height, marked);
            return cell;
        }

        /// <summary>Draws the pixels <paramref name="marked"/> of a shape into <paramref name="cell"/> in this look, with their outline where the cell is clear.</summary>
        public void Draw(RgbaPixel[] cell, int width, int height, IReadOnlyList<(int X, int Y)> marked)
        {
            foreach ((int x, int y) in marked)
            {
                if (x >= 0 && x < width && y >= 0 && y < height)
                    cell[y * width + x] = Nearest(_shapeColours, y);
            }

            var drawn = new HashSet<(int, int)>(marked);
            foreach ((int x, int y) in marked)
            {
                foreach ((int acrossBy, int downBy) in _outline)
                {
                    int outX = x + acrossBy, outY = y + downBy;
                    if (outX >= 0 && outX < width && outY >= 0 && outY < height && !drawn.Contains((outX, outY)) && cell[outY * width + outX].A == 0)
                        cell[outY * width + outX] = Nearest(_outlineColours, outY);
                }
            }
        }

        /// <summary>The colour <paramref name="colours"/> give the row nearest <paramref name="row"/>, the upper of two as near.</summary>
        private static RgbaPixel Nearest(Dictionary<int, RgbaPixel> colours, int row)
        {
            if (colours.Count == 0)
                throw new InvalidDataException("A lettering's look gives no colour to draw in.");
            return colours.OrderBy(pair => Math.Abs(pair.Key - row)).ThenBy(pair => pair.Key).First().Value;
        }

        /// <summary>The look of <paramref name="lettering"/>.</summary>
        public static Look Of(Lettering lettering)
        {
            char[] characters = [.. lettering.Characters.Where(character => Letters.Contains(character) || Figures.Contains(character))];
            var colours = characters.SelectMany(character => lettering.CellOf(character)).Where(pixel => pixel.A != 0)
                .GroupBy(pixel => pixel).OrderByDescending(same => same.Count()).Select(same => same.Key).ToArray();

            // The ways a shape may be drawn: all its colours, one of them, or all but one.
            var rules = new List<Func<RgbaPixel, bool>> { pixel => pixel.A != 0 };
            foreach (RgbaPixel colour in colours)
            {
                rules.Add(pixel => pixel.A != 0 && pixel == colour);
                rules.Add(pixel => pixel.A != 0 && pixel != colour);
            }

            // The style and the way of drawing that match the most of its characters' shapes, pixel for pixel.
            (int Count, Func<RgbaPixel, bool> Rule)? best = null;
            var matches = new Dictionary<string, (LetteringStyle, int, int)>();
            foreach (string kind in (string[])[Letters, Figures])
            {
                char[] ofKind = [.. characters.Where(kind.Contains)];
                if (ofKind.Length == 0)
                    continue;
                (int Count, LetteringStyle Style, Func<RgbaPixel, bool> Rule, int Across, int Down)? kindBest = null;
                foreach (LetteringStyle style in LetteringStyles.Collection)
                {
                    foreach (Func<RgbaPixel, bool> rule in rules)
                    {
                        var probe = new Look(lettering, rule);
                        var places = new List<(int Across, int Down)>();
                        foreach (char character in ofKind)
                        {
                            if (style.ShapeOf(character) is { } styled && probe.ShapeIn(lettering.CellOf(character)) is { } own && own.SameAs(styled))
                                places.Add((own.Left - styled.Left, own.Top - styled.Top));
                        }

                        if (places.Count == 0 || (kindBest is { } known && places.Count <= known.Count))
                            continue;
                        (int across, int down) = places.GroupBy(place => place).OrderByDescending(same => same.Count()).First().Key;
                        kindBest = (places.Count, style, rule, across, down);
                    }
                }

                // A style is matched by most of the characters, two at least.
                if (kindBest is { } found && found.Count >= Math.Max(2, (ofKind.Length + 1) / 2))
                {
                    matches[kind] = (found.Style, found.Across, found.Down);
                    if (best is null || found.Count > best.Value.Count)
                        best = (found.Count, found.Rule);
                }
            }

            // A lettering no style matches draws its shapes in the colour that, moved a pixel some ways, best makes the
            // rest: the letters, whose outline or shadow the other colours are. The tiny lettering's shadow lies below
            // its letters and is enclosed by them in places, so lying beside the clear alone does not tell it (#4902).
            // Of colours that make the rest as well, the one that lies most within its letters, least beside the clear
            // around them: an outline lies all along the clear, the letter inside it; and of those, the commonest.
            Look look;
            if (best is not null || colours.Length == 0)
            {
                look = new Look(lettering, best?.Rule ?? (pixel => pixel.A != 0));
                look.Read(characters);
            }
            else
            {
                Look? fitted = null;
                foreach (RgbaPixel inside in colours.OrderBy(colour => BesideClear(lettering, characters, colour)))
                {
                    var probe = new Look(lettering, pixel => pixel.A != 0 && pixel == inside);
                    probe.Read(characters);
                    if (fitted is null || probe._outlineMisses < fitted._outlineMisses)
                        fitted = probe;
                }

                look = fitted!;
            }

            foreach ((string kind, (LetteringStyle, int, int) match) in matches)
                look._matches[kind] = match;
            return look;
        }

        /// <summary>
        /// The share of <paramref name="lettering"/>'s pixels of <paramref name="colour"/>, in its <paramref name="characters"/>,
        /// that lie beside a clear pixel or the edge of their cell, a pixel up, down, left or right.
        /// </summary>
        private static double BesideClear(Lettering lettering, char[] characters, RgbaPixel colour)
        {
            int width = lettering.CellWidth, height = lettering.CellHeight, all = 0, beside = 0;
            foreach (char character in characters)
            {
                RgbaPixel[] cell = lettering.CellOf(character);
                bool Clear(int x, int y) => x < 0 || x >= width || y < 0 || y >= height || cell[y * width + x].A == 0;
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        if (cell[y * width + x].A == 0 || cell[y * width + x] != colour)
                            continue;
                        all++;
                        if (Clear(x - 1, y) || Clear(x + 1, y) || Clear(x, y - 1) || Clear(x, y + 1))
                            beside++;
                    }
                }
            }

            return all == 0 ? 1 : (double)beside / all;
        }

        /// <summary>Reads the colours, the outline, the strokes and where letters lie from <paramref name="characters"/>.</summary>
        private void Read(char[] characters)
        {
            int width = Lettering.CellWidth, height = Lettering.CellHeight;
            var shapeVotes = new Dictionary<int, Dictionary<RgbaPixel, int>>();
            var outlineVotes = new Dictionary<int, Dictionary<RgbaPixel, int>>();
            var glyphs = new List<(bool[,] Shape, bool[,] Outline)>();
            foreach (char character in characters)
            {
                RgbaPixel[] cell = Lettering.CellOf(character);
                var shape = new bool[height, width];
                var outline = new bool[height, width];
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        RgbaPixel pixel = cell[y * width + x];
                        if (pixel.A == 0)
                            continue;
                        bool isShape = _isShape(pixel);
                        (isShape ? shape : outline)[y, x] = true;
                        Dictionary<int, Dictionary<RgbaPixel, int>> votes = isShape ? shapeVotes : outlineVotes;
                        if (!votes.TryGetValue(y, out Dictionary<RgbaPixel, int>? row))
                            votes[y] = row = [];
                        row[pixel] = row.GetValueOrDefault(pixel) + 1;
                    }
                }

                glyphs.Add((shape, outline));
            }

            foreach ((int row, Dictionary<RgbaPixel, int> votes) in shapeVotes)
                _shapeColours[row] = votes.OrderByDescending(vote => vote.Value).First().Key;
            foreach ((int row, Dictionary<RgbaPixel, int> votes) in outlineVotes)
                _outlineColours[row] = votes.OrderByDescending(vote => vote.Value).First().Key;

            // The outline is the shape moved some of a pixel's ways: those that make it most like the outlines drawn.
            int Wrong(IReadOnlyList<(int X, int Y)> ways)
            {
                int wrong = 0;
                foreach ((bool[,] shape, bool[,] outline) in glyphs)
                {
                    for (int y = 0; y < height; y++)
                    {
                        for (int x = 0; x < width; x++)
                        {
                            bool made = !shape[y, x] && ways.Any(way => x - way.X >= 0 && x - way.X < width && y - way.Y >= 0 && y - way.Y < height && shape[y - way.Y, x - way.X]);
                            if (made != outline[y, x])
                                wrong++;
                        }
                    }
                }

                return wrong;
            }

            if (outlineVotes.Count > 0)
            {
                int wrongNow = Wrong(_outline);
                while (true)
                {
                    (int X, int Y)? better = null;
                    foreach ((int X, int Y) way in Neighbours.Where(way => !_outline.Contains(way)))
                    {
                        int wrong = Wrong([.. _outline, way]);
                        if (wrong < wrongNow)
                            (wrongNow, better) = (wrong, way);
                    }

                    if (better is not { } chosen)
                        break;
                    _outline.Add(chosen);
                }

                // An outline moved off the cell is one no character could show: as wrong as one drawn where none is.
                int offCell = 0;
                foreach ((bool[,] shape, _) in glyphs)
                {
                    for (int y = 0; y < height; y++)
                    {
                        for (int x = 0; x < width; x++)
                        {
                            if (shape[y, x])
                                offCell += _outline.Count(way => x + way.X < 0 || x + way.X >= width || y + way.Y < 0 || y + way.Y >= height);
                        }
                    }
                }

                _outlineMisses = wrongNow + offCell;
            }

            // Where the letters lie and how big they are, as most of them do.
            var letterShapes = characters.Where(character => Letters.Contains(character)).Select(character => ShapeIn(Lettering.CellOf(character))).OfType<Shape>().ToList();
            var shapes = characters.Select(character => ShapeIn(Lettering.CellOf(character))).OfType<Shape>().ToList();
            if (letterShapes.Count > 0)
            {
                CapitalTop = Commonest(letterShapes.Select(shape => shape.Top));
                CapitalHeight = Commonest(letterShapes.Select(shape => shape.Height));
                LetterWidth = Commonest(letterShapes.Select(shape => shape.Width));
                Stroke = Commonest(letterShapes.SelectMany(Runs));
            }

            if (shapes.Count > 0)
                Left = Commonest(shapes.Select(shape => shape.Left));
            if (Lettering.IsProportional)
            {
                Gap = Commonest(characters.Select(character => (character, ShapeIn(Lettering.CellOf(character))))
                    .Where(pair => pair.Item2 is not null)
                    .Select(pair => Lettering.WidthOf(pair.character) - (pair.Item2!.Left + pair.Item2.Width + Extents.Right)));
            }
        }

        /// <summary>The lengths of the runs of a shape's rows, a stroke's width across each.</summary>
        private static IEnumerable<int> Runs(Shape shape)
        {
            for (int y = 0; y < shape.Height; y++)
            {
                int run = 0;
                for (int x = 0; x <= shape.Width; x++)
                {
                    if (x < shape.Width && shape[x, y])
                    {
                        run++;
                        continue;
                    }

                    if (run > 0)
                        yield return run;
                    run = 0;
                }
            }
        }

        /// <summary>The commonest of <paramref name="values"/>, the least of those as common.</summary>
        private static int Commonest(IEnumerable<int> values) =>
            values.GroupBy(value => value).OrderByDescending(same => same.Count()).ThenBy(same => same.Key).Select(same => same.Key).DefaultIfEmpty(0).First();
    }
}
