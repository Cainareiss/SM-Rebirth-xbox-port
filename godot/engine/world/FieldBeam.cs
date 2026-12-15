using Godot;

namespace Engine.World;

/// <summary>
/// One light's rectangle in one of the light's fields (<see cref="LightFields"/>, #4892): over the light's own (its
/// picture's size by its <c>TextureScale</c>, moved by its <c>Offset</c>, standing and turned as the light is), drawn
/// unshaded and added on. Each pixel adds what its field holds of the light (<see cref="LightFields.Kind"/>), worked
/// out from the light's colour by its picture's, darkened where the light's shadows fall as Godot darkens it. The
/// light's <c>Energy</c> is not in it: the looks that read the fields never read it. The picture is read as Godot
/// reads it from its light atlas, and as the numbers it holds whichever renderer draws. A light that casts on what
/// reads its field reads a row of shadow distances (<see cref="ShadowRow"/>) by Godot's own lookup (canvas.glsl,
/// 4.7.2): the row's quarter by the way the pixel lies from the light, 1, 5 or 13 taps as its <c>ShadowFilter</c>
/// says, a texel and its <c>ShadowFilterSmooth</c> more apart, towards its <c>ShadowColor</c>. Its light places it,
/// and hands it the row (<see cref="FieldLight"/>). Presentation alone: nothing of play reads it.
/// </summary>
internal sealed partial class FieldBeam : Node2D
{
    private static readonly StringName DarkUniform = "shadow_colour";
    private static readonly StringName FarUniform = "far_inv";
    private static readonly StringName HeightUniform = "height";
    private static readonly StringName LightAtUniform = "light_at";
    private static readonly StringName LightUniform = "light_colour";
    private static readonly StringName PictureUniform = "picture";
    private static readonly StringName RowUniform = "row";
    private static readonly StringName TapUniform = "tap";
    private static readonly StringName ToCanvasUniform = "to_canvas";
    private static readonly StringName ToLightXUniform = "to_light_x";
    private static readonly StringName ToLightYUniform = "to_light_y";

    /// <summary>
    /// A beam's code up to what its field holds of a light, from the light at this pixel (<c>colour</c>) and the pixel's
    /// place in the field (<c>at</c>), which <see cref="HeadEnd"/> follows.
    /// </summary>
    private const string HeadStart = """
        // The light's picture, read as the numbers it holds: the picture drawn is read as colours where the field
        // holds more than 8 bits, which one renderer then changes and the other does not.
        uniform sampler2D picture : filter_linear, repeat_disable;
        uniform vec3 light_colour;
        // Where the light stands in the field's pixels, how many of the canvas's pixels one of the field's spans, and
        // how high the light stands over the canvas, in the canvas's pixels.
        uniform vec2 light_at;
        uniform float to_canvas;
        uniform float height;
        // How bright a light is, for what is kept of it by its brightness alone; the looks that read it weigh by the same.
        float brightness(vec3 colour) {
            return dot(colour, vec3(0.299, 0.587, 0.114));
        }
        // Which way the light stands from the pixel, over the canvas: across, down and towards whoever looks on.
        vec3 toward(vec2 at) {
            vec3 to = vec3((light_at - at) * to_canvas, height);
            float far = length(to);
            return far > 0.0 ? to / far : vec3(0.0);
        }
        vec3 held(vec3 colour, vec2 at) {
        """;

    /// <summary>A beam's code from the end of what its field holds of a light.</summary>
    private const string HeadEnd = """
        }
        // Godot keeps a light's picture in its light atlas with a border of nothing about it and reads it there with
        // linear filtering: the outermost half texel of a picture fades towards nothing, colour and alpha alike.
        vec4 seen_as_godot(vec2 uv, vec2 texel) {
            vec2 at = uv / texel;
            vec2 kept = clamp(min(at, 1.0 / texel - at) + 0.5, 0.0, 1.0);
            return texture(picture, uv) * (kept.x * kept.y);
        }
        """;

    private const string Unshadowed = """
        void fragment() {
            vec4 seen = seen_as_godot(UV, TEXTURE_PIXEL_SIZE);
            COLOR = vec4(held(light_colour * seen.rgb, FRAGCOORD.xy), seen.a);
        }
        """;

    /// <summary>A shadowed beam's fragment up to its taps, written out as Godot's own are, which <see cref="ShadowedEnd"/> follows.</summary>
    private const string ShadowedStart = """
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
            vec4 seen = seen_as_godot(UV, TEXTURE_PIXEL_SIZE);
            vec4 light = vec4(light_colour * seen.rgb, seen.a);
            // Godot's own lookup (canvas.glsl, 4.7.2): the row's quarter by the way the pixel lies from the light, the
            // place in it by the slope, the distance along the quarter's axis. The pixel's place from the light is
            // worked out from the pixel's own middle in the field.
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
        """;

    /// <summary>A shadowed beam's fragment from after its taps.</summary>
    private const string ShadowedEnd = """
            // Godot's: the light's colour and its alpha both go towards the shadow's, and the two are multiplied as the
            // light is added. What the field holds is worked out from the light so darkened.
            light = mix(light, vec4(shadow_colour.rgb, shadow_colour.a * light.a), shadow);
            COLOR = vec4(held(light.rgb, FRAGCOORD.xy), light.a);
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

    /// <summary>What a field of the air holds of a light: the light.</summary>
    private const string HeldAir = "    return colour;";

    /// <summary>What a field of the light over the canvas holds of a light: the light, as far as it stands over the pixel.</summary>
    private const string HeldOver = "    return colour * toward(at).z;";

    /// <summary>
    /// What a field of the ways lights stand holds of a light: across and down each moved from -1..1 to 0..1 so that
    /// lights add, the brightness beside them to take that back out.
    /// </summary>
    private const string HeldWay = "    float bright = brightness(colour); vec3 way = toward(at); return vec3(bright * (way.x * 0.5 + 0.5), bright * (way.y * 0.5 + 0.5), bright);";

    /// <summary>What every beam is: drawn added on, unshaded.</summary>
    private const string Kind = "shader_type canvas_item;\nrender_mode blend_add, unshaded;\n";

    private const string AirHead = Kind + HeadStart + "\n" + HeldAir + "\n" + HeadEnd + "\n";
    private const string OverHead = Kind + HeadStart + "\n" + HeldOver + "\n" + HeadEnd + "\n";
    private const string WayHead = Kind + HeadStart + "\n" + HeldWay + "\n" + HeadEnd + "\n";

    private const string AirUnshadowed = AirHead + Unshadowed;
    private const string AirTaps1 = AirHead + ShadowedStart + "\n" + Taps1 + "\n" + ShadowedEnd;
    private const string AirTaps5 = AirHead + ShadowedStart + "\n" + Taps5 + "\n" + ShadowedEnd;
    private const string AirTaps13 = AirHead + ShadowedStart + "\n" + Taps13 + "\n" + ShadowedEnd;
    private const string OverUnshadowed = OverHead + Unshadowed;
    private const string OverTaps1 = OverHead + ShadowedStart + "\n" + Taps1 + "\n" + ShadowedEnd;
    private const string OverTaps5 = OverHead + ShadowedStart + "\n" + Taps5 + "\n" + ShadowedEnd;
    private const string OverTaps13 = OverHead + ShadowedStart + "\n" + Taps13 + "\n" + ShadowedEnd;
    private const string WayUnshadowed = WayHead + Unshadowed;
    private const string WayTaps1 = WayHead + ShadowedStart + "\n" + Taps1 + "\n" + ShadowedEnd;
    private const string WayTaps5 = WayHead + ShadowedStart + "\n" + Taps5 + "\n" + ShadowedEnd;
    private const string WayTaps13 = WayHead + ShadowedStart + "\n" + Taps13 + "\n" + ShadowedEnd;

    private static readonly Dictionary<(LightFields.Kind Kind, int Taps), Shader> Looks = [];

    /// <summary>The look of a beam in a field of <paramref name="kind"/> whose light's shadows are read with <paramref name="taps"/> taps: none for a light that casts none there.</summary>
    private static Shader LookOf(LightFields.Kind kind, int taps)
    {
        if (Looks.TryGetValue((kind, taps), out Shader? made))
            return made;
        string code = (kind, taps) switch
        {
            (LightFields.Kind.Air, 0) => AirUnshadowed,
            (LightFields.Kind.Air, 1) => AirTaps1,
            (LightFields.Kind.Air, 5) => AirTaps5,
            (LightFields.Kind.Air, 13) => AirTaps13,
            (LightFields.Kind.Over, 0) => OverUnshadowed,
            (LightFields.Kind.Over, 1) => OverTaps1,
            (LightFields.Kind.Over, 5) => OverTaps5,
            (LightFields.Kind.Over, 13) => OverTaps13,
            (LightFields.Kind.Way, 0) => WayUnshadowed,
            (LightFields.Kind.Way, 1) => WayTaps1,
            (LightFields.Kind.Way, 5) => WayTaps5,
            (LightFields.Kind.Way, 13) => WayTaps13,
            _ => throw new InvalidOperationException($"No beam is written for a field of the kind {kind} with {taps} taps."),
        };
        return Looks[(kind, taps)] = new Shader { Code = code };
    }

    /// <summary>
    /// How many taps the shadows of <paramref name="light"/> are read with on what carries the light mask
    /// <paramref name="lit"/>: none where it casts none there, and otherwise as its filter says. A filter with no taps
    /// written throws.
    /// </summary>
    internal static int TapsOf(PointLight2D light, int lit) => !light.ShadowEnabled || (light.ShadowItemCullMask & lit) == 0 ? 0 : light.ShadowFilter switch
    {
        Light2D.ShadowFilterEnum.None => 1,
        Light2D.ShadowFilterEnum.Pcf5 => 5,
        Light2D.ShadowFilterEnum.Pcf13 => 13,
        _ => throw new InvalidOperationException($"{light.GetPath()} casts shadows with the filter {light.ShadowFilter}, which the light's fields have no taps for."),
    };

    private readonly LightFields.Kind _kind;
    private readonly ShaderMaterial _look = new();
    private bool _shown;
    private Texture2D? _picture, _row;
    private Rect2 _covers;
    private Transform2D? _at;
    private int _taps = -1;
    private Color _colour, _dark;
    private float _tap, _height, _toCanvas;
    private Vector2 _lightAt, _farOf;
    private Transform2D _toLight;

    /// <summary>A rectangle in a field of <paramref name="kind"/>; not drawn until its light shows it.</summary>
    internal FieldBeam(LightFields.Kind kind)
    {
        _kind = kind;
        Name = "Beam";
        Material = _look;

        // Godot reads a light's picture from its light atlas with linear filtering.
        TextureFilter = TextureFilterEnum.Linear;
        LightMask = 0;
        Visible = false;
    }

    /// <summary>What it hands its look, for the checks.</summary>
    internal ShaderMaterial Look => _look;

    /// <summary>The rectangle it draws, about itself.</summary>
    internal Rect2 Drawn => _covers;

    /// <summary>Draws nothing until its light next shows it.</summary>
    internal void Rest()
    {
        if (!_shown)
            return;
        _shown = false;
        Visible = false;
    }

    /// <summary>
    /// Shows <paramref name="light"/> as it is now: its picture <paramref name="picture"/> over
    /// <paramref name="covers"/> about itself, standing at <paramref name="at"/> on the canvas, which the field shows
    /// by <paramref name="toField"/>, in its colour, its shadows read with <paramref name="taps"/> taps from
    /// <paramref name="row"/> (none for a light that casts none on what reads this field). Only what has changed is
    /// handed on.
    /// </summary>
    internal void Show(PointLight2D light, Texture2D picture, Rect2 covers, Transform2D at, Transform2D toField, int taps, Texture2D? row)
    {
        if (!_shown)
        {
            _shown = true;
            Visible = true;
        }

        bool lookChanged = taps != _taps;
        if (lookChanged)
        {
            _taps = taps;
            _look.Shader = LookOf(_kind, taps);
        }

        if (lookChanged || picture != _picture)
            _look.SetShaderParameter(PictureUniform, picture);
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

        Color colour = light.Color;
        if (lookChanged || colour != _colour)
        {
            _colour = colour;
            _look.SetShaderParameter(LightUniform, new Vector3(colour.R, colour.G, colour.B));
        }

        // Godot counts a light's height in the display's pixels, its own by the canvas's scale: here the place is
        // counted in the canvas's pixels and the height left as it is.
        Vector2 lightAt = (toField * at).Origin;
        if (lookChanged || lightAt != _lightAt)
        {
            _lightAt = lightAt;
            _look.SetShaderParameter(LightAtUniform, lightAt);
        }

        float toCanvas = 2f / (toField.X.Length() + toField.Y.Length());
        if (lookChanged || toCanvas != _toCanvas)
        {
            _toCanvas = toCanvas;
            _look.SetShaderParameter(ToCanvasUniform, toCanvas);
        }

        float height = light.Height;
        if (lookChanged || height != _height)
        {
            _height = height;
            _look.SetShaderParameter(HeightUniform, height);
        }

        if (taps == 0)
            return;
        if (row is null)
            throw new InvalidOperationException($"{light.GetPath()} casts shadows on a field of the kind {_kind} and was handed no row of them.");

        if (lookChanged || !ReferenceEquals(row, _row))
        {
            _row = row;
            _look.SetShaderParameter(RowUniform, row);
        }

        if (lookChanged || covers.Size != _farOf)
        {
            _farOf = covers.Size;
            _look.SetShaderParameter(FarUniform, 1f / ShadowRow.Far(covers.Size));
        }

        Transform2D toLight = (toField * at).AffineInverse();
        if (lookChanged || toLight != _toLight)
        {
            _toLight = toLight;
            _look.SetShaderParameter(ToLightXUniform, new Vector3(toLight.X.X, toLight.Y.X, toLight.Origin.X));
            _look.SetShaderParameter(ToLightYUniform, new Vector3(toLight.X.Y, toLight.Y.Y, toLight.Origin.Y));
        }

        // Godot's distance between taps: a texel, and the light's smoothing more.
        float tap = 1f / ShadowRow.Width * (1f + light.ShadowFilterSmooth);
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
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        // The picture is drawn for its rectangle and its texels' size alone: its look reads it as numbers.
        if (_picture is not null)
            DrawTextureRect(_picture, _covers, tile: false);
    }
}
