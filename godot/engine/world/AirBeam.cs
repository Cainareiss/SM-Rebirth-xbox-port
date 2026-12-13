using Godot;

namespace Engine.World;

/// <summary>
/// One light as it shows in a room's air (<see cref="AirLight"/>, #4737): one rectangle over the light's own (its
/// picture's size by its <c>TextureScale</c>, moved by its <c>Offset</c>, standing and turned as the light is), drawn
/// unshaded and added on at the air's depth. Each pixel adds the light's colour by its picture's by what the air takes
/// there (the air's surface), darkened where the light's shadows fall as Godot darkens it. The light's <c>Energy</c> is
/// not in it: the air's own look never read it. A light that casts on the air (its <c>ShadowEnabled</c>, and the air's
/// bit in its <c>ShadowItemCullMask</c>) reads a row of its own (<see cref="AirShadowRow"/>) by Godot's own lookup
/// (canvas.glsl, 4.7.2): the row's quarter by the way the pixel lies from the light, 1, 5 or 13 taps as its
/// <c>ShadowFilter</c> says, a texel and its <c>ShadowFilterSmooth</c> more apart, towards its <c>ShadowColor</c>. It
/// keeps two rows, each for where its light and each thing that casts within its reach stood when it was made, and
/// makes one again only when they stand as neither row holds or an outline there has changed: a room that shakes
/// throws its rock between two places, and each place has its row. A light whose rectangle lies off the display draws
/// nothing and makes no row. Presentation alone: nothing of play reads it.
/// </summary>
internal sealed partial class AirBeam : Node2D
{
    private static readonly StringName DarkUniform = "shadow_colour";
    private static readonly StringName FarUniform = "far_inv";
    private static readonly StringName GlowUniform = "glow";
    private static readonly StringName LightUniform = "light_colour";
    private static readonly StringName RowUniform = "row";
    private static readonly StringName TakesUniform = "takes";
    private static readonly StringName TapUniform = "tap";
    private static readonly StringName ToLightXUniform = "to_light_x";
    private static readonly StringName ToLightYUniform = "to_light_y";

    private const string Head = """
        shader_type canvas_item;
        render_mode blend_add, unshaded;
        uniform sampler2D takes : filter_nearest, repeat_disable;
        uniform vec3 light_colour;
        uniform float glow;
        // Godot keeps a light's picture in its light atlas with a border of nothing about it and reads it there with
        // linear filtering: the outermost half texel of a picture fades towards nothing, colour and alpha alike.
        vec4 seen_as_godot(sampler2D picture, vec2 uv, vec2 texel) {
            vec2 at = uv / texel;
            vec2 kept = clamp(min(at, 1.0 / texel - at) + 0.5, 0.0, 1.0);
            return texture(picture, uv) * (kept.x * kept.y);
        }
        """;

    private const string Unshadowed = """
        void fragment() {
            float k = texture(takes, SCREEN_UV).r * glow;
            // Air that takes none of any light adds nothing: it is let go before the light is worked out for it (#4608).
            if (k == 0.0) {
                discard;
            }
            vec4 seen = seen_as_godot(TEXTURE, UV, TEXTURE_PIXEL_SIZE);
            COLOR = vec4(light_colour * seen.rgb * k, seen.a);
        }
        """;

    /// <summary>TAPS is the taps, written out as Godot's own are.</summary>
    private const string Shadowed = """
        uniform sampler2D row : filter_linear, repeat_enable;
        uniform float far_inv;
        uniform float tap;
        uniform vec4 shadow_colour;
        uniform vec3 to_light_x;
        uniform vec3 to_light_y;
        float in_shadow(float u, float dist) {
            return step(textureLod(row, vec2(u, 0.5), 0.0).r, dist);
        }
        void fragment() {
            float k = texture(takes, SCREEN_UV).r * glow;
            // Air that takes none of any light adds nothing: it is let go before the light is worked out for it (#4608).
            if (k == 0.0) {
                discard;
            }
            vec4 seen = seen_as_godot(TEXTURE, UV, TEXTURE_PIXEL_SIZE);
            vec4 light = vec4(light_colour * seen.rgb * k, seen.a);
            // Godot's own lookup (canvas.glsl, 4.7.2): the row's quarter by the way the pixel lies from the light, the
            // place in it by the slope, the distance along the quarter's axis. The pixel's place from the light is
            // worked out from the pixel's own middle on the display.
            vec2 rel = vec2(dot(to_light_x, vec3(FRAGCOORD.xy, 1.0)), dot(to_light_y, vec3(FRAGCOORD.xy, 1.0)));
            vec2 n = normalize(rel);
            vec2 box = n / max(abs(n.x), abs(n.y));
            vec2 turned = n * mat2(vec2(0.7071067811865476, -0.7071067811865476), vec2(0.7071067811865476, 0.7071067811865476));
            float ofs;
            float dist;
            if (turned.y > 0.0) {
                if (turned.x > 0.0) { ofs = box.y * 0.125 + 0.125; dist = rel.x; }
                else { ofs = box.x * -0.125 + (0.25 + 0.125); dist = rel.y; }
            } else {
                if (turned.x < 0.0) { ofs = box.y * -0.125 + (0.5 + 0.125); dist = -rel.x; }
                else { ofs = box.x * 0.125 + (0.75 + 0.125); dist = -rel.y; }
            }
            dist *= far_inv;
            float shadow = 0.0;
        TAPS
            // Godot's: the light's colour and its alpha both go towards the shadow's, and the two are multiplied as the
            // light is added.
            vec4 dark = vec4(shadow_colour.rgb, shadow_colour.a * light.a);
            light = mix(light, dark, shadow);
            COLOR = light;
        }
        """;

    private const string Taps1 = "    shadow += in_shadow(ofs, dist);";

    private const string Taps5 = """
            shadow += in_shadow(ofs - tap * 2.0, dist);
            shadow += in_shadow(ofs - tap, dist);
            shadow += in_shadow(ofs, dist);
            shadow += in_shadow(ofs + tap, dist);
            shadow += in_shadow(ofs + tap * 2.0, dist);
            shadow /= 5.0;
        """;

    private const string Taps13 = """
            shadow += in_shadow(ofs - tap * 6.0, dist);
            shadow += in_shadow(ofs - tap * 5.0, dist);
            shadow += in_shadow(ofs - tap * 4.0, dist);
            shadow += in_shadow(ofs - tap * 3.0, dist);
            shadow += in_shadow(ofs - tap * 2.0, dist);
            shadow += in_shadow(ofs - tap, dist);
            shadow += in_shadow(ofs, dist);
            shadow += in_shadow(ofs + tap, dist);
            shadow += in_shadow(ofs + tap * 2.0, dist);
            shadow += in_shadow(ofs + tap * 3.0, dist);
            shadow += in_shadow(ofs + tap * 4.0, dist);
            shadow += in_shadow(ofs + tap * 5.0, dist);
            shadow += in_shadow(ofs + tap * 6.0, dist);
            shadow /= 13.0;
        """;

    /// <summary>The looks, each made once: by how many taps a shadow is read with, none for a light that casts none on the air.</summary>
    private static readonly Dictionary<int, Shader> Looks = [];

    private static Shader LookOf(int taps)
    {
        if (Looks.TryGetValue(taps, out Shader? made))
            return made;
        string code = taps == 0
            ? Head + "\n" + Unshadowed
            : Head + "\n" + Shadowed.Replace("TAPS", taps switch { 1 => Taps1, 5 => Taps5, _ => Taps13 }, StringComparison.Ordinal);
        return Looks[taps] = new Shader { Code = code };
    }

    /// <summary>
    /// How many taps the light <paramref name="light"/> reads its shadow on the air with: none where it casts none there
    /// (as Godot decides it: its <c>ShadowEnabled</c>, and the air's bit among those it casts shadows for), otherwise
    /// what its filter says. A filter the air has no taps for throws.
    /// </summary>
    internal static int TapsOf(PointLight2D light) => !light.ShadowEnabled || (light.ShadowItemCullMask & AirLight.Mask) == 0 ? 0 : light.ShadowFilter switch
    {
        Light2D.ShadowFilterEnum.None => 1,
        Light2D.ShadowFilterEnum.Pcf5 => 5,
        Light2D.ShadowFilterEnum.Pcf13 => 13,
        _ => throw new InvalidOperationException($"{light.GetPath()} casts shadows on the air with the filter {light.ShadowFilter}, which the air's light has no taps for."),
    };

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
        public readonly AirShadowRow Row = new();
        public readonly List<(ShadowOutlines Outlines, Transform2D At)> Casting = [];
        public Transform2D At;
        public Vector2 Size;
        public int Mask;
        public bool Holds;
    }

    /// <summary>What casts within a light's reach as it is followed, and where each stands; used by one beam at a time.</summary>
    private static readonly List<(ShadowOutlines Outlines, Transform2D At)> Within = [];

    private readonly ShaderMaterial _look = new();
    private readonly Made?[] _rows = new Made?[2];
    private int _read = -1;
    private bool _shown, _stale;
    private Texture2D? _picture;
    private Vector2 _pictureSize;
    private Rect2 _covers;
    private Transform2D? _at;
    private int _taps = -1;
    private Color _colour, _dark;
    private float _tap;
    private Transform2D _toLight;
    private Vector2 _farOf;

    /// <summary>A rectangle for a light, reading what the air takes from <paramref name="takes"/>; not drawn until it follows its light.</summary>
    internal AirBeam(Texture2D takes)
    {
        Name = "Beam";
        Material = _look;
        _look.SetShaderParameter(TakesUniform, takes);

        // Godot reads a light's picture from its light atlas with linear filtering.
        TextureFilter = TextureFilterEnum.Linear;
        ZAsRelative = false;
        ZIndex = RoomDepth.Air;
        LightMask = 0;
        Visible = false;
    }

    /// <summary>What it hands its look, for the checks.</summary>
    internal ShaderMaterial Look => _look;

    /// <summary>The rectangle it draws, about itself.</summary>
    internal Rect2 Drawn => _covers;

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

    /// <summary>Draws nothing until it next follows its light.</summary>
    internal void Rest()
    {
        if (!_shown)
            return;
        _shown = false;
        Visible = false;
    }

    /// <summary>
    /// Follows <paramref name="light"/> as it is now, its picture <paramref name="picture"/>: stands where it stands,
    /// covers what it covers, in its colour, and with its shadows from <paramref name="casting"/>; the canvas shown on
    /// the display, which is <paramref name="display"/>, by <paramref name="toDisplay"/>. Only what has changed is
    /// handed on. Says whether it draws: a light whose rectangle lies off the display draws nothing, and nothing is
    /// worked out for it, as Godot leaves out a light that lies off the picture.
    /// </summary>
    internal bool Follow(PointLight2D light, Texture2D picture, Transform2D toDisplay, Rect2 display, IReadOnlyList<ShadowOutlines> casting)
    {
        if (picture != _picture)
            _pictureSize = picture.GetSize();
        Rect2 covers = Covers(_pictureSize, light.TextureScale, light.Offset);
        Transform2D at = light.GlobalTransform;
        if (!(toDisplay * at * covers).Intersects(display))
        {
            Rest();
            return false;
        }

        if (!_shown)
        {
            _shown = true;
            Visible = true;
        }

        if (picture != _picture || covers != _covers)
        {
            (_picture, _covers) = (picture, covers);
            QueueRedraw();
        }

        if (at != _at)
        {
            _at = at;
            Transform = at;
        }

        int taps = TapsOf(light);
        bool lookChanged = taps != _taps;
        if (lookChanged)
        {
            _taps = taps;
            _look.Shader = LookOf(taps);
            _look.SetShaderParameter(GlowUniform, AirLight.Glow);
        }

        Color colour = light.Color;
        if (lookChanged || colour != _colour)
        {
            _colour = colour;
            _look.SetShaderParameter(LightUniform, new Vector3(colour.R, colour.G, colour.B));
        }

        if (taps == 0)
            return true;

        if (_stale)
        {
            _stale = false;
            foreach (Made? made in _rows)
            {
                if (made is not null)
                    made.Holds = false;
            }
        }

        // The row made for the light and everything that casts within its reach as they stand now, if either row is.
        int mask = light.ShadowItemCullMask;
        Rect2 reach = AirShadowRow.Reach(at, covers.Size);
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
            // Made in the row its look is not reading: the one made longer ago.
            read = _read == 0 ? 1 : 0;
            Made made = _rows[read] ??= new Made();
            (made.Holds, made.At, made.Size, made.Mask) = (true, at, covers.Size, mask);
            made.Casting.Clear();
            made.Casting.AddRange(Within);
            made.Row.Make(at, toDisplay, covers.Size, mask, casting);
            RowsMade++;
        }

        if (lookChanged || read != _read)
        {
            _read = read;
            _look.SetShaderParameter(RowUniform, _rows[read]!.Row.Texture!);
        }

        if (lookChanged || covers.Size != _farOf)
        {
            _farOf = covers.Size;
            _look.SetShaderParameter(FarUniform, 1f / AirShadowRow.Far(covers.Size));
        }

        Transform2D toLight = (toDisplay * at).AffineInverse();
        if (lookChanged || toLight != _toLight)
        {
            _toLight = toLight;
            _look.SetShaderParameter(ToLightXUniform, new Vector3(toLight.X.X, toLight.Y.X, toLight.Origin.X));
            _look.SetShaderParameter(ToLightYUniform, new Vector3(toLight.X.Y, toLight.Y.Y, toLight.Origin.Y));
        }

        // Godot's distance between taps: a texel, and the light's smoothing more.
        float tap = 1f / AirShadowRow.Width * (1f + light.ShadowFilterSmooth);
        if (lookChanged || tap != _tap)
        {
            _tap = tap;
            _look.SetShaderParameter(TapUniform, tap);
        }

        // Godot hands its shader the shadow's colour as four bytes.
        Color dark = light.ShadowColor;
        if (lookChanged || dark != _dark)
        {
            _dark = dark;
            static float Byte(float share) => Math.Clamp((int)(share * 255.0f), 0, 255) / 255f;
            _look.SetShaderParameter(DarkUniform, new Vector4(Byte(dark.R), Byte(dark.G), Byte(dark.B), Byte(dark.A)));
        }

        return true;
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        if (_picture is not null)
            DrawTextureRect(_picture, _covers, tile: false);
    }
}
