using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;

namespace Engine.World;

/// <summary>
/// How light meets a room's solid terrain (the experiment of #3999), worked out from the terrain's pixels lit as rock
/// (<see cref="Terrain.SolidPixels"/>) and those that stop light (<see cref="Terrain.BlockingPixels"/>), whatever stops
/// Samus among them. Every pixel lit as rock has its distance to the nearest open one measured once, for how deep into
/// rock each pixel lies (<see cref="Depth"/>, over which the light on the rock fades to nothing <see cref="Reach"/>
/// pixels in: <see cref="TerrainLight"/>). Light is stopped two ways: by the outline of the rock at least that deep,
/// casting from either side, so it goes no further into rock than it is seen to; and by the outline of what stops light,
/// casting only on its far side, so light that has gone into it stops where it would come out again: nothing beyond a
/// thin wall, a step, a block's corner or a statue is lit. Each outline is traced whole, a loop or, where it meets the room's edge, a line, and is
/// cast as a few occluders, lengths of it of at most <see cref="MostCorners"/> corners: a room has a few dozen, not
/// thousands, as each occluder keeps buffers of its own on the graphics card and each light draws every occluder near
/// it into its shadows every update. Its terrain makes it and has it follow its tiles; it follows them only when which
/// tiles are solid changes (a slope's shape never does), not each time a block's picture steps, and then only where its
/// rock changed: the room is kept in square patches (<see cref="PatchSize"/>), the depth is measured again about each
/// patch whose rock changed, and the outlines of each patch whose outlines changed are traced again, its occluders
/// alone made anew (<see cref="Follow"/>). Presentation alone: nothing of play reads it. The terrain of a room made ready
/// ahead of its entering has it built whole on a worker thread (<see cref="Follow"/> told <c>later</c>), its occluders
/// and depth made once the room is entered (<see cref="Finish"/>, #4938).
/// </summary>
public partial class TerrainShadows : Node2D
{
    /// <summary>How deep into rock light reaches, in pixels: the light on rock fades to nothing over it.</summary>
    public const int Reach = 8;

    /// <summary>
    /// How deep into rock each of the room's pixels lies, as a share of <see cref="Reach"/> (none in the open, all of
    /// it from <see cref="Reach"/> in), one texel a pixel.
    /// </summary>
    public ImageTexture? Depth { get; private set; }

    /// <summary>The terrain whose solid pixels cast the shadows.</summary>
    internal Terrain? Of { get; set; }

    /// <summary>
    /// Its occluders' outlines, as numbers: told each patch's as the patch is cast, for the light's fields, which make
    /// their lights' shadows from them themselves (<see cref="LightFields"/>, #4737).
    /// </summary>
    internal ShadowOutlines Outlines { get; }

    /// <summary>The light of the room it is in, which its outlines are among what casts in; none in no room.</summary>
    private WorldLight? _castsIn;

    public TerrainShadows() => Outlines = new ShadowOutlines(this);

    /// <inheritdoc/>
    public override void _EnterTree() => SetProcess(true);

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        // Once, on its first frame in the game: its outlines are among what casts in its room. A terrain in no room has
        // no session to cast in.
        SetProcess(false);
        if (GetParent()?.GetParent() is not Room room)
            return;
        _castsIn = room.Session.Light;
        _castsIn.Cast(Outlines);
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        _castsIn?.CastNoMore(Outlines);
        _castsIn = null;

        // A build left to a worker is waited for, and what it worked out let go of: built again whole if it comes back.
        if (_building is { } building)
        {
            _building = null;
            building.GetAwaiter().GetResult();
            _solid = null;
        }
    }

    /// <summary>Which tiles were lit as rock, and which stopped light, when it was last built, row by row; none before the first time.</summary>
    private bool[] _built = [], _builtBlocking = [];

    /// <summary>
    /// The picture each tile is lit as, as last followed (<see cref="Terrain.PictureLitAt"/>): what an open tile covers its
    /// open pixels with (<see cref="Terrain.CoverAt"/>) and where a solid tile's black outline lies
    /// (<see cref="Terrain.OutlinePixels"/>) follow from it.
    /// </summary>
    private string[] _builtPictures = [];

    /// <summary>The terrain's tile changes when it was last followed (<see cref="Terrain.TileChanges"/>).</summary>
    private int _tileChanges = -1;

    /// <summary>The tiles found changed as it follows the terrain, by their place row by row; and those whose outline is worked out again.</summary>
    private readonly List<int> _changed = [];
    private bool[] _outlinedAgain = [];


    /// <summary>
    /// The room's open pixels something is drawn on in front of the room's things, a tile Samus passes through (#4391): the rock's face against them
    /// is no outline, as a face against more rock is not, though light passes them.
    /// </summary>
    private bool[] _covered = [];

    /// <summary>
    /// The rock's black outline against the open room (<see cref="Terrain.OutlinePixels"/>, #4396): taken as the open,
    /// as on the cartridge it shows as the black behind the room, so the air glows over it as over the air beside it
    /// and the rock's face lies within it.
    /// </summary>
    private bool[] _outline = [];

    /// <summary>
    /// The room's solid pixels as light meets them when it was last built, row by row; the room's width and height in
    /// pixels; and, for each of its pixels, how deep into rock it lies (<see cref="Depth"/>'s bytes), whether it lies at
    /// least <see cref="Reach"/> deep, and whether it is solid or an open speck shut within rock
    /// (<see cref="ShutSpecks"/>): the two outlines' pixels.
    /// </summary>
    private bool[]? _solid;
    private int _width, _height;

    /// <summary>The room's pixels that stop light going on past them when it was last built, row by row (<see cref="Terrain.BlockingPixels"/>).</summary>
    private bool[] _blocking = [];
    /// <summary>
    /// How deep into rock each pixel of the room lies, row by row: the bytes <see cref="Depth"/> is given, kept here as
    /// they are measured. The renderer the checks run under keeps no update of a texture, so they read these.
    /// </summary>
    internal byte[] DepthBytes { get; private set; } = [];
    private bool[] _deep = [], _shut = [];

    /// <summary>The occluders cast by each patch's outlines, patch by patch, row by row.</summary>
    private List<LightOccluder2D>[] _patches = [];
    private int _patchColumns;

    /// <summary>
    /// The work of a whole build left to a worker thread (<see cref="Build"/>), each patch's outlines traced; none when
    /// no build is left to one.
    /// </summary>
    private Task<List<(Vector2[] Points, bool Closed, OccluderPolygon2D.CullModeEnum Cull)>[]>? _building;

    /// <summary>Whether it has been built: what light meets is known.</summary>
    internal bool IsBuilt => _solid is not null && _building is null;

    /// <summary>
    /// Whether light meets rock at <paramref name="at"/>, a point on the canvas: the pixel of the room under it stops light,
    /// as the shadows were last built and as they are turned now. Past the room's edges is rock.
    /// </summary>
    internal bool StopsLightAt(Vector2 at)
    {
        bool[] solid = !IsBuilt ? throw new InvalidOperationException("The terrain's shadows are asked about light before they are built.") : _blocking;
        Vector2 local = ToLocal(at);
        int x = Mathf.FloorToInt(local.X), y = Mathf.FloorToInt(local.Y);
        return x < 0 || y < 0 || x >= _width || y >= _height || solid[y * _width + x];
    }

    /// <summary>
    /// Follows the tiles as they are now, if which of them are solid has changed: the first time, or when the room's size
    /// changes, built whole; after, only where its rock changed. A block broken in the Wrecked Ship's main shaft had its
    /// shadows built again whole, 50 to 140 ms of the update it broke on (#4326). Told the tiles that may have changed,
    /// <paramref name="only"/>, it looks at those alone; at every tile for null: Speed Booster Hall looked at all 6,144
    /// of its tiles each update its spikes moved (#4577). Built whole the first time and told <paramref name="later"/>,
    /// it leaves the work to a worker thread, to be finished by <see cref="Finish"/>; a build left so is finished first.
    /// </summary>
    public void Follow(IReadOnlyCollection<(int Row, int Column)>? only = null, bool later = false)
    {
        Finish();
        Terrain tiles = Of ?? throw new InvalidOperationException("The terrain's shadows have no terrain.");
        int columns = tiles.Columns, count = tiles.Rows * columns;
        int width = tiles.WidthInPixels, height = tiles.HeightInPixels;

        // Its tiles changed in place, or the room's size, the room's pixels are worked out whole; otherwise only those of
        // the tiles whose rock or picture changed, an animated tile's every step having worked out the whole room's (#4439).
        bool whole = _solid is null || width != _width || height != _height || tiles.TileChanges != _tileChanges || _built.Length != count;
        if (_built.Length != count)
            (_built, _builtBlocking, _builtPictures, _outlinedAgain) = (new bool[count], new bool[count], new string[count], new bool[count]);
        _changed.Clear();
        foreach ((int row, int column) in whole || only is null ? tiles.AllTiles() : only)
        {
            int tile = row * columns + column;
            bool casts = tiles.CastsShadow(row, column), blocks = tiles.BlocksLight(row, column);
            string picture = tiles.PictureLitAt(row, column);
            if (casts == _built[tile] && blocks == _builtBlocking[tile] && picture == _builtPictures[tile])
                continue;
            (_built[tile], _builtBlocking[tile], _builtPictures[tile]) = (casts, blocks, picture);
            _changed.Add(tile);
        }

        if (!whole && _changed.Count == 0)
            return;
        _tileChanges = tiles.TileChanges;
        if (!whole)
        {
            FollowTiles(tiles, columns);
            return;
        }

        (bool[] solid, bool[] blocking, bool[] covered) = (tiles.SolidPixels(), tiles.BlockingPixels(), tiles.CoveredPixels());
        bool[] outline = tiles.OutlinePixels(solid, covered);
        if (_solid is { } was && width == _width && height == _height)
        {
            // The room's pixels as they were are the arrays it had: each patch is looked at against them.
            var before = new Before(new Rect2I(0, 0, _width, _height), was, _blocking, _covered, _outline);
            (_solid, _blocking, _covered, _outline) = (solid, blocking, covered, outline);
            Change([.. Enumerable.Range(0, _patches.Length).Select(patch => (PatchArea(patch), before))], everything: true);
        }
        else
        {
            Build(solid, blocking, covered, outline, width, height, later);
        }
    }

    /// <summary>
    /// Finishes the build left to a worker thread, if one is (<see cref="Follow"/> told <c>later</c>): waits for its work,
    /// and makes its depth and every patch's occluders.
    /// </summary>
    internal void Finish()
    {
        if (_building is not { } building)
            return;
        _building = null;
        Cast(building.GetAwaiter().GetResult());
    }

    /// <summary>
    /// Follows the tiles found changed alone: the room's pixels about them kept as they were (<see cref="ChangedArea"/>),
    /// then their pixels, and those of the tiles beside them that read them, written again in place. The room's four
    /// arrays of pixels were copied whole for each follow, 13 million bytes for the Dachora room, at each block a power
    /// bomb's blast broke (#4582).
    /// </summary>
    private void FollowTiles(Terrain tiles, int columns)
    {
        List<(Rect2I Part, Before Was)> parts = [.. ChangedArea(tiles.TileSize, columns).Select(area => (area, Keep(area)))];
        bool[] solid = _solid!;
        foreach (int tile in _changed)
        {
            tiles.WriteBlockingPixels(tile / columns, tile % columns, _blocking);
            tiles.WriteCoveredPixels(tile / columns, tile % columns, _covered);
        }

        // A solid tile's pixels lit as rock read whether the tiles beside it stop light (Terrain.SolidPixels): they are
        // worked out again for each tile changed and the four beside it.
        Array.Clear(_outlinedAgain);
        foreach (int tile in _changed)
        {
            int row = tile / columns, column = tile % columns;
            foreach ((int down, int across) in (ReadOnlySpan<(int, int)>)[(row, column), (row - 1, column), (row + 1, column), (row, column - 1), (row, column + 1)])
            {
                if (down < 0 || down >= tiles.Rows || across < 0 || across >= columns || _outlinedAgain[down * columns + across])
                    continue;
                _outlinedAgain[down * columns + across] = true;
                tiles.WriteSolidPixels(down, across, solid);
            }
        }

        // A tile's outline reads the pixels about its own: it is worked out again for each tile changed and those beside it.
        Array.Clear(_outlinedAgain);
        foreach (int tile in _changed)
        {
            int row = tile / columns, column = tile % columns;
            for (int down = Math.Max(0, row - 1); down <= Math.Min(tiles.Rows - 1, row + 1); down++)
            {
                for (int across = Math.Max(0, column - 1); across <= Math.Min(columns - 1, column + 1); across++)
                {
                    if (_outlinedAgain[down * columns + across])
                        continue;
                    _outlinedAgain[down * columns + across] = true;
                    tiles.WriteOutlinePixels(down, across, solid, _covered, _outline);
                }
            }
        }

        Change(parts, everything: false);
    }

    /// <summary>
    /// The room's pixels in <paramref name="Area"/> as they were before a follow changed them: its solid, blocking, covered
    /// and outline pixels, row by row across it.
    /// </summary>
    private sealed record Before(Rect2I Area, bool[] Solid, bool[] Blocking, bool[] Covered, bool[] Outline);

    /// <summary>The room's pixels in <paramref name="area"/> as they are now, copied (<see cref="Before"/>).</summary>
    private Before Keep(Rect2I area)
    {
        bool[] Copy(bool[] pixels)
        {
            var kept = new bool[area.Size.X * area.Size.Y];
            for (int y = 0; y < area.Size.Y; y++)
                Array.Copy(pixels, (area.Position.Y + y) * _width + area.Position.X, kept, y * area.Size.X, area.Size.X);
            return kept;
        }

        return new Before(area, Copy(_solid!), Copy(_blocking), Copy(_covered), Copy(_outline));
    }

    /// <summary>
    /// The rectangles of the room's pixels a follow of only some tiles can have changed: each tile changed and the tiles
    /// beside it, whose pixels lit as rock and outlines were worked out again with it, those that meet or touch made one
    /// rectangle about them both, so that no pixel is measured again twice. A row of spikes turning together is one.
    /// </summary>
    private List<Rect2I> ChangedArea(int size, int columns)
    {
        var room = new Rect2I(0, 0, _width, _height);
        List<Rect2I> areas = [.. _changed.Select(tile => new Rect2I((tile % columns - 1) * size, (tile / columns - 1) * size, 3 * size, 3 * size).Intersection(room))];
        for (int area = 0; area < areas.Count; area++)
        {
            for (int other = area + 1; other < areas.Count; other++)
            {
                if (!areas[area].Grow(1).Intersects(areas[other]))
                    continue;
                areas[area] = areas[area].Merge(areas[other]);
                areas.RemoveAt(other);
                // What it now takes in may meet those already passed over.
                other = area;
            }
        }

        return areas;
    }

    /// <summary>The side of the square patches the room is kept in, in pixels.</summary>
    private const int PatchSize = 256;

    /// <summary>
    /// How far from a pixel of rock that changes the depth can change, in pixels: the depth is all of it from
    /// <see cref="Reach"/> and a half in (the last of <see cref="DepthLevels"/>), a distance from the open no nearer
    /// than that many pixels.
    /// </summary>
    private const int DepthReach = (3 * Reach + 2 + 2) / 3;

    /// <summary>
    /// Builds it whole from the room's pixels lit as rock, those that stop light and the open ones drawn on: its depth, its
    /// outlines' pixels and every patch's occluders; the pixels' work left to a worker thread for <paramref name="later"/>,
    /// the depth and the occluders made once it is finished (<see cref="Finish"/>).
    /// </summary>
    private void Build(bool[] solid, bool[] blocking, bool[] covered, bool[] outline, int width, int height, bool later)
    {
        // The occluders are its own, and nothing holds one taken out of the tree: each is freed at once, not at a frame's
        // end, which a movie played in one call never reaches (#4443).
        foreach (Node old in GetChildren())
        {
            RemoveChild(old);
            old.Free();
        }

        Outlines.Forget();
        (_solid, _blocking, _covered, _outline, _width, _height) = (solid, blocking, covered, outline, width, height);
        (DepthBytes, _deep) = (new byte[width * height], new bool[width * height]);
        _patchColumns = (width + PatchSize - 1) / PatchSize;
        _patches = new List<LightOccluder2D>[_patchColumns * ((height + PatchSize - 1) / PatchSize)];
        if (later)
            _building = Task.Run(Measured);
        else
            Cast(Measured());
    }

    /// <summary>
    /// The pixels' work of a whole build: the depth, the shut specks and each patch's outlines traced. Worked out side by
    /// side, each part writing only its own: the depth in bands of rows, each read as far again about it as a patch's is
    /// when it changes (<see cref="Measure"/>), and the specks beside it, then the patches. Building a room's shadows was
    /// most of the time it took to come in, on the one update (#4439). It reads and writes the room's arrays alone, and
    /// no node, so a worker thread can do it.
    /// </summary>
    private List<(Vector2[] Points, bool Closed, OccluderPolygon2D.CullModeEnum Cull)>[] Measured()
    {
        (int width, int height, bool[] blocking) = (_width, _height, _blocking);
        var shut = new bool[width * height];
        int bands = (height + PatchSize - 1) / PatchSize;
        Parallel.For(0, bands + 1, band =>
        {
            if (band == bands)
                ShutSpecks(blocking, shut, new Rect2I(0, 0, width, height), retrace: null);
            else
                Measure(new Rect2I(0, band * PatchSize, width, Math.Min(PatchSize, height - band * PatchSize)), retrace: null);
        });
        _shut = shut;
        var traced = new List<(Vector2[] Points, bool Closed, OccluderPolygon2D.CullModeEnum Cull)>[_patches.Length];
        Parallel.For(0, traced.Length, patch => traced[patch] = Trace(patch));
        return traced;
    }

    /// <summary>Makes, of a whole build's pixels' work (<see cref="Measured"/>), the depth and every patch's occluders: nodes, made here alone.</summary>
    private void Cast(List<(Vector2[] Points, bool Closed, OccluderPolygon2D.CullModeEnum Cull)>[] traced)
    {
        Depth = ImageTexture.CreateFromImage(Image.CreateFromData(_width, _height, false, Image.Format.R8, DepthBytes));
        for (int patch = 0; patch < _patches.Length; patch++)
        {
            _patches[patch] = [];
            CastAll(patch, traced[patch], _patches[patch]);
        }
    }

    /// <summary>
    /// Follows the room's pixels, now as they are, where they changed: in each of <paramref name="parts"/>, from how it was
    /// (<see cref="Before"/>), the depth measured again about it where its rock or drawing changed, the specks found again
    /// about it where what stops light changed, and each patch whose outlines' pixels changed, or those beside them,
    /// outlined again. The same, to the pixel and the edge, as built whole. The parts are every patch, as
    /// <paramref name="everything"/> has it where the room was worked out afresh, or the only places the pixels can have
    /// changed: Speed Booster Hall's spikes, turning every 8th update, measured again whole patches of rock a quarter of
    /// the room wide, and found the whole room's specks again, though nothing that stops light had changed (#4577).
    /// </summary>
    private void Change(IReadOnlyList<(Rect2I Part, Before Was)> parts, bool everything)
    {
        var retrace = new bool[_patches.Length];
        Rect2I room = new(0, 0, _width, _height);
        bool Differs(bool[] before, Rect2I beforeArea, bool[] now, Rect2I area)
        {
            for (int y = area.Position.Y; y < area.End.Y; y++)
            {
                ReadOnlySpan<bool> was = before.AsSpan((y - beforeArea.Position.Y) * beforeArea.Size.X + area.Position.X - beforeArea.Position.X, area.Size.X);
                if (!was.SequenceEqual(now.AsSpan(y * _width + area.Position.X, area.Size.X)))
                    return true;
            }

            return false;
        }

        bool measured = false;
        var stopsChanged = new List<Rect2I>();
        foreach ((Rect2I part, Before was) in parts)
        {
            if (Differs(was.Solid, was.Area, _solid!, part) || Differs(was.Covered, was.Area, _covered, part) || Differs(was.Outline, was.Area, _outline, part))
            {
                Measure(part.Grow(DepthReach).Intersection(room), retrace);
                measured = true;
            }

            if (everything || Differs(was.Blocking, was.Area, _blocking, part))
                stopsChanged.Add(part);
        }

        // The depth is given to the lights again only when some of it was measured: the whole room's, every update a
        // tile turns that changes none of it, was the awakened Wrecked Ship's main shaft's three million bytes (#4590).
        if (measured)
            Depth!.Update(Image.CreateFromData(_width, _height, false, Image.Format.R8, DepthBytes));

        // A speck lies wholly within LargestSpeck of any pixel of it, so a change of what stops light makes
        // or ends specks only so near it: they are found again there, the whole room's no longer at each block broken
        // (#4582).
        if (everything)
            ShutSpecks(_blocking, _shut, room, retrace);
        else
        {
            foreach (Rect2I part in stopsChanged)
                ShutSpecks(_blocking, _shut, part.Grow(1).Intersection(room), retrace);
        }

        for (int patch = 0; patch < _patches.Length; patch++)
        {
            if (retrace[patch])
                Outline(patch);
        }
    }

    /// <summary>
    /// Measures how deep into rock each pixel of <paramref name="area"/> lies, reading the room as far again about it
    /// (<see cref="DepthReach"/>: no nearer open pixel changes what it reads), and keeps its depth and whether it lies
    /// deep; marking in <paramref name="retrace"/>, if given, each patch whose deep pixels changed, or beside them.
    /// </summary>
    private void Measure(Rect2I area, bool[]? retrace)
    {
        Rect2I read = area.Grow(DepthReach).Intersection(new Rect2I(0, 0, _width, _height));
        bool[] solid = _solid!;
        bool[] outline = _outline;
        int[] apart = Apart(solid, _covered, outline, _width, read);

        // Plain numbers and arrays, read once: the first build of a room runs before the runtime has worked its code
        // over, and a property read for each pixel was a call for each, most of a large room's build.
        (int left, int top, int right, int bottom) = (area.Position.X, area.Position.Y, area.End.X, area.End.Y);
        (int readLeft, int readTop, int readWidth, int width) = (read.Position.X, read.Position.Y, read.Size.X, _width);
        (byte[] depth, bool[] deeps, byte[] levels) = (DepthBytes, _deep, DepthLevels);
        for (int y = top; y < bottom; y++)
        {
            int row = y * width, readRow = (y - readTop) * readWidth - readLeft;
            for (int x = left; x < right; x++)
            {
                // An open pixel drawn on is no rock, nor is the rock's black outline against the open: only the
                // rock's own pixels take a depth.
                int distance = solid[row + x] && !outline[row + x] ? Math.Min(apart[readRow + x], levels.Length - 1) : 0;
                depth[row + x] = levels[distance];

                // Rock at least so deep stops light from going on through it, from either side; the rock's outline stops
                // what has gone into the rock where it would come out again.
                bool deep = distance >= Reach * 3;
                if (deeps[row + x] == deep)
                    continue;
                deeps[row + x] = deep;
                if (retrace is not null)
                    MarkAround(x, y, retrace);
            }
        }
    }

    /// <summary>
    /// Marks the patch of the pixel at (<paramref name="x"/>, <paramref name="y"/>), and any beside it that it touches: an
    /// edge of the outline of a pixel of a patch is where its neighbour differs, in that patch or the next.
    /// </summary>
    private void MarkAround(int x, int y, bool[] retrace)
    {
        int rows = _patches.Length / _patchColumns;
        for (int row = Math.Max(0, (y - 1) / PatchSize); row <= Math.Min(rows - 1, (y + 1) / PatchSize); row++)
        {
            for (int column = Math.Max(0, (x - 1) / PatchSize); column <= Math.Min(_patchColumns - 1, (x + 1) / PatchSize); column++)
                retrace[row * _patchColumns + column] = true;
        }
    }

    /// <summary>The pixels of a patch, within the room.</summary>
    private Rect2I PatchArea(int patch)
    {
        int left = patch % _patchColumns * PatchSize, top = patch / _patchColumns * PatchSize;
        return new Rect2I(left, top, Math.Min(PatchSize, _width - left), Math.Min(PatchSize, _height - top));
    }

    /// <summary>
    /// Casts a patch's outlines again: the edges of its own pixels, of its deep rock and of its rock less its specks, as
    /// lines that end where the patch does, the next patch's edges going on from there; its old occluders let go.
    /// </summary>
    private void Outline(int patch)
    {
        List<LightOccluder2D> occluders = _patches[patch];
        foreach (LightOccluder2D old in occluders)
        {
            RemoveChild(old);
            old.Free();
        }

        occluders.Clear();
        CastAll(patch, Trace(patch), occluders);
    }

    /// <summary>
    /// A patch's outlines, each with how it casts: the edges of its deep rock, casting either way, and of its rock less its
    /// specks, casting on the far side. Read alone of the room's pixels, so patches are traced side by side.
    /// </summary>
    private List<(Vector2[] Points, bool Closed, OccluderPolygon2D.CullModeEnum Cull)> Trace(int patch)
    {
        Rect2I area = PatchArea(patch);
        return
        [
            .. Contours(_deep, _width, _height, area).Select(line => (line.Points, line.Closed, OccluderPolygon2D.CullModeEnum.Disabled)),
            .. Contours(_shut, _width, _height, area).Select(line => (line.Points, line.Closed, FarSide)),
        ];
    }

    /// <summary>
    /// Casts every outline of <paramref name="lines"/>, each as it casts, kept in <paramref name="into"/>, as all that
    /// the patch <paramref name="patch"/> casts; and tells its outlines what each occluder made holds.
    /// </summary>
    private void CastAll(int patch, List<(Vector2[] Points, bool Closed, OccluderPolygon2D.CullModeEnum Cull)> lines, List<LightOccluder2D> into)
    {
        var told = new List<ShadowOutlines.Line>();
        foreach ((Vector2[] points, bool closed, OccluderPolygon2D.CullModeEnum cull) in lines)
            Cast(points, closed, cull, into, told);
        Outlines.Tell(patch, told);
    }

    /// <summary>
    /// How deep each distance from the open lies (<see cref="Apart"/>, in thirds of a pixel), as a share of
    /// <see cref="Reach"/> in bytes, the last for every distance from it on: all of it from <see cref="Reach"/> and a half
    /// in. Worked out once, not for each of a room's pixels every time its shadows are built (#4326).
    /// </summary>
    private static readonly byte[] DepthLevels =
        [.. Enumerable.Range(0, 3 * Reach + 3).Select(apart => (byte)Math.Round(Math.Clamp((apart / 3f - 0.5f) / Reach, 0f, 1f) * 255))];

    /// <summary>The largest open speck within rock, in pixels, that the rock's outline leaves out.</summary>
    private const int LargestSpeck = 64;

    /// <summary>
    /// Writes into <paramref name="shut"/>, the room's, row by row, <paramref name="solid"/> with every open speck shut that
    /// lies wholly within rock and is no larger than <see cref="LargestSpeck"/>: the holes of a dithered tile, drawn only
    /// where its pixels are (the Green Bubbles Missile Room's bubbles). Each was an outline of its own, nearly two thousand
    /// in a room, each drawn again for every light casting shadows about it every frame; light reaches into none of them to
    /// be seen. It writes the pixels of <paramref name="near"/> and of every open place that touches it, reading the room
    /// as far again about it as the largest speck reaches; marking in <paramref name="retrace"/>, if given, each patch
    /// where a pixel changed, or beside it.
    /// </summary>
    private void ShutSpecks(bool[] solid, bool[] shut, Rect2I near, bool[]? retrace)
    {
        int width = _width;
        Rect2I window = near.Grow(LargestSpeck + 1).Intersection(new Rect2I(0, 0, _width, _height));
        (int left, int top, int right, int bottom) = (window.Position.X, window.Position.Y, window.End.X, window.End.Y);

        // The open pixels in runs along each row, and the runs that touch in the row above joined into one open place,
        // side by side and up and down as a pixel's neighbours are: a room's open places found from its runs, a few
        // thousand, not by visiting each of its millions of open pixels in turn (#4326).
        var runs = new List<(int Row, int From, int To)>();
        var joined = new List<int>();
        int Place(int run)
        {
            while (joined[run] != run)
                run = joined[run] = joined[joined[run]];
            return run;
        }

        int above = 0;
        for (int y = top; y < bottom; y++)
        {
            int row = y * width, first = runs.Count, x = left;
            while (x < right)
            {
                if (solid[row + x])
                {
                    x++;
                    continue;
                }

                int from = x;
                while (x < right && !solid[row + x])
                    x++;
                joined.Add(runs.Count);
                runs.Add((y, from, x));
            }

            // Each run joins every run of the row above that it lies beside.
            int over = above;
            for (int run = first; run < runs.Count; run++)
            {
                (_, int from, int to) = runs[run];
                while (over < first && runs[over].To <= from)
                    over++;
                for (int other = over; other < first && runs[other].From < to; other++)
                {
                    int a = Place(run), b = Place(other);
                    if (a != b)
                        joined[Math.Max(a, b)] = Math.Min(a, b);
                }
            }

            above = first;
        }

        // How large each open place is, whether it reaches the edge of what was read (one larger than a speck does, from
        // the near area, and one at the room's edge), and whether it touches the near area.
        var size = new int[runs.Count];
        var reachesEdge = new bool[runs.Count];
        var touches = new bool[runs.Count];
        for (int run = 0; run < runs.Count; run++)
        {
            (int y, int from, int to) = runs[run];
            int place = Place(run);
            size[place] += to - from;
            reachesEdge[place] |= y == top || y == bottom - 1 || from == left || to == right;
            touches[place] |= y >= near.Position.Y && y < near.End.Y && from < near.End.X && to > near.Position.X;
        }

        void Set(int y, int from, int to, bool value)
        {
            if (retrace is null)
            {
                Array.Fill(shut, value, y * width + from, to - from);
                return;
            }

            for (int x = from; x < to; x++)
            {
                if (shut[y * width + x] == value)
                    continue;
                shut[y * width + x] = value;
                MarkAround(x, y, retrace);
            }
        }

        // The near area's rock, then every open place touching it: shut where it is a speck, open where it is not.
        for (int y = near.Position.Y; y < near.End.Y; y++)
        {
            int x = near.Position.X;
            while (x < near.End.X)
            {
                if (!solid[y * width + x])
                {
                    x++;
                    continue;
                }

                int from = x;
                while (x < near.End.X && solid[y * width + x])
                    x++;
                Set(y, from, x, true);
            }
        }

        for (int run = 0; run < runs.Count; run++)
        {
            int place = Place(run);
            if (!touches[place])
                continue;
            (int y, int from, int to) = runs[run];
            Set(y, from, to, size[place] <= LargestSpeck && !reachesEdge[place]);
        }
    }

    /// <summary>
    /// Every pixel of <paramref name="window"/>'s distance to the nearest open pixel within it that nothing is drawn on
    /// (<paramref name="covered"/>), in thirds of a pixel (a step across or down three, a step slantwise four, close to
    /// the true distance), row by row across the window: none in the open. Past the window's edges is solid.
    /// </summary>
    private static int[] Apart(bool[] solid, bool[] covered, bool[] outline, int roomWidth, Rect2I window)
    {
        int width = window.Size.X, height = window.Size.Y;
        // Past the room's edges is solid, as far as can be: each pass reads only what lies within the room. Plain loops
        // over the room's every pixel, without a call for each neighbour: a large room's shadows were built in a quarter
        // of a second on the update the room came in, a hitch at every door.
        const int Far = int.MaxValue / 2;
        var apart = new int[width * height];
        for (int y = 0; y < height; y++)
        {
            int from = (window.Position.Y + y) * roomWidth + window.Position.X;
            for (int x = 0; x < width; x++)
                apart[y * width + x] = (solid[from + x] && !outline[from + x]) || covered[from + x] ? Far : 0;
        }

        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                int i = row + x;
                int best = apart[i];
                if (best == 0)
                    continue;
                if (x > 0 && apart[i - 1] + 3 < best)
                    best = apart[i - 1] + 3;
                if (y > 0)
                {
                    int above = i - width;
                    if (apart[above] + 3 < best)
                        best = apart[above] + 3;
                    if (x > 0 && apart[above - 1] + 4 < best)
                        best = apart[above - 1] + 4;
                    if (x < width - 1 && apart[above + 1] + 4 < best)
                        best = apart[above + 1] + 4;
                }

                apart[i] = best;
            }
        }

        for (int y = height - 1; y >= 0; y--)
        {
            int row = y * width;
            for (int x = width - 1; x >= 0; x--)
            {
                int i = row + x;
                int best = apart[i];
                if (best == 0)
                    continue;
                if (x < width - 1 && apart[i + 1] + 3 < best)
                    best = apart[i + 1] + 3;
                if (y < height - 1)
                {
                    int below = i + width;
                    if (apart[below] + 3 < best)
                        best = apart[below] + 3;
                    if (x < width - 1 && apart[below + 1] + 4 < best)
                        best = apart[below + 1] + 4;
                    if (x > 0 && apart[below - 1] + 4 < best)
                        best = apart[below - 1] + 4;
                }

                apart[i] = best;
            }
        }

        return apart;
    }

    /// <summary>
    /// The outlines of the pixels <paramref name="inside"/> marks, each traced whole and running with the marked pixels
    /// on its right as the screen shows it (down a left face, along a top face left to right), so the side an edge faces
    /// is the unmarked side; its corners only, straight runs between them. Past the room's edges counts as marked, so an
    /// outline that meets the room's edge is a line from that edge to it again, and one that does not is a loop. Only the
    /// edges of the marked pixels within <paramref name="area"/> are traced, their neighbours read wherever they lie: an
    /// outline that leaves the area is a line ending at its edge, and the edges beyond are another area's.
    /// </summary>
    private static List<(Vector2[] Points, bool Closed)> Contours(bool[] inside, int width, int height, Rect2I area)
    {
        // Every edge between a marked pixel and an unmarked one, from the corner it starts at to the one it ends at; the
        // corners in the order an edge first leaves each. Past the room's edges counts as marked.
        int stride = width + 1;
        var leaving = new Dictionary<int, Ends>();
        var arriving = new HashSet<int>();
        var order = new List<int>();
        void Edge(int from, int to)
        {
            ref Ends ends = ref CollectionsMarshal.GetValueRefOrAddDefault(leaving, from, out bool known);
            if (!known)
                order.Add(from);
            ends.Add(to);
            arriving.Add(to);
        }

        // The area's bounds read once, not as a call for each pixel (Measure).
        (int left, int top, int right, int bottom) = (area.Position.X, area.Position.Y, area.End.X, area.End.Y);
        for (int y = top; y < bottom; y++)
        {
            int row = y * width;
            for (int x = left; x < right; x++)
            {
                if (!inside[row + x])
                    continue;
                int corner = y * stride + x;
                if (y > 0 && !inside[row - width + x])
                    Edge(corner, corner + 1);
                if (x < width - 1 && !inside[row + x + 1])
                    Edge(corner + 1, corner + stride + 1);
                if (y < height - 1 && !inside[row + width + x])
                    Edge(corner + stride + 1, corner + stride);
                if (x > 0 && !inside[row + x - 1])
                    Edge(corner + stride, corner);
            }
        }

        // Lines first, from the corners nothing arrives at (the room's edge), then the loops that are left, each from
        // the first corner that still has an edge leaving it.
        var contours = new List<(Vector2[], bool)>();
        foreach (int start in order)
        {
            if (arriving.Contains(start))
                continue;
            while (leaving.ContainsKey(start))
                contours.Add((Trace(start, leaving, stride), false));
        }

        int first = 0;
        while (leaving.Count > 0)
        {
            while (!leaving.ContainsKey(order[first]))
                first++;

            // A loop comes back to where it began: its last corner is its first.
            Vector2[] loop = Trace(order[first], leaving, stride);
            contours.Add((loop[..^1], true));
        }

        return contours;
    }

    /// <summary>
    /// The edges leaving a corner of an outline, where each ends: one, or two where two pixels meet at the corner
    /// slantwise; the one added last is followed first. Held in place, not as a list a corner: a large room's outlines
    /// made hundreds of thousands of lists, 30 MB, each time a tile of it changed (#4326).
    /// </summary>
    private struct Ends
    {
        private int _first, _second;

        public int Count { get; private set; }

        /// <exception cref="InvalidOperationException">Two edges already leave the corner.</exception>
        public void Add(int to)
        {
            if (Count == 2)
                throw new InvalidOperationException("Three edges of an outline leave one corner; four pixels about a corner make two at most.");
            if (Count == 0)
                _first = to;
            else
                _second = to;
            Count++;
        }

        /// <summary>Takes the edge added last, where it ends.</summary>
        public int TakeLast()
        {
            Count--;
            return Count == 1 ? _second : _first;
        }
    }

    /// <summary>
    /// Follows edges from <paramref name="start"/>, taking each from <paramref name="leaving"/> as it goes, until none
    /// leaves the corner reached; the corners where its way turns, the first and last among them.
    /// </summary>
    private static Vector2[] Trace(int start, Dictionary<int, Ends> leaving, int stride)
    {
        Vector2 At(int corner) => new(corner % stride, corner / stride);
        var points = new List<Vector2> { At(start) };
        int here = start;
        while (true)
        {
            ref Ends ends = ref CollectionsMarshal.GetValueRefOrNullRef(leaving, here);
            if (Unsafe.IsNullRef(ref ends))
                break;
            int next = ends.TakeLast();
            if (ends.Count == 0)
                leaving.Remove(here);

            // A corner the way goes straight on through is no corner of the outline.
            Vector2 to = At(next);
            if (points.Count >= 2 && (points[^1] - points[^2]).Normalized() == (to - points[^1]).Normalized())
                points[^1] = to;
            else
                points.Add(to);
            here = next;
        }

        return [.. points];
    }

    /// <summary>
    /// An occluder along <paramref name="points"/>, a loop where <paramref name="closed"/>, casting as
    /// <paramref name="cull"/> says, kept in <paramref name="into"/>, and what it holds in <paramref name="told"/>. Its polygon is let go of here once the occluder holds it, so it is freed with the
    /// occluder.
    /// </summary>
    private void Cast(Vector2[] points, bool closed, OccluderPolygon2D.CullModeEnum cull, List<LightOccluder2D> into, List<ShadowOutlines.Line> told)
    {
        // A loop is cast as a line that comes back to its first corner: this renderer casts a closed polygon's edges
        // otherwise than a line's, and a closed loop of the rock's outline shadowed the very faces it should light.
        Vector2[] line = closed ? [.. points, points[0]] : points;
        for (int from = 0; from < line.Length - 1; from += MostCorners - 1)
        {
            Vector2[] corners = line[from..Math.Min(from + MostCorners, line.Length)];
            using var polygon = new OccluderPolygon2D { Polygon = corners, Closed = false, CullMode = cull };
            var occluder = new LightOccluder2D { Occluder = polygon };
            into.Add(occluder);
            AddChild(occluder);
            told.Add(new ShadowOutlines.Line(corners, Closed: false, cull, occluder.OccluderLightMask));
        }
    }

    /// <summary>
    /// The most corners one occluder is given. Godot works out a triangulation of every occluder's corners as it is
    /// given them, its cost growing as the square of how many there are: the Wrecked Ship main shaft's longest outline,
    /// nearly 3,000 corners, took 21 ms (#4326). Cut into lengths that meet end to end, each the next's first corner its
    /// last, an outline casts the same edges, each facing the same way.
    /// </summary>
    private const int MostCorners = 128;

    /// <summary>
    /// Which way an outline that casts only on its far side is culled, for an outline run with the rock on its right: the
    /// light falls on the rock and stops behind it.
    /// </summary>
    internal const OccluderPolygon2D.CullModeEnum FarSide = OccluderPolygon2D.CullModeEnum.CounterClockwise;
}
