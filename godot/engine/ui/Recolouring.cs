using Engine.Shared;
using Godot;

namespace Engine.Ui;

/// <summary>
/// The changed colours of one drawn thing: what each source has asked to be shown as what, and the shader that shows
/// it. A thing that can be recoloured keeps one and hands its own drawing to it. The shader swaps exact colours, so a
/// picture's shapes are untouched and nothing is drawn twice; with nothing asked for the thing has no shader at all.
/// A colour may be shown see-through (<see cref="ColourSwap.To"/>): its pixels are then drawn that much less opaque.
/// A swap may be of one region of a picture only: the shader reads the region of each pixel from the picture's map
/// of regions, which a picture that has one is drawn with (<see cref="Content.ContentLibrary.LoadTexture"/>).
/// The thing's rows may also be waved (<see cref="Wave"/>): each row reads its picture some pixels further on, by a
/// table of offsets gone round row by row, as the cartridge moves a layer's lines one by one. Only a thing drawn
/// from one picture can be waved so, and only one that is waved is drawn with the part of the shader that does it.
/// </summary>
/// <remarks>
/// Where two sources change the same colour, the one that asked last is shown, as the last to write a colour of a
/// palette is. A thing shows at most <see cref="MostSwaps"/> changed colours at once. A change that shows on no pixel is
/// not one of them (<see cref="Live"/>): one of a colour changed already by a change asked later, or of a colour to
/// itself with nothing else asked to change it, so that sources laid one over another count the colours they change
/// between them and not every change each asks for.
/// </remarks>
public sealed class Recolouring
{
    /// <summary>
    /// Its looks' uniforms, each named once: a name given as text is made a new name each time it is set, an
    /// object the collector must finalize.
    /// </summary>
    private static readonly StringName SwapCountUniform = "swap_count";
    private static readonly StringName SwapFromUniform = "swap_from";
    private static readonly StringName SwapOpacityUniform = "swap_opacity";
    private static readonly StringName SwapRegionUniform = "swap_region";
    private static readonly StringName SwapToUniform = "swap_to";
    private static readonly StringName WaveCountUniform = "wave_count";
    private static readonly StringName WaveDownUniform = "wave_down";
    private static readonly StringName WaveFirstUniform = "wave_first";
    private static readonly StringName WaveOffsetsUniform = "wave_offsets";
    private static readonly StringName WavePhaseUniform = "wave_phase";

    /// <summary>The most colours one thing can show changed at once.</summary>
    public const int MostSwaps = 64;

    private const string Code = """
        shader_type canvas_item;
        uniform int swap_count = 0;
        uniform vec3 swap_from[64];
        uniform vec3 swap_to[64];
        uniform float swap_opacity[64];
        uniform int swap_region[64];
        varying vec4 tint;
        void vertex() {
            tint = COLOR;
        }
        void fragment() {
            vec4 shown = texture(TEXTURE, UV);
            // A picture's map of regions is drawn with it as its specular texture: a region is as far from white as
            // its number.
            int region = int(round((1.0 - texture(SPECULAR_SHININESS_TEXTURE, UV).r) * 255.0));
            for (int i = 0; i < 64; i++) {
                if (i >= swap_count) {
                    break;
                }
                if (swap_region[i] >= 0 && swap_region[i] != region) {
                    continue;
                }
                vec3 apart = abs(shown.rgb - swap_from[i]);
                if (max(apart.r, max(apart.g, apart.b)) < 0.002) {
                    shown.rgb = swap_to[i];
                    shown.a *= swap_opacity[i];
                    break;
                }
            }
            COLOR = shown * tint;
        }
        """;

    /// <summary>
    /// What is put into the shader for a thing whose rows are waved: where the picture is read is moved, for the row
    /// of the thing the pixel lies on, by the table's entry for that row.
    /// </summary>
    private const string WaveHead = """
        uniform int wave_count = 0;
        uniform float wave_offsets[64];
        uniform float wave_phase = 0.0;
        uniform float wave_first = 0.0;
        uniform bool wave_down = false;
        vec2 waved(vec2 uv, vec2 own_place, vec2 pixel) {
            float row = floor(own_place.y);
            if (wave_count < 1 || row < wave_first) {
                return uv;
            }
            int entry = min(int(mod(wave_phase + row, float(wave_count))), wave_count - 1);
            float by = wave_offsets[entry];
            return wave_down ? uv + vec2(0.0, by * pixel.y) : uv + vec2(by * pixel.x, 0.0);
        }

        """;

    /// <summary>The most entries a wave's table can have.</summary>
    public const int MostWaveEntries = 64;

    /// <summary>The shader of a thing whose rows are waved, made from the one shader the first time it is wanted.</summary>
    private static string? _wavedCode;

    /// <summary>
    /// The one shader with the waving of rows put into it: its head before the shader's own, the thing's own place
    /// handed on from each corner, and both readings of the picture made through it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The shader no longer has one of the places the waving is put in at.</exception>
    private static string WavedCode()
    {
        if (_wavedCode is not null)
            return _wavedCode;
        string code = Code;
        foreach ((string from, string to) in new[]
        {
            ("varying vec4 tint;", WaveHead + "varying vec4 tint;\nvarying vec2 own;"),
            ("tint = COLOR;", "tint = COLOR;\n    own = VERTEX;"),
            ("texture(TEXTURE, UV)", "texture(TEXTURE, waved(UV, own, TEXTURE_PIXEL_SIZE))"),
            ("texture(SPECULAR_SHININESS_TEXTURE, UV)", "texture(SPECULAR_SHININESS_TEXTURE, waved(UV, own, TEXTURE_PIXEL_SIZE))"),
        })
        {
            int at = code.IndexOf(from, StringComparison.Ordinal);
            if (at < 0 || code.IndexOf(from, at + from.Length, StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException($"The shader that changes colours has not exactly one \"{from}\" for the waving of rows to be put in at.");
            code = code.Replace(from, to, StringComparison.Ordinal);
        }

        return _wavedCode = code;
    }

    /// <summary>The wave of the thing's rows, or null for none.</summary>
    private RowWave? _wave;

    /// <summary>The table of the wave the material was last given, so that it is given a table only when the table changes.</summary>
    private IReadOnlyList<int>? _waveTableShown;

    /// <summary>Whether the material has the shader that waves rows.</summary>
    private bool _showsWaved;

    /// <summary>
    /// Waves the thing's rows as <paramref name="wave"/> says, in place of whatever wave it had, or stops waving them
    /// for null. A wave by itself, with no colour changed, is drawn through the shader as a change of colours is.
    /// </summary>
    /// <exception cref="InvalidOperationException">The wave's table has more entries than a thing can be waved by.</exception>
    public void Wave(RowWave? wave)
    {
        if (wave == _wave)
            return;
        if (wave is { } given && (given.Offsets.Count < 1 || given.Offsets.Count > MostWaveEntries))
            throw new InvalidOperationException($"\"{_item.Name}\" is waved by a table of {given.Offsets.Count} entries; a table has 1 to {MostWaveEntries}.");
        _wave = wave;
        if (_material is null || !ReferenceEquals(_item.Material, _material) || _showsWaved != (wave is not null))
            Show();
        else if (wave is { } shown)
            ShowWave(_material, shown);
    }

    /// <summary>Hands the shader a wave.</summary>
    private void ShowWave(ShaderMaterial material, RowWave wave)
    {
        if (!ReferenceEquals(_waveTableShown, wave.Offsets))
        {
            var offsets = new float[MostWaveEntries];
            for (int index = 0; index < wave.Offsets.Count; index++)
                offsets[index] = wave.Offsets[index];
            material.SetShaderParameter(WaveCountUniform, wave.Offsets.Count);
            material.SetShaderParameter(WaveOffsetsUniform, offsets);
            _waveTableShown = wave.Offsets;
        }

        material.SetShaderParameter(WavePhaseUniform, (float)wave.Phase);
        material.SetShaderParameter(WaveFirstUniform, (float)wave.FirstRow);
        material.SetShaderParameter(WaveDownUniform, wave.Down);
    }

    /// <summary>What each source asked for, the source that asked last first.</summary>
    private readonly List<(string Source, IReadOnlyList<ColourSwap> Swaps)> _asked = [];


    /// <summary>The thing drawn.</summary>
    private readonly CanvasItem _item;

    /// <summary>The material that shows the changes, made the first time any is asked for.</summary>
    private ShaderMaterial? _material;

    /// <summary>
    /// The material the thing was drawn with before its colours were first changed, given back to it once nothing is
    /// asked: a thing drawn adding (a glow) goes on adding while its colours are changed, and after.
    /// </summary>
    private Material? _own;

    /// <summary>Whether the thing's own material has been taken, as its colours were first changed.</summary>
    private bool _ownTaken;

    /// <summary>The shaders that change colours, made as first wanted: plain and waving rows, each with one of the blends a thing may be drawn with.</summary>
    private readonly Dictionary<(bool Waved, CanvasItemMaterial.BlendModeEnum Blend), Shader> _shaders = [];

    /// <summary>
    /// How the thing is drawn onto what lies under it, by its own material, which the shader keeps: over it, adding
    /// to it (a glow), or taking from it (a background taken from the room's colours).
    /// </summary>
    private CanvasItemMaterial.BlendModeEnum OwnBlend => _own is CanvasItemMaterial own ? own.BlendMode : CanvasItemMaterial.BlendModeEnum.Mix;

    /// <summary>The shader that changes colours, plain or waving rows, drawn with <paramref name="blend"/>.</summary>
    private static Shader Made(bool waved, CanvasItemMaterial.BlendModeEnum blend)
    {
        string code = waved ? WavedCode() : Code;
        string? mode = blend switch
        {
            CanvasItemMaterial.BlendModeEnum.Mix => null,
            CanvasItemMaterial.BlendModeEnum.Add => "blend_add",
            CanvasItemMaterial.BlendModeEnum.Sub => "blend_sub",
            _ => throw new InvalidOperationException($"The shader that changes colours is not written for a thing drawn with the blend {blend}."),
        };
        if (mode is null)
            return new Shader { Code = code };

        const string Kind = "shader_type canvas_item;";
        if (code.IndexOf(Kind, StringComparison.Ordinal) is var at && (at < 0 || code.IndexOf(Kind, at + Kind.Length, StringComparison.Ordinal) >= 0))
            throw new InvalidOperationException($"The shader that changes colours has not exactly one \"{Kind}\" for its blend to be put after.");
        return new Shader { Code = code.Replace(Kind, $"{Kind}\nrender_mode {mode};", StringComparison.Ordinal) };
    }

    /// <summary>The changed colours of <paramref name="item"/>.</summary>
    public Recolouring(CanvasItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        _item = item;
    }

    /// <summary>Whether the picture at <paramref name="picture"/> is <paramref name="place"/> or lies in the folder that names.</summary>
    public static bool LiesIn(string picture, string place) =>
        picture == place || picture.StartsWith(place + "/", StringComparison.Ordinal);

    /// <summary>
    /// Keeps <paramref name="swaps"/> as what <paramref name="source"/> asks for, in place of what it asked before, and
    /// shows the thing so. An empty list takes back all the source asked for.
    /// </summary>
    /// <exception cref="InvalidOperationException">More colours are changed at once than a thing can show.</exception>
    public void Recolour(string source, IReadOnlyList<ColourSwap> swaps)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentNullException.ThrowIfNull(swaps);
        int at = _asked.FindIndex(asked => asked.Source == source);
        if (at < 0 && swaps.Count == 0)
            return;
        if (at >= 0)
            _asked.RemoveAt(at);

        // The shader shows the first change it finds of a colour, so the source asking now goes before the rest.
        if (swaps.Count > 0)
            _asked.Insert(0, (source, swaps));

        Show();
    }

    /// <summary>Whether <paramref name="source"/> has asked for changes of colours that are kept now.</summary>
    public bool Shows(string source) => _asked.Exists(asked => asked.Source == source);

    /// <summary>
    /// The colour <paramref name="pictured"/>, drawn in <paramref name="region"/> of its picture, is shown as now: the
    /// change asked last that holds for it, as the shader shows it; the colour itself where none does.
    /// </summary>
    public Color ShownAs(Color pictured, int region)
    {
        foreach ((string _, IReadOnlyList<ColourSwap> swaps) in _asked)
        {
            foreach (ColourSwap swap in swaps)
            {
                if ((swap.Region == ColourSwap.Everywhere || swap.Region == region)
                    && swap.From.R8 == pictured.R8 && swap.From.G8 == pictured.G8 && swap.From.B8 == pictured.B8)
                    return swap.To;
            }
        }

        return pictured;
    }

    /// <summary>Hands the shader every colour changed, or takes the shader away when nothing is asked.</summary>
    private void Show()
    {
        if (_asked.Count == 0 && _wave is null)
        {
            if (ReferenceEquals(_item.Material, _material))
                _item.Material = _own;
            return;
        }

        if (!_ownTaken)
            (_own, _ownTaken) = (_item.Material, true);

        List<(string Source, ColourSwap Swap)> live = Live(_asked);
        if (live.Count > MostSwaps)
            throw new InvalidOperationException($"\"{_item.Name}\" is asked to show more than {MostSwaps} colours changed at once; the last asked for is one of \"{live[MostSwaps].Source}\".");
        var from = new Vector3[MostSwaps];
        var to = new Vector3[MostSwaps];
        var opacity = new float[MostSwaps];
        var region = new int[MostSwaps];
        int count = live.Count;
        for (int index = 0; index < count; index++)
        {
            ColourSwap swap = live[index].Swap;
            from[index] = new Vector3(swap.From.R, swap.From.G, swap.From.B);
            to[index] = new Vector3(swap.To.R, swap.To.G, swap.To.B);
            opacity[index] = swap.To.A;
            region[index] = swap.Region;
        }

        // A thing whose rows are waved is drawn with the shader that waves them, and any other with the one without.
        _material ??= new ShaderMaterial();
        _showsWaved = _wave is not null;
        (bool, CanvasItemMaterial.BlendModeEnum) kind = (_showsWaved, OwnBlend);
        if (!_shaders.TryGetValue(kind, out Shader? shader))
            _shaders[kind] = shader = Made(kind.Item1, kind.Item2);
        _material.Shader = shader;
        _waveTableShown = null;
        if (_wave is { } wave)
            ShowWave(_material, wave);
        _material.SetShaderParameter(SwapCountUniform, count);
        _material.SetShaderParameter(SwapFromUniform, from);
        _material.SetShaderParameter(SwapToUniform, to);
        _material.SetShaderParameter(SwapOpacityUniform, opacity);
        _material.SetShaderParameter(SwapRegionUniform, region);
        if (!ReferenceEquals(_item.Material, _material))
            _item.Material = _material;
    }

    /// <summary>
    /// The changes of <paramref name="asked"/>, each with the source that asked for it, that show on some pixel: those
    /// the shader is handed, in the order it looks through them. The shader shows the first change it finds of a pixel's
    /// colour, so a change is left out where one before it changes the same colour wherever this one holds; and a
    /// change of a colour to itself, wholly opaque, is left out where no change after it holds for any pixel it holds
    /// for, as it then keeps nothing from being changed. What is drawn is the same as with every change handed over.
    /// </summary>
    public static List<(string Source, ColourSwap Swap)> Live(IEnumerable<(string Source, IReadOnlyList<ColourSwap> Swaps)> asked)
    {
        ArgumentNullException.ThrowIfNull(asked);
        var live = new List<(string Source, ColourSwap Swap)>();
        foreach ((string source, IReadOnlyList<ColourSwap> swaps) in asked)
        {
            foreach (ColourSwap swap in swaps)
            {
                if (!live.Exists(before => SameColour(before.Swap, swap) && (before.Swap.Region == ColourSwap.Everywhere || before.Swap.Region == swap.Region)))
                    live.Add((source, swap));
            }
        }

        // From the last back, so that a change to itself left out is not counted as holding over one before it.
        for (int index = live.Count - 1; index >= 0; index--)
        {
            ColourSwap swap = live[index].Swap;
            bool keepsSomething = false;
            for (int after = index + 1; after < live.Count && !keepsSomething; after++)
            {
                ColourSwap later = live[after].Swap;
                keepsSomething = SameColour(later, swap)
                    && (swap.Region == ColourSwap.Everywhere || later.Region == ColourSwap.Everywhere || later.Region == swap.Region);
            }

            if (!keepsSomething && swap.To.A >= 1f && swap.To.R8 == swap.From.R8 && swap.To.G8 == swap.From.G8 && swap.To.B8 == swap.From.B8)
                live.RemoveAt(index);
        }

        return live;
    }

    /// <summary>Whether two changes are of the same colour of a picture.</summary>
    private static bool SameColour(ColourSwap one, ColourSwap other) =>
        one.From.R8 == other.From.R8 && one.From.G8 == other.From.G8 && one.From.B8 == other.From.B8;
}
