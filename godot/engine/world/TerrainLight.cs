using Engine.Core;
using Godot;

namespace Engine.World;

/// <summary>
/// The light that falls on a room's tiles (the experiment of #3999), drawn apart from the tiles themselves, which take
/// none: the tiles drawn again, black, and added on, so that only the light on them shows, faded the
/// deeper into rock it falls, from all of it at the surface to none <see cref="TerrainShadows.Reach"/> pixels in, so a
/// lit face shows a soft skin of light rather than a lit block. How deep each pixel lies comes from the terrain's
/// shadows (<see cref="TerrainShadows.Depth"/>): an open tile's picture, a wall she walks in front of, lies in none,
/// and takes all the light on it. A terrain has four: one for its tiles, one for its open tiles' pictures at their own
/// depth, one at their own depth for the part of its solid tiles in front of the room's things, and one for the cave
/// wall's open pixels in its tiles' parts drawn in front (<see cref="Part.Open"/>); a turning floor that is the room's picture has one too
/// (<see cref="TurningFloor"/>), lighting only what of its picture lies in rock, and finding how deep in rock a pixel
/// of it lies by where the pixel lies with the floor level (<see cref="Unturn"/>).
/// <para>
/// It is no item Godot lights (#4892): it reads the light the world's fields hold for the rock where it is drawn
/// (<see cref="LightFields"/>), how much of it stands over each pixel (<see cref="LightFields.Kind.Over"/>) and which
/// way it comes from (<see cref="LightFields.Kind.Way"/>), and takes of it what a surface facing as its picture's
/// surface does would: all that stands over one facing whoever looks on, more of what comes from the side one
/// turned towards it faces, in the colour of the light there. No light is left out and no count of them is capped.
/// </para>
/// Presentation alone: nothing of play reads it.
/// </summary>
public partial class TerrainLight : Node2D
{
    /// <summary>
    /// Its looks' uniforms, each named once: a name given as text is made a new name each time it is set, an
    /// object the collector must finalize.
    /// </summary>
    private static readonly StringName DepthUniform = "depth";
    private static readonly StringName DisplaySizeUniform = "display_size";
    private static readonly StringName LightOverUniform = "light_over";
    private static readonly StringName LightWayUniform = "light_way";
    private static readonly StringName PartUniform = "part";
    private static readonly StringName RoomSizeUniform = "room_size";
    private static readonly StringName ShownAtUniform = "shown_at";
    private static readonly StringName ShownScaleUniform = "shown_scale";
    private static readonly StringName UnturnOUniform = "unturn_o";
    private static readonly StringName UnturnXUniform = "unturn_x";
    private static readonly StringName UnturnYUniform = "unturn_y";

    private const string Code = """
        shader_type canvas_item;
        render_mode blend_add, unshaded;
        uniform sampler2D depth : filter_linear, repeat_disable;
        uniform vec2 room_size;
        // The light the world's fields hold for the rock: how much stands over each pixel, and which way it comes
        // from by how bright it is; and where on them a place on the display lies. No light for one in no world.
        uniform sampler2D light_over : filter_linear, repeat_disable, hint_default_black;
        uniform sampler2D light_way : filter_linear, repeat_disable, hint_default_black;
        uniform vec2 light_scale = vec2(1.0);
        // Where the room's first pixel lies on the display, and how many of the display's pixels one of the room's
        // spans: which of the room's pixels this is is worked out from where on the display it falls.
        uniform vec2 shown_at;
        uniform vec2 shown_scale;
        uniform vec2 display_size;
        // Where a room's pixel as it is shown lies with the room level, and which of the room it lights: all of it (0),
        // only what lies in rock (1), or only what lies in the open (2).
        uniform vec2 unturn_x = vec2(1.0, 0.0);
        uniform vec2 unturn_y = vec2(0.0, 1.0);
        uniform vec2 unturn_o = vec2(0.0, 0.0);
        uniform int part = 0;
        // As much as every light is given (WorldLight.Given, #4673).
        global uniform float light_given;
        void fragment() {
            vec2 shown = (SCREEN_UV * display_size - shown_at) / shown_scale;
            vec2 room = unturn_x * shown.x + unturn_y * shown.y + unturn_o;
            // How far into rock this pixel lies, as a share of how far light reaches; the light falls away smoothly.
            float deep = texture(depth, room / room_size).r;
            float inRock = step(0.02, deep);
            float left = (1.0 - deep) * (part == 1 ? inRock : part == 2 ? 1.0 - inRock : 1.0);
            // A clear pixel of a tile takes none, whatever colour it keeps. Strong at the face, so even dark rock shows
            // the light on its edge, and fading evenly into the rock.
            vec4 tile = texture(TEXTURE, UV);
            // As much as every light is given (WorldLight.Given, #4673).
            vec3 takes = tile.rgb * tile.a * left * 1.8 * light_given;
            // A pixel that takes none of any light adds nothing: it is let go before the light is read for it (#4608).
            if (takes == vec3(0.0)) {
                discard;
            }
            // What stands over the pixel, by how far its surface faces whoever looks on; and what comes from the
            // side, by how far its surface is turned that way, in the colour of the light there. The ways were
            // each moved from -1..1 to 0..1 by the brightness as they were added, and are moved back.
            vec2 at = SCREEN_UV * light_scale;
            vec3 over = texture(light_over, at).rgb;
            vec3 from = texture(light_way, at).rgb;
            vec2 way = 2.0 * from.rg - from.bb;
            float bright = dot(over, vec3(0.299, 0.587, 0.114));
            vec3 tint = bright > 0.00001 ? over / bright : vec3(1.0);
            vec3 faces = normalize(NORMAL);
            // Nothing of the tiles' own colour is added: only the light on them.
            COLOR = vec4(takes * max(vec3(0.0), faces.z * over + tint * (faces.x * way.x + faces.y * way.y)), COLOR.a);
        }
        """;

    private static readonly Shader Look = new() { Code = Code };

    private readonly ShaderMaterial _look = new() { Shader = Look };
    private readonly LightFields.Reader _light;

    /// <summary>What it lights, drawn on it, for one that lights no terrain's tiles; a terrain draws its tiles in pieces beneath it (<see cref="TileChunks"/>).</summary>
    internal Action<CanvasItem>? Draws { get; init; }

    /// <summary>What lies at the room's first pixel, for one that does not itself: by default, itself.</summary>
    internal CanvasItem? RoomPlace { get; init; }

    /// <summary>Where a pixel of the room as it is now shown lies with the room level; none for one never turned.</summary>
    internal Func<Transform2D>? Unturn { get; init; }

    /// <summary>Which of what it is drawn over it lights.</summary>
    internal enum Part
    {
        /// <summary>All of it, the more the nearer the open.</summary>
        All,

        /// <summary>Only what lies in rock, as a picture of the whole room has its open part behind.</summary>
        Rock,

        /// <summary>
        /// Only what lies in the open: the cave wall's open pixels in a tile's part drawn in front of the room's things,
        /// lit as the wall beside them is (#4334), where the light on the rock's outline in front finds no outline.
        /// </summary>
        Open,
    }

    /// <summary>Which of what it is drawn over it lights: all of it, unless set.</summary>
    internal Part Lights
    {
        init => _look.SetShaderParameter(PartUniform, (int)value);
    }

    public TerrainLight()
    {
        Material = _look;
        _light = new LightFields.Reader(_look, (LightOverUniform, LightFields.Kind.Over), (LightWayUniform, LightFields.Kind.Way));

        // Godot hands it no light: it reads the world's fields.
        LightMask = 0;
    }

    /// <inheritdoc/>
    public override void _ExitTree() => _light.Forget();

    /// <summary>Takes how deep each of the room's pixels lies in rock, over a room <paramref name="size"/> pixels across.</summary>
    internal void Follow(Texture2D depth, Vector2 size)
    {
        _look.SetShaderParameter(DepthUniform, depth);
        _look.SetShaderParameter(RoomSizeUniform, size);
        QueueRedraw();
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        ShowRoomPlace(RoomPlace ?? this, _look);
        _light.Follow(this);
        if (Unturn is not null)
            ShowUnturn(_look, Unturn());
    }

    /// <summary>Hands a look that reads the room's rock where a pixel of the room as shown lies with the room level.</summary>
    internal static void ShowUnturn(ShaderMaterial look, Transform2D unturn)
    {
        look.SetShaderParameter(UnturnXUniform, unturn.X);
        look.SetShaderParameter(UnturnYUniform, unturn.Y);
        look.SetShaderParameter(UnturnOUniform, unturn.Origin);
    }

    /// <summary>
    /// Hands a look that finds the room's pixel from where on the display it falls where the room lies on the display
    /// now: where
    /// <paramref name="item"/>'s first pixel lies on it, how many of its pixels one of the room's spans, and its size.
    /// </summary>
    internal static void ShowRoomPlace(CanvasItem item, ShaderMaterial look)
    {
        Transform2D shown = item.GetViewport().GetFinalTransform() * item.GetCanvasTransform() * item.GetGlobalTransform();
        look.SetShaderParameter(ShownAtUniform, shown.Origin);
        look.SetShaderParameter(ShownScaleUniform, shown.Scale);
        look.SetShaderParameter(DisplaySizeUniform, (Vector2)GamePicture.PixelsAround(item));
    }

    /// <inheritdoc/>
    public override void _Draw() => Draws?.Invoke(this);
}
