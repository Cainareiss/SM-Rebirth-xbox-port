using Engine.Core;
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
/// It draws its light by a pass of its own (#4737), and is no item Godot lights: Godot works a light out again for
/// every lit item at every pixel, and the air, lit whole by every lamp, was the dearest of a room's layers. Once a
/// frame, what the air takes at each pixel of the display is drawn into a surface the display's size; and each light
/// that reaches the air is one rectangle added on at the air's depth (<see cref="AirBeam"/>), its shadows read from a
/// row made from the outlines Godot casts from (<see cref="AirShadowRow"/>, <see cref="ShadowOutlines"/>). A light is
/// on the air by its own bits, as it was, and is drawn when Godot would have handed it to the air (<see cref="Reaches"/>);
/// none is left out and no count of them is capped, where Godot hands one item 15 lights and drops the rest. A light
/// it cannot draw throws. It looks after everything else of a frame has run, so a light made or moved late in a frame
/// is in that frame's air. With no light to draw on the display, or the lighting switched off, it draws nothing, its
/// surface neither.
/// </para>
/// Presentation alone: nothing of play reads it.
/// </summary>
public partial class AirLight : Node2D
{
    /// <summary>
    /// Its looks' uniforms, each named once: a name given as text is made a new name each time it is set, an
    /// object the collector must finalize.
    /// </summary>
    private static readonly StringName DepthUniform = "depth";
    private static readonly StringName RoomSizeUniform = "room_size";
    private static readonly StringName ToAirXUniform = "to_air_x";
    private static readonly StringName ToAirYUniform = "to_air_y";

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
    /// there: an item takes a light's shadows only where its own light mask is among those the light casts shadows for.
    /// </summary>
    public static void ShowIn(PointLight2D lamp)
    {
        ArgumentNullException.ThrowIfNull(lamp);
        lamp.RangeItemCullMask |= Mask | FrontMask;
        lamp.ShadowItemCullMask |= Mask | FrontMask;
    }

    /// <summary>
    /// Whether the air's pass draws <paramref name="light"/>: whether Godot would hand it to an item at the air's depth
    /// on the main canvas that carried the air's light mask. It carries the air's bit, is enabled, shown and not the
    /// editor's alone, and the depths and the layers it lights hold the air's. A light on the air that is not added on
    /// throws: a rectangle added on cannot draw it.
    /// </summary>
    internal static bool Reaches(PointLight2D light)
    {
        if ((light.RangeItemCullMask & Mask) == 0 || !light.Enabled || !light.IsVisibleInTree() || light.EditorOnly)
            return false;
        if (light.BlendMode != Light2D.BlendModeEnum.Add)
            throw new InvalidOperationException($"{light.GetPath()} shows in the air and is blended as {light.BlendMode}: the air's light can only add a light on.");
        return light.RangeZMin <= RoomDepth.Air && light.RangeZMax >= RoomDepth.Air && light.RangeLayerMin <= 0 && light.RangeLayerMax >= 0;
    }

    private const string Code = """
        shader_type canvas_item;
        render_mode blend_disabled, unshaded;
        global uniform float light_given;
        uniform sampler2D depth : filter_linear, repeat_disable;
        uniform vec2 room_size;
        uniform vec2 shown_at;
        uniform vec2 shown_scale;
        uniform vec2 display_size;
        uniform vec2 unturn_x = vec2(1.0, 0.0);
        uniform vec2 unturn_y = vec2(0.0, 1.0);
        uniform vec2 unturn_o = vec2(0.0, 0.0);
        uniform vec3 to_air_x;
        uniform vec3 to_air_y;
        void fragment() {
            vec2 pixel = SCREEN_UV * display_size;
            // Only over the air's own rectangle: the room's size, at the air's own place, which does not turn with a
            // room shown turned.
            vec2 in_air = vec2(dot(to_air_x, vec3(pixel, 1.0)), dot(to_air_y, vec3(pixel, 1.0)));
            float drawn = (in_air.x >= 0.0 && in_air.y >= 0.0 && in_air.x < room_size.x && in_air.y < room_size.y) ? 1.0 : 0.0;
            // Only the open room has air: none glows within rock, behind a tile's rough edge.
            vec2 shown = (pixel - shown_at) / shown_scale;
            vec2 room = unturn_x * shown.x + unturn_y * shown.y + unturn_o;
            float open = 1.0 - smoothstep(0.0, 0.04, texture(depth, room / room_size).r);
            // What the air takes of any light, as much as every light is given (WorldLight.Given, #4673), but for its
            // glow, so that the surface's 8 bits hold it finely: a light's rectangle multiplies the glow back in.
            COLOR = vec4(open * drawn * light_given, 0.0, 0.0, 1.0);
        }
        """;

    private static readonly Shader Surface = new() { Code = Code };

    private readonly ShaderMaterial _look = new() { Shader = Surface };

    /// <summary>
    /// What holds its lights' rectangles: no canvas item, so that they are on the air's canvas and nothing that moves
    /// the air moves them (a shake throws the room's rock and its air about, and no light).
    /// </summary>
    private readonly Node _held = new() { Name = "Beams" };

    /// <summary>Each light it has met that carries the air's bit, with its rectangle; none for a light of another canvas.</summary>
    private readonly Dictionary<PointLight2D, AirBeam?> _beams = [];

    private WorldLight? _world;
    private SubViewport? _surface;
    private ColorRect? _taken;
    private Vector2I _surfaceSize;
    private bool _drawn;
    private Transform2D? _toAir;

    public AirLight()
    {
        // After everything else of a frame: a light made, moved or switched late in a frame is in that frame's air.
        ProcessPriority = int.MaxValue;
        AddChild(_held, forceReadableName: false, InternalMode.Back);
    }

    /// <summary>Takes how deep each of the room's pixels lies in rock, over a room <paramref name="size"/> pixels across: none of it is air.</summary>
    internal void Follow(Texture2D depth, Vector2 size)
    {
        _look.SetShaderParameter(DepthUniform, depth);
        _look.SetShaderParameter(RoomSizeUniform, size);
    }

    /// <summary>Has it read the rock where a pixel of the room, shown turned by <paramref name="turn"/>, lies with the room level.</summary>
    internal void Turn(Transform2D turn) => TerrainLight.ShowUnturn(_look, turn.AffineInverse());

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        if (_world is not { } world)
            return;
        world.LightLeft -= Left;
        world.ShadowsChanged -= ShadowsChanged;
        _world = null;
        foreach (AirBeam? beam in _beams.Values)
        {
            if (beam is null)
                continue;
            _held.RemoveChild(beam);
            beam.Free();
        }

        _beams.Clear();
        DrawSurface(false);
    }

    /// <summary>A light that left the game takes its rectangle with it.</summary>
    private void Left(Light2D light)
    {
        if (light is not PointLight2D point || !_beams.Remove(point, out AirBeam? beam) || beam is null)
            return;
        _held.RemoveChild(beam);
        beam.Free();
    }

    /// <summary>What casts shadows changed in <paramref name="area"/> of the canvas: each row that reaches it is made again.</summary>
    private void ShadowsChanged(Rect2 area)
    {
        foreach (AirBeam? beam in _beams.Values)
            beam?.ShadowsChanged(area);
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_world is null)
        {
            // A terrain in no room has no session, so no light to follow: its air shows none.
            if (GetParent()?.GetParent() is not Room room)
                return;
            _world = room.Session.Light;
            _world.LightLeft += Left;
            _world.ShadowsChanged += ShadowsChanged;
        }

        WorldLight world = _world;
        int shown = 0;
        bool followed = false;

        // With the lighting switched off, or the air hidden, it looks at no light.
        if (world.Shows(Look.Lighting) && IsVisibleInTree())
        {
            Transform2D toDisplay = GetViewportTransform();
            Vector2I size = GamePicture.PixelsAround(this);
            var display = new Rect2(Vector2.Zero, size);
            foreach (Light2D light in world.Lights)
            {
                if (light is not PointLight2D point)
                {
                    if ((light.RangeItemCullMask & Mask) != 0)
                        throw new InvalidOperationException($"{light.GetPath()} shows in the air and is a {light.GetType().Name}: the air's light draws a point light's rectangle, and it has none.");
                    continue;
                }

                if (!Reaches(point) || point.Texture is not { } picture)
                {
                    if (_beams.Count > 0 && _beams.TryGetValue(point, out AirBeam? resting))
                        resting?.Rest();
                    continue;
                }

                if (!_beams.TryGetValue(point, out AirBeam? beam))
                    _beams[point] = beam = point.GetCanvas() == GetCanvas() ? Beam() : null;
                if (beam is null)
                    continue;

                // What casts is followed once a frame, and only on a frame with a light on the air.
                if (!followed)
                {
                    followed = true;
                    foreach (ShadowOutlines outlines in world.Casting)
                        outlines.Follow();
                }

                if (beam.Follow(point, picture, toDisplay, display, world.Casting))
                    shown++;
            }

            if (shown > 0)
                ShowSurface(toDisplay, size);
        }
        else if (_drawn)
        {
            foreach (AirBeam? beam in _beams.Values)
                beam?.Rest();
        }

        DrawSurface(shown > 0);
    }

    /// <summary>A rectangle for a light newly met, and the surface it reads if this is the first.</summary>
    private AirBeam Beam()
    {
        if (_surface is null)
        {
            // Held beneath the air, so within the game's own picture: Godot draws a picture held within another before
            // it, so the rectangles read this frame's surface.
            _surface = new SubViewport
            {
                Name = "Taken", Disable3D = true, TransparentBg = false, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
                CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest,
            };
            _taken = new ColorRect { Material = _look, Color = Colors.White };
            _surface.AddChild(_taken);
            AddChild(_surface, forceReadableName: false, InternalMode.Back);
        }

        var beam = new AirBeam(_surface.GetTexture());
        _held.AddChild(beam);
        return beam;
    }

    /// <summary>Has the surface drawn this frame, or not: it is drawn only on a frame with a light to draw.</summary>
    private void DrawSurface(bool drawn)
    {
        if (drawn == _drawn)
            return;
        _drawn = drawn;
        _surface!.RenderTargetUpdateMode = drawn ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
    }

    /// <summary>
    /// Has the surface, the display's size (<paramref name="size"/>) whatever that is, read where the room and the
    /// air's own rectangle lie on the display now; the canvas shown on the display by <paramref name="toDisplay"/>.
    /// </summary>
    private void ShowSurface(Transform2D toDisplay, Vector2I size)
    {
        if (size != _surfaceSize)
        {
            _surfaceSize = size;
            _surface!.Size = size;
            _taken!.Size = size;
        }

        TerrainLight.ShowRoomPlace(this, _look);
        Transform2D toAir = (toDisplay * GlobalTransform).AffineInverse();
        if (toAir == _toAir)
            return;
        _toAir = toAir;
        _look.SetShaderParameter(ToAirXUniform, new Vector3(toAir.X.X, toAir.Y.X, toAir.Origin.X));
        _look.SetShaderParameter(ToAirYUniform, new Vector3(toAir.X.Y, toAir.Y.Y, toAir.Origin.Y));
    }
}
