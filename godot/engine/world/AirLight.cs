using Godot;

namespace Engine.World;

/// <summary>
/// The air of a room, as a lamp's beam shows in it (the experiment of #3999): a faint glow where a light falls through
/// the open room, none within rock (<see cref="TerrainShadows.Depth"/>), in front of all the room's tiles (the open part of a
/// rock's edge tile glows as the mid-ground beside it does) and behind what stands in the room, over its
/// backdrop, so a beam crossing open space shows where nothing in the room stands for it to light. Only the lights
/// that reach it show in it (<see cref="Mask"/>: Samus's visor and lamps like hers), and what casts shadows stops
/// them as it stops all light. It covers the room's terrain; its terrain makes it, and makes the air over the tiles'
/// pieces drawn in front apart (<see cref="FrontAirLight"/>).
/// <para>
/// It is no item Godot lights (#4737, #4892): Godot works a light out again for every lit item at every pixel, and
/// the air, lit whole by every lamp, was the dearest of a room's layers. It is one rectangle the room's size, added on
/// at the air's depth, that gives back a share (<see cref="Glow"/>) of the light the world's fields hold for the air
/// at each pixel (<see cref="LightFields.Kind.Air"/>), where the room is open. A light is on the air by its own bits,
/// as it was; none is left out and no count of them is capped, where Godot hands one item 15 lights and drops the
/// rest.
/// </para>
/// Presentation alone: nothing of play reads it.
/// </summary>
public partial class AirLight : Node2D
{
    /// <summary>
    /// Its look's uniforms, each named once: a name given as text is made a new name each time it is set, an
    /// object the collector must finalize.
    /// </summary>
    private static readonly StringName DepthUniform = "depth";
    private static readonly StringName GlowUniform = "glow";
    private static readonly StringName LightUniform = "light_air";
    private static readonly StringName RoomSizeUniform = "room_size";

    /// <summary>The light mask of the air: a light that shows in it reaches this.</summary>
    public const int Mask = 4;

    /// <summary>
    /// The light mask of the air over the pieces of the room's tiles drawn in front of the player: a light that shows in
    /// it reaches this, as every light shown in the air does but one thrown from behind the front (<see cref="BehindFront"/>).
    /// </summary>
    public const int FrontMask = 64;

    /// <summary>How much of a light the air gives back.</summary>
    internal const float Glow = 0.12f;

    /// <summary>
    /// Has <paramref name="lamp"/> show in the air, the air over the tiles drawn in front too, and its shadows fall
    /// there: what is lit takes a light's shadows only where its own light mask is among those the light casts shadows for.
    /// </summary>
    public static void ShowIn(PointLight2D lamp)
    {
        ArgumentNullException.ThrowIfNull(lamp);
        lamp.RangeItemCullMask |= Mask | FrontMask;
        lamp.ShadowItemCullMask |= Mask | FrontMask;
    }

    private const string Code = """
        shader_type canvas_item;
        render_mode blend_add, unshaded;
        // As much as every light is given (WorldLight.Given, #4673).
        global uniform float light_given;
        uniform sampler2D depth : filter_linear, repeat_disable;
        // The light the world's fields hold for the air, and where on them a place on the display lies; no light for
        // an air in no world.
        uniform sampler2D light_air : filter_linear, repeat_disable, hint_default_black;
        uniform vec2 light_scale = vec2(1.0);
        uniform float glow;
        uniform vec2 room_size;
        uniform vec2 shown_at;
        uniform vec2 shown_scale;
        uniform vec2 display_size;
        uniform vec2 unturn_x = vec2(1.0, 0.0);
        uniform vec2 unturn_y = vec2(0.0, 1.0);
        uniform vec2 unturn_o = vec2(0.0, 0.0);
        void fragment() {
            // Only the open room has air: none glows within rock, behind a tile's rough edge.
            vec2 shown = (SCREEN_UV * display_size - shown_at) / shown_scale;
            vec2 room = unturn_x * shown.x + unturn_y * shown.y + unturn_o;
            float open = 1.0 - smoothstep(0.0, 0.04, texture(depth, room / room_size).r);
            float takes = open * light_given * glow;
            // Air that takes none of any light adds nothing (#4608).
            if (takes == 0.0) {
                discard;
            }
            COLOR = vec4(texture(light_air, SCREEN_UV * light_scale).rgb * takes, 1.0);
        }
        """;

    private static readonly Shader Surface = new() { Code = Code };

    private readonly ShaderMaterial _look = new() { Shader = Surface };
    private readonly LightFields.Reader _light;
    private Vector2 _size;

    public AirLight()
    {
        Material = _look;
        _look.SetShaderParameter(GlowUniform, Glow);
        _light = new LightFields.Reader(_look, (LightUniform, LightFields.Kind.Air));
        ZAsRelative = false;
        ZIndex = RoomDepth.Air;

        // Godot hands it no light: it reads the world's fields.
        LightMask = 0;
    }

    /// <summary>Takes how deep each of the room's pixels lies in rock, over a room <paramref name="size"/> pixels across: none of it is air.</summary>
    internal void Follow(Texture2D depth, Vector2 size)
    {
        _look.SetShaderParameter(DepthUniform, depth);
        _look.SetShaderParameter(RoomSizeUniform, size);
        _size = size;
        QueueRedraw();
    }

    /// <summary>Has it read the rock where a pixel of the room, shown turned by <paramref name="turn"/>, lies with the room level.</summary>
    internal void Turn(Transform2D turn) => TerrainLight.ShowUnturn(_look, turn.AffineInverse());

    /// <inheritdoc/>
    public override void _ExitTree() => _light.Forget();

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        TerrainLight.ShowRoomPlace(this, _look);
        _light.Follow(this);
    }

    /// <summary>Its one rectangle: the room's size, at its own place, which does not turn with a room shown turned.</summary>
    public override void _Draw() => DrawRect(new Rect2(Vector2.Zero, _size), Colors.White);
}
