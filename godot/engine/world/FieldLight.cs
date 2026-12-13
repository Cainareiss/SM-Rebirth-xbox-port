using Godot;

namespace Engine.World;

/// <summary>
/// One light as the light's fields hold it (<see cref="LightFields"/>, #4892): a rectangle in each field it reaches
/// (<see cref="FieldBeam"/>), made the first time it reaches the field, and the one row of shadow distances all of them
/// read (<see cref="ShadowRow"/>). It keeps two rows, each for where its light and each thing that casts within its
/// reach stood when it was made, and makes one again only when they stand as neither row holds or an outline there has
/// changed: a room that shakes throws its rock between two places, and each place has its row. A light whose rectangle
/// lies off the field draws nothing and makes no row, as Godot leaves out a light that lies off the picture; neither
/// does one that casts no shadow on anything it reaches. Presentation alone: nothing of play reads it.
/// </summary>
internal sealed class FieldLight
{
    /// <summary>
    /// The rectangle a light covers, about itself: its picture's <paramref name="picture"/> pixels by
    /// <paramref name="scale"/>, about its middle, moved by <paramref name="offset"/>, which is not scaled.
    /// </summary>
    internal static Rect2 Covers(Vector2 picture, float scale, Vector2 offset)
    {
        Vector2 size = picture * scale;
        return new Rect2(-size / 2 + offset, size);
    }

    /// <summary>A row, and what it was made for: where the light stood and what it covered, the masks it cast for, and where each thing that casts within its reach stood.</summary>
    private sealed class Made
    {
        public readonly ShadowRow Row = new();
        public readonly List<(ShadowOutlines Outlines, Transform2D At)> Casting = [];
        public Transform2D At;
        public Vector2 Size;
        public int Mask;
        public bool Holds;
    }

    /// <summary>What casts within a light's reach as it is followed, and where each stands; used by one light at a time.</summary>
    private static readonly List<(ShadowOutlines Outlines, Transform2D At)> Within = [];

    private readonly FieldBeam?[] _beams = new FieldBeam?[LightFields.Kinds.Length];
    private readonly int[] _taps = new int[LightFields.Kinds.Length];
    private readonly Made?[] _rows = new Made?[2];
    private int _read = -1;
    private bool _stale;
    private Texture2D? _picture;
    private Vector2 _pictureSize;

    /// <summary>Its rectangle in the field of <paramref name="kind"/>; none before it first reaches that field.</summary>
    internal FieldBeam? BeamIn(LightFields.Kind kind) => _beams[(int)kind];

    /// <summary>How many rows it has made, for the checks.</summary>
    internal int RowsMade { get; private set; }

    /// <summary>Lets go of what its rows hold the next time it follows its light, if either reaches <paramref name="area"/> of the canvas.</summary>
    internal void ShadowsChanged(Rect2 area)
    {
        foreach (Made? made in _rows)
        {
            if (made is { Holds: true } && made.Row.Reached.Intersects(area))
                _stale = true;
        }
    }

    /// <summary>Draws nothing in any field until it next follows its light.</summary>
    internal void Rest()
    {
        foreach (FieldBeam? beam in _beams)
            beam?.Rest();
    }

    /// <summary>Its light has left the game: its rectangles go with it.</summary>
    internal void Free()
    {
        for (int i = 0; i < _beams.Length; i++)
        {
            _beams[i]?.Free();
            _beams[i] = null;
        }
    }

    /// <summary>
    /// Follows <paramref name="light"/> as it is now, its picture <paramref name="picture"/>: in each field it reaches
    /// (<paramref name="reaches"/>, by <see cref="LightFields.Kinds"/>) its rectangle stands where it stands, covers
    /// what it covers, in its colour and with its shadows from <paramref name="casting"/>, and in every other rests;
    /// a rectangle it has not yet in a field is made by <paramref name="beamIn"/>. The canvas is shown in the fields,
    /// each <paramref name="field"/> across, by <paramref name="toField"/>. Says whether it draws: a light whose
    /// rectangle lies off the field draws nothing, and nothing is worked out for it.
    /// </summary>
    internal bool Follow(PointLight2D light, Texture2D picture, Transform2D toField, Rect2 field, IReadOnlyList<ShadowOutlines> casting, ReadOnlySpan<bool> reaches, Func<LightFields.Kind, FieldBeam> beamIn)
    {
        if (picture is AtlasTexture)
            throw new InvalidOperationException($"{light.GetPath()}'s picture is a piece of another picture: the light's fields read a light's whole picture.");
        if (picture != _picture)
        {
            _picture = picture;
            _pictureSize = picture.GetSize();
        }

        Rect2 covers = Covers(_pictureSize, light.TextureScale, light.Offset);
        Transform2D at = light.GlobalTransform;
        if (!(toField * at * covers).Intersects(field))
        {
            Rest();
            return false;
        }

        bool casts = false;
        for (int i = 0; i < _taps.Length; i++)
        {
            _taps[i] = reaches[i] ? FieldBeam.TapsOf(light, LightFields.LitBy(LightFields.Kinds[i])) : 0;
            casts |= _taps[i] > 0;
        }

        Texture2D? row = casts ? Row(light, at, covers, toField, casting) : null;
        for (int i = 0; i < _beams.Length; i++)
        {
            if (!reaches[i])
            {
                _beams[i]?.Rest();
                continue;
            }

            FieldBeam beam = _beams[i] ??= beamIn(LightFields.Kinds[i]);
            beam.Show(light, picture, covers, at, toField, _taps[i], _taps[i] > 0 ? row : null);
        }

        return true;
    }

    /// <summary>The row made for the light and everything that casts within its reach as they stand now: one of the two it keeps, if either is that, and otherwise made now.</summary>
    private ImageTexture Row(PointLight2D light, Transform2D at, Rect2 covers, Transform2D toField, IReadOnlyList<ShadowOutlines> casting)
    {
        if (_stale)
        {
            _stale = false;
            foreach (Made? made in _rows)
            {
                if (made is not null)
                    made.Holds = false;
            }
        }

        int mask = light.ShadowItemCullMask;
        Rect2 reach = ShadowRow.Reach(at, covers.Size);
        Within.Clear();
        foreach (ShadowOutlines outlines in casting)
        {
            if (outlines.Casts is { } area && area.Intersects(reach))
                Within.Add((outlines, outlines.At));
        }

        int read = -1;
        for (int i = 0; i < _rows.Length; i++)
        {
            if (_rows[i] is { Holds: true } made && made.At == at && made.Size == covers.Size && made.Mask == mask && made.Casting.SequenceEqual(Within))
                read = i;
        }

        if (read < 0)
        {
            // Made in the row its rectangles are not reading: the one made longer ago.
            read = _read == 0 ? 1 : 0;
            Made made = _rows[read] ??= new Made();
            (made.Holds, made.At, made.Size, made.Mask) = (true, at, covers.Size, mask);
            made.Casting.Clear();
            made.Casting.AddRange(Within);
            made.Row.Make(at, toField, covers.Size, mask, casting);
            RowsMade++;
        }

        _read = read;
        return _rows[read]!.Row.Texture!;
    }
}
