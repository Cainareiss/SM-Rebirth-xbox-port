using Engine.Shared;
using Engine.Ui;
using Godot;
using Rebirth.Shaders;

namespace Engine.Core;

/// <summary>
/// Draws every shader the game uses once, out of sight, before play, so that none is compiled the first time
/// something shows it in play, where compiling it held up the frame. Godot keeps what it compiles, by each shader's
/// own text, and the driver keeps it too, so this is done only when what was compiled is not what is used: when the
/// game's shaders (<see cref="ShadersVersion"/>, which the build works out from them), Godot's version, the renderer or
/// the graphics card and its driver have changed since it was last done (<see cref="IsNeeded"/>). It shows how far it
/// has come as a bar under its words, and then tells whoever showed it that the game can begin.
/// </summary>
/// <remarks>
/// <para>
/// The shaders are every one the game's code holds (<see cref="ShaderTexts"/>), each Godot 3D material its code makes
/// (<see cref="MaterialsInCode"/>), Godot's own 2D material in each of the ways it lays a thing down and lights it, and
/// Godot's own shaders for a thing drawn with no material and for shadows. The build writes the first two into this
/// class: a shader's text the game puts together from parts is written whole, as the compiler works it out.
/// </para>
/// <para>
/// Godot compiles a shader again for each of the ways it is drawn. A 2D shader is drawn in each of the ways Godot draws
/// a thing (a rectangle, a nine-patch, a primitive, a polygon, a multimesh), each lit by a light that casts shadows and
/// unlit; a 3D shader is drawn as one mesh, as the game draws its things in depth (none with a multimesh), in a scene
/// lit as the game's 3D scenes are, by a light
/// from one way over light from all about. Shaders of mods (a filter's) are read as the game runs and compiled as
/// they are chosen.
/// </para>
/// </remarks>
[ShaderTexts]
public partial class ShaderSetup : Control
{
    /// <summary>The name of the words the setup shows over its bar.</summary>
    public const string PreparingWords = "shaders_preparing";

    /// <summary>
    /// What the shaders were last drawn for, kept in Godot's own folder of compiled shaders, so that it goes with them
    /// when that folder is emptied.
    /// </summary>
    private const string DoneFile = "user://shader_cache/prepared.txt";

    /// <summary>The light mask of what the setup's light lights; a thing drawn unlit has none.</summary>
    private const int LitMask = 1;

    /// <summary>How large each thing is drawn, in pixels.</summary>
    private const float Side = 8;

    /// <summary>The ways Godot draws a 2D thing, each compiled apart.</summary>
    private enum Drawing
    {
        Rectangle,
        NinePatch,
        Primitive,
        Polygon,
        Multimesh,
    }

    private GameText? _words;
    private Action? _done;
    private Action<Exception>? _failed;

    /// <summary>What it shows: its words, and the bar.</summary>
    private readonly StatusScreen _screen = new("Screen");

    /// <summary>The scene the 2D shaders are drawn in, never shown.</summary>
    private readonly SubViewport _flat = new()
    {
        Name = "Flat", Size = new Vector2I(64, 64), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
    };

    /// <summary>What the 2D things are drawn under.</summary>
    private readonly Node2D _drawn = new() { Name = "Drawn" };

    /// <summary>The scene the 3D shaders are drawn in, never shown.</summary>
    private readonly SubViewport _deep = new()
    {
        Name = "Deep", Size = new Vector2I(64, 64), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
    };

    /// <summary>What is drawn, one material to a step, with what it comes from: its 2D shaders, then its 3D ones.</summary>
    private readonly List<(string From, Material? Material, bool Deep)> _steps = [];

    /// <summary>The step to draw next.</summary>
    private int _next;

    /// <summary>How long the drawing has taken, for the log.</summary>
    private readonly System.Diagnostics.Stopwatch _taken = new();

    /// <summary>The 2D things the last step drew, freed once they have been drawn.</summary>
    private readonly List<Rid> _flatDrawn = [];

    /// <summary>The 3D things the last step drew, freed once they have been drawn.</summary>
    private readonly List<Node> _deepDrawn = [];

    /// <summary>The picture every 2D thing is drawn with, and the light's.</summary>
    private ImageTexture? _picture;

    /// <summary>The mesh every 3D thing, and each 2D multimesh, is drawn with.</summary>
    private readonly QuadMesh _mesh = new() { Size = new Vector2(Side, Side) };

    /// <summary>The multimesh each 2D multimesh draws its one thing with.</summary>
    private Rid _flatMultimesh;

    /// <summary>
    /// What the shaders are compiled for: the game's shaders' version, Godot's version, the renderer, and the graphics
    /// card and its driver.
    /// </summary>
    private static string Stamp()
    {
        Godot.Collections.Dictionary version = Godot.Engine.GetVersionInfo();
        return string.Join('\n',
            ShadersVersion,
            $"{version["string"]} {version["hash"]}",
            RenderingServer.GetCurrentRenderingMethod(),
            RenderingServer.GetCurrentRenderingDriverName(),
            RenderingServer.GetVideoAdapterVendor(),
            RenderingServer.GetVideoAdapterName(),
            RenderingServer.GetVideoAdapterApiVersion());
    }

    /// <summary>
    /// Whether the shaders are to be drawn before play: where anything is drawn, when they were never drawn or were
    /// drawn for another version of them, of Godot, or for another renderer, graphics card or driver.
    /// </summary>
    public static bool IsNeeded => Renderer.Draws && (!Godot.FileAccess.FileExists(DoneFile) || Godot.FileAccess.GetFileAsString(DoneFile) != Stamp());

    /// <summary>A setup that draws the game's shaders, saying so in <paramref name="words"/>, and then calls <paramref name="done"/>.</summary>
    /// <param name="words">The game's words, in the player's language, which hold <see cref="PreparingWords"/>.</param>
    /// <param name="done">Called once every shader is drawn; the setup has taken itself away by then.</param>
    /// <param name="failed">Called with what went wrong, should the drawing fail; the setup draws nothing more.</param>
    public static ShaderSetup Of(GameText words, Action done, Action<Exception> failed)
    {
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(done);
        ArgumentNullException.ThrowIfNull(failed);
        return new ShaderSetup { Name = "ShaderSetup", _words = words, _done = done, _failed = failed };
    }

    private GameText Words => _words ?? throw new InvalidOperationException("The shaders' setup was given no words.");

    /// <inheritdoc/>
    public override void _Ready()
    {
        try
        {
            Prepare();
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    /// <summary>Hands what went wrong to whoever showed the setup, and draws nothing more.</summary>
    private void Fail(Exception exception)
    {
        SetProcess(false);
        (_failed ?? throw new InvalidOperationException("The shaders' setup was given nothing to do should it fail.", exception))(exception);
    }

    /// <summary>Makes the scenes the shaders are drawn in and the list of what is drawn.</summary>
    private void Prepare()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_screen);
        GD.Print("Drawing the game's shaders once before play.");
        _taken.Start();

        Image white = Image.CreateEmpty(16, 16, false, Image.Format.Rgba8);
        white.Fill(Colors.White);
        _picture = ImageTexture.CreateFromImage(white);

        // The 2D scene: a light that casts shadows over every lit thing, and a shape it casts them from.
        _flat.AddChild(_drawn);
        _flat.AddChild(new PointLight2D
        {
            Name = "Light", Texture = _picture, TextureScale = 8, Position = new Vector2(Side, Side), RangeItemCullMask = LitMask,
            ShadowEnabled = true, ShadowItemCullMask = LitMask,
        });
        _flat.AddChild(new LightOccluder2D
        {
            Name = "Shape", Position = new Vector2(Side * 3, Side), OccluderLightMask = LitMask,
            Occluder = new OccluderPolygon2D { Polygon = [new Vector2(0, 0), new Vector2(2, 0), new Vector2(2, 2), new Vector2(0, 2)] },
        });
        AddChild(_flat);

        _flatMultimesh = RenderingServer.MultimeshCreate();
        RenderingServer.MultimeshAllocateData(_flatMultimesh, 1, RenderingServer.MultimeshTransformFormat.Transform2D);
        RenderingServer.MultimeshSetMesh(_flatMultimesh, _mesh.GetRid());
        RenderingServer.MultimeshInstanceSetTransform2D(_flatMultimesh, 0, new Transform2D(0, new Vector2(Side, Side)));

        // The 3D scene, lit as the game's are: a light from one way, over light from all about, and no fog.
        _deep.AddChild(new Camera3D
        {
            Name = "Camera", Projection = Camera3D.ProjectionType.Orthogonal, Size = Side * 2, Near = 1, Far = 100, Position = new Vector3(0, 0, 50),
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black,
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.75f,
            },
        });
        _deep.AddChild(new DirectionalLight3D { Name = "Key", Rotation = new Vector3(Mathf.DegToRad(-40), Mathf.DegToRad(-35), 0) });
        AddChild(_deep);

        // What the card's driver is known to fail at is drawn neither here nor by the game, which shows something else there.
        bool lit = !CardFault.LightingIn3D.IsHere;
        foreach ((string from, string text) in ShaderTexts.Where(shader => lit || !IsDeep(shader.Text) || IsUnlit(shader.Text)))
            _steps.Add((from, new ShaderMaterial { Shader = new Shader { Code = text } }, IsDeep(text)));
        foreach (CanvasItemMaterial.BlendModeEnum blend in Enum.GetValues<CanvasItemMaterial.BlendModeEnum>())
        {
            foreach (CanvasItemMaterial.LightModeEnum light in Enum.GetValues<CanvasItemMaterial.LightModeEnum>())
                _steps.Add(($"CanvasItemMaterial {blend} {light}", new CanvasItemMaterial { BlendMode = blend, LightMode = light }, false));
        }

        foreach ((string from, Material material) in MaterialsInCode().Where(made => lit || made.Material is BaseMaterial3D { ShadingMode: BaseMaterial3D.ShadingModeEnum.Unshaded }))
            _steps.Add(($"{from}: {material.GetClass()}", material, true));

        // Godot's own shaders, for a thing drawn with no material.
        _steps.Add(("Godot's own 2D", null, false));
        if (lit)
            _steps.Add(("Godot's own 3D", null, true));
        ShowProgress();
    }

    /// <summary>Whether a shader's text is a 3D one; a shader of a kind the setup does not draw throws.</summary>
    private static bool IsDeep(string text)
    {
        string kind = text.TrimStart()["shader_type".Length..].TrimStart();
        if (kind.StartsWith("canvas_item", StringComparison.Ordinal))
            return false;
        if (kind.StartsWith("spatial", StringComparison.Ordinal))
            return true;
        throw new InvalidOperationException($"The setup draws 2D and 3D shaders, and a shader of the game's is of another kind: {text[..Math.Min(text.Length, 80)]}");
    }

    /// <summary>Whether a 3D shader's text takes none of Godot's lighting: its modes of drawing say it is unshaded.</summary>
    private static bool IsUnlit(string text) => System.Text.RegularExpressions.Regex.IsMatch(text, @"render_mode[^;]*\bunshaded\b");

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        try
        {
            Step();
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    /// <summary>Frees what the last step drew, and draws the next, or finishes once every one is drawn.</summary>
    private void Step()
    {
        // What the last step drew has been drawn, and its shaders compiled, by the time the next frame begins.
        foreach (Rid item in _flatDrawn)
            RenderingServer.FreeRid(item);
        _flatDrawn.Clear();
        foreach (Node node in _deepDrawn)
            node.QueueFree();
        _deepDrawn.Clear();

        if (_next == _steps.Count)
        {
            Finish();
            return;
        }

        (string from, Material? material, bool deep) = _steps[_next++];
        ShaderCrash.OfDevice.Keep(Facts(from));
        if (deep)
            DrawDeep(material);
        else
            DrawFlat(material);
        ShowProgress();
    }

    /// <summary>What is kept of the shader being drawn, from <paramref name="from"/>, should drawing it end the program (<see cref="ShaderCrash"/>).</summary>
    private Dictionary<string, string> Facts(string from) => new()
    {
        [ShaderCrash.Step] = _next.ToString(System.Globalization.CultureInfo.InvariantCulture),
        [ShaderCrash.Steps] = _steps.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
        [ShaderCrash.Shader] = from,
        [ShaderCrash.Version] = ProjectSettings.GetSetting("application/config/version", "").AsString(),
        [ShaderCrash.Shaders] = ShadersVersion[..12],
        [ShaderCrash.Card] = $"{RenderingServer.GetVideoAdapterVendor()} {RenderingServer.GetVideoAdapterName()}",
        [ShaderCrash.Driver] = string.Join(" ", [RenderingServer.GetVideoAdapterApiVersion(), .. _driver]),
        [ShaderCrash.Renderer] = $"{Renderer.Running.Method} on {Renderer.Running.Driver}",
        [ShaderCrash.Device] = OS.GetModelName(),
        [ShaderCrash.System] = $"{OS.GetName()} {OS.GetVersion()}",
    };

    /// <summary>The graphics driver's name and version, as the system has them, asked for once.</summary>
    private readonly string[] _driver = OS.GetVideoAdapterDriverInfo();

    /// <summary>
    /// The program being closed, or put behind others where the system may end it at any time, is no crash: nothing is kept
    /// of the shader then. It is kept again as the drawing goes on.
    /// </summary>
    public override void _Notification(int what)
    {
        if (what == NotificationApplicationPaused || what == NotificationExitTree)
            ShaderCrash.OfDevice.Clear();
    }

    /// <summary>Draws a 2D material in each of the ways Godot draws a thing, each lit and unlit.</summary>
    private void DrawFlat(Material? material)
    {
        Rid picture = (_picture ?? throw new InvalidOperationException("The setup has no picture to draw with.")).GetRid();
        Vector2[] corners = [new(0, 0), new(Side, 0), new(Side, Side), new(0, Side)];
        Color[] colours = [Colors.White, Colors.White, Colors.White, Colors.White];
        Vector2[] uvs = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];
        foreach (bool lit in new[] { false, true })
        {
            foreach (Drawing drawing in Enum.GetValues<Drawing>())
            {
                Rid item = RenderingServer.CanvasItemCreate();
                RenderingServer.CanvasItemSetParent(item, _drawn.GetCanvasItem());
                RenderingServer.CanvasItemSetLightMask(item, lit ? LitMask : 0);
                if (material is not null)
                    RenderingServer.CanvasItemSetMaterial(item, material.GetRid());
                switch (drawing)
                {
                    case Drawing.Rectangle:
                        RenderingServer.CanvasItemAddTextureRect(item, new Rect2(0, 0, Side, Side), picture);
                        break;
                    case Drawing.NinePatch:
                        RenderingServer.CanvasItemAddNinePatch(item, new Rect2(0, 0, Side, Side), new Rect2(0, 0, 16, 16), picture, new Vector2(2, 2), new Vector2(2, 2));
                        break;
                    case Drawing.Primitive:
                        RenderingServer.CanvasItemAddPrimitive(item, corners[..3], colours[..3], uvs[..3], picture);
                        break;
                    case Drawing.Polygon:
                        RenderingServer.CanvasItemAddPolygon(item, corners, colours, uvs, picture);
                        break;
                    case Drawing.Multimesh:
                        RenderingServer.CanvasItemAddMultimesh(item, _flatMultimesh, picture);
                        break;
                    default:
                        throw new InvalidOperationException($"The setup draws no 2D thing as {drawing}.");
                }

                _flatDrawn.Add(item);
            }
        }
    }

    /// <summary>
    /// Draws a 3D material on a mesh, as the game draws its things in depth. Nothing of the game draws with a multimesh,
    /// so it has no variant of one to draw, and the Android engine leaves the class out with every other the game does
    /// not use (tools/android-engine/BuildProfile.cs): made here, it crashed the handheld before play (#4952).
    /// </summary>
    private void DrawDeep(Material? material)
    {
        var mesh = new MeshInstance3D { Name = "Mesh", Mesh = _mesh, MaterialOverride = material };
        _deep.AddChild(mesh);
        _deepDrawn.Add(mesh);
    }

    /// <summary>Shows how far the drawing has come: the words, the bar and the share done.</summary>
    private void ShowProgress()
    {
        double done = _steps.Count == 0 ? 1 : _next / (double)_steps.Count;
        _screen.Measure(done);
        _screen.Say(Words.Get(PreparingWords), $"{done:P0}");
    }

    /// <summary>Keeps what the shaders were drawn for, takes the setup away and tells whoever showed it.</summary>
    private void Finish()
    {
        string folder = DoneFile[..DoneFile.LastIndexOf('/')];
        Error made = DirAccess.MakeDirRecursiveAbsolute(folder);
        if (made != Error.Ok)
            throw new InvalidOperationException($"The folder of compiled shaders, {folder}, could not be made: {made}.");
        using (Godot.FileAccess file = Godot.FileAccess.Open(DoneFile, Godot.FileAccess.ModeFlags.Write)
            ?? throw new InvalidOperationException($"{DoneFile} could not be written: {Godot.FileAccess.GetOpenError()}."))
            file.StoreString(Stamp());

        RenderingServer.FreeRid(_flatMultimesh);
        GD.Print($"The game's shaders are drawn: {_steps.Count} materials in {_taken.Elapsed.TotalSeconds:F1} s.");
        Action done = _done ?? throw new InvalidOperationException("The shaders' setup was given nothing to do once they are drawn.");
        GetParent().RemoveChild(this);
        QueueFree();
        done();
    }
}
