using Engine.Actors.Components;
using Engine.Core;
using Engine.Shared;
using Engine.World;
using Engine.World.Objects;
using Godot;

namespace Game.Effects;

/// <summary>
/// The Morph Ball lying in the room as a 3D model (the experiment of #3999), in place of its item's pictures, which are
/// made clear and go on being read by everything of play as before. Its pictures show a ball within a ball: a shell,
/// its rim white (or yellow) about a dark blue band and a black ring, round a core of pink (or yellow) with a bright
/// glint, the two looks taking turns as the item's timeline steps. Here the shell is a sphere seen through, its edge
/// going from the band's blue to the rim's colour and its inside black, and the core a shining sphere within it, lit
/// from above and to the left so the glint stands on it; each takes its colours from whichever look the item shows
/// now. It is drawn at the window's size where the item's picture lies, at its depth, and takes the room's light and
/// dark as the picture would; and it shines strongly over that (the owner's, #4382), drawn again on itself brought back up
/// to its own colours whatever the dark, but never past them, and throws a light about it in its core's colour. With
/// effects in depth switched off the item's pictures show and the light alone is left, thrown from them (#4638).
/// Every item carries one (game/objects/item/item.tscn), and it is the Morph Ball's alone, wherever a world lays it: on
/// an item of any other type it leaves at once, that item's pictures shown as they are (#4935).
/// Presentation alone: nothing of play reads it.
/// </summary>
public partial class MorphBallInDepth : Node2D
{
    /// <summary>
    /// Its looks' uniforms, each named once: a name given as text is made a new name each time it is set, an
    /// object the collector must finalize.
    /// </summary>
    private static readonly StringName BandUniform = "band";
    private static readonly StringName RimUniform = "rim";

    /// <summary>The colours of one of the item's two looks: its shell's rim, its shell's band, and its core.</summary>
    private sealed record Look(Color Rim, Color Band, Color Core);

    /// <summary>The look of the picture whose name ends "primary": the rim white, the core pink.</summary>
    private static readonly Look Primary = new(Color.Color8(255, 255, 255), Color.Color8(41, 57, 140), Color.Color8(222, 57, 148));

    /// <summary>The look of the picture whose name ends "alternate": the rim and the core yellow.</summary>
    private static readonly Look Alternate = new(Color.Color8(255, 181, 0), Color.Color8(41, 57, 140), Color.Color8(255, 181, 0));

    /// <summary>The shell's radius, and the core's, in pixels of the game, as the pictures draw them.</summary>
    private const float ShellRadius = 7.5f, CoreRadius = 4.6f;

    private const string ShellShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_always;
        uniform vec3 band : source_color;
        uniform vec3 rim : source_color;
        void fragment() {
            if (!FRONT_FACING) {
                // Its inside, seen past the core: the black ring.
                ALBEDO = vec3(0.0);
                ALPHA = 1.0;
            } else {
                // Seen straight on it is clear, and toward its edge the band's blue and then the rim's colour.
                float edge = 1.0 - abs(dot(NORMAL, VIEW));
                // As the pictures draw it: the band from some five and a half pixels out, the rim from some six and a half.
                ALBEDO = mix(band, rim, smoothstep(0.45, 0.58, edge));
                ALPHA = smoothstep(0.24, 0.34, edge);
            }
        }
        """;

    /// <summary>
    /// The core for a card that cannot be given Godot's lighting: the same look as its material's, its light worked out
    /// here, from where and as strong as the scene's is (the key light and the light about it, below).
    /// </summary>
    private const string CoreUnlitCode = """
        shader_type spatial;
        render_mode unshaded;
        uniform vec3 colour : source_color;
        """ + WorkedOutLight.Code + """
        void fragment() {
            ALBEDO = worked_out_light(colour, vec3(0.0), normalize(NORMAL), VIEW, vec3(-0.526541, 0.573576, 0.627507), 1.1, 0.55, 0.2, 1.0, 0.0, 0.0, true);
        }
        """;

    private static readonly StringName ColourUniform = "colour";

    private readonly SubViewport _scene = new()
    {
        Name = "Scene", OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, Size = new Vector2I(16, 16),
        RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
    };

    private readonly Camera3D _camera = new()
    {
        Name = "Camera", Projection = Camera3D.ProjectionType.Orthogonal, Size = 16, Near = 1, Far = 100, Position = new Vector3(0, 0, 50),
        Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.ClearColor,
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.55f,
        },
    };

    private readonly ShaderMaterial _shell = new() { Shader = new Shader { Code = ShellShader } };
    private readonly Material _core = CardFault.LightingIn3D.IsHere
        ? new ShaderMaterial { Shader = new Shader { Code = CoreUnlitCode } }
        : new StandardMaterial3D { Roughness = 0.2f, MetallicSpecular = 1 };
    private readonly Sprite2D _shown = new() { Name = "Shown" };

    /// <summary>
    /// Its shining: the ball drawn again over itself and added on, as much of each pixel's colour as the world's dark
    /// takes from it, so it shows at its own colours however dark the room, and never past them (#4382).
    /// </summary>
    private const string ShineCode = """
        shader_type canvas_item;
        render_mode blend_add, unshaded;
        uniform float shining = 1.0;
        void fragment() {
            vec4 seen = texture(TEXTURE, UV);
            COLOR = vec4(seen.rgb * max(1.0 - 1.0 / shining, 0.0), seen.a);
        }
        """;

    private static readonly StringName ShiningUniform = "shining";

    private readonly ShaderMaterial _shineLook = new() { Shader = new Shader { Code = ShineCode } };

    private readonly Sprite2D _shine = new() { Name = "Shine" };

    /// <summary>How strongly its light falls, at the usual darkness.</summary>
    private const float Strength = 1.6f;

    /// <summary>The light it throws about it, in its core's colour: strong, reaching some three tiles.</summary>
    private readonly PointLight2D _light = new()
    {
        Name = "Light", Texture = LightPictures.Round, TextureScale = 0.35f, Energy = Strength, Height = 60,
        ShadowEnabled = true, ShadowFilter = Light2D.ShadowFilterEnum.Pcf5,
    };

    public MorphBallInDepth()
    {
        _scene.AddChild(_camera);
        // A light from above and to the left, so the core shows its roundness and its glint.
        _scene.AddChild(new DirectionalLight3D { Name = "Key", Rotation = new Vector3(Mathf.DegToRad(-35), Mathf.DegToRad(-40), 0), LightEnergy = 1.1f });
        _scene.AddChild(new MeshInstance3D
        {
            Name = "Core", Mesh = new SphereMesh { Radius = CoreRadius, Height = CoreRadius * 2, RadialSegments = 32, Rings = 16 }, MaterialOverride = _core,
        });
        _scene.AddChild(new MeshInstance3D
        {
            Name = "Shell", Mesh = new SphereMesh { Radius = ShellRadius, Height = ShellRadius * 2, RadialSegments = 32, Rings = 16 }, MaterialOverride = _shell,
        });
        AddChild(_scene);
        _shown.Texture = _scene.GetTexture();
        AddChild(_shown);
        _shine.Texture = _scene.GetTexture();
        _shine.Material = _shineLook;
        AddChild(_shine);
        GlowLight.Throw(_light);
        AddChild(_light);
    }

    /// <inheritdoc/>
    public override void _Ready() => _camera.Current = true;

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (GetParent().GetChildren().OfType<ActorVisual>().FirstOrDefault() is not { } visual || FindRoom() is not { } room)
        {
            Hide3D();
            return;
        }

        // The item has its pictures, so it has read its type: on any but the Morph Ball the model has nothing to show.
        if (GetParent<Item>().Type.GrantsEquipment != Data.Equipment.MorphBall)
        {
            Hide3D();
            QueueFree();
            return;
        }

        // With effects in depth switched off, the ball's own picture shows, and only the model's light is left of
        // this, thrown about it from its picture as from the model (#4638).
        bool inDepth = room.Session.Light.Shows(Engine.World.Look.InDepth);
        visual.Modulate = inDepth ? new Color(1, 1, 1, 0) : Colors.White;
        if (!visual.IsVisibleInTree() || visual.ShownPicture is null)
        {
            Hide3D();
            return;
        }

        Look look = Path.GetFileNameWithoutExtension(visual.Picture).EndsWith("alternate", StringComparison.Ordinal) ? Alternate
            : Path.GetFileNameWithoutExtension(visual.Picture).EndsWith("primary", StringComparison.Ordinal) ? Primary
            : throw new InvalidOperationException($"The Morph Ball's picture \"{visual.Picture}\" is neither of its two looks.");
        if (!inDepth)
        {
            _shown.Visible = false;
            _shine.Visible = false;
            Throw(room, visual.Position + visual.ShownMiddle, look);
            return;
        }

        _shell.SetShaderParameter(BandUniform, look.Band);
        _shell.SetShaderParameter(RimUniform, look.Rim);
        if (_core is ShaderMaterial unlit)
            unlit.SetShaderParameter(ColourUniform, look.Core);
        else
            ((StandardMaterial3D)_core).AlbedoColor = look.Core;

        // Drawn at the window's size: as many of the window's pixels to each of the game's as the display shows.
        PixelRect shown = room.Session.Shown.RectOf(room.Session.Camera);
        float each = Math.Max(1f, (float)GamePicture.PixelsAround(this).Y / shown.Height);
        int across = Mathf.CeilToInt(ShellRadius * 2 * each);
        if (_scene.Size.X != across)
            _scene.Size = new Vector2I(across, across);
        _camera.Size = ShellRadius * 2;
        _shown.Visible = true;
        _shown.Position = visual.Position + visual.ShownMiddle;
        _shown.Scale = new Vector2(ShellRadius * 2 / across, ShellRadius * 2 / across);
        (_shown.ZIndex, _shown.ZAsRelative) = (visual.ZIndex, visual.ZAsRelative);
        // Its shining and its light: the shining lies over it at its depth; the light stands at its middle, its core's colour.
        _shine.Visible = true;
        (_shine.Position, _shine.Scale, _shine.ZIndex, _shine.ZAsRelative) = (_shown.Position, _shown.Scale, _shown.ZIndex, _shown.ZAsRelative);
        _shineLook.SetShaderParameter(ShiningUniform, room.Session.Light.Shining.R);
        Throw(room, _shown.Position, look);
    }

    /// <summary>Throws its light from <paramref name="middle"/> in its core's colour, while the room is lit.</summary>
    private void Throw(Room room, Vector2 middle, Look look)
    {
        _light.Enabled = room.Session.Light.Shows(Engine.World.Look.Lighting);
        // At the share every light is given (#4673).
        _light.Energy = Strength * room.Session.Light.Given;
        _light.Position = middle;
        _light.Color = look.Core;
    }

    /// <summary>Shows nothing of the ball in depth: not the ball, its shining nor its light.</summary>
    private void Hide3D()
    {
        _shown.Visible = false;
        _shine.Visible = false;
        _light.Enabled = false;
    }

    /// <summary>The room it is in: the nearest above it.</summary>
    private Room? FindRoom()
    {
        for (Node? node = GetParent(); node is not null; node = node.GetParent())
        {
            if (node is Room room)
                return room;
        }

        return null;
    }
}
