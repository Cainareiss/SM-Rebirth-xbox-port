using Engine.Core;
using Godot;

namespace Engine.World;

/// <summary>
/// The world's lights added up once a frame (#4892), for what of a room is lit over the whole display: its rock and
/// its air. Godot works a light out again for every lit item at every pixel
/// of the display, and hands one item 15 lights and drops the rest; here each light is drawn once, as rectangles
/// added on (<see cref="FieldLight"/>, <see cref="FieldBeam"/>), into pictures the display's size divided by
/// <see cref="Divisor"/> each way, whatever size the game's own pixel is shown at, and what is lit reads the pictures
/// where it is drawn and works out no light of its own (<see cref="Reader"/>). A light adds smoothly from pixel to
/// pixel, so a picture that much smaller, read between its pixels, shows it as the display's own would but at a
/// shadow's edge, which is that much softer. The pictures hold more than 8 bits a colour, so that many lights over
/// one pixel add up without reaching a top.
/// <para>
/// There is a field for each thing read of the lights (<see cref="Kind"/>), each holding the lights that reach what
/// reads it (<see cref="LitBy"/>): a light is in a field by its own bits, as Godot would have handed it to an item
/// that carried those (<see cref="Reaches"/>). None is left out and no count of them is capped. A light that cannot
/// be added on throws. A field that holds no light this frame is drawn once more, empty, and then not at all. It
/// looks after everything else of a frame has run, so a light made or moved late in a frame is in that frame's
/// fields. The world's light makes it (<see cref="WorldLight.Fields"/>), one for the world: the fields are of the
/// display, not of a room.
/// </para>
/// The room's things (Samus, her foes, the items), the rim of what is drawn in front (<see cref="EdgeLight"/>) and the
/// air over the tiles drawn in front (<see cref="FrontAirLight"/>) are lit by Godot still. Presentation alone: nothing
/// of play reads it.
/// </summary>
internal sealed partial class LightFields : Node2D
{
    /// <summary>How many of the display's pixels one of a field's spans, each way.</summary>
    internal const int Divisor = 4;

    /// <summary>What a field holds of the lights in it.</summary>
    internal enum Kind
    {
        /// <summary>The light as it is, of the lights that show in the room's air (<see cref="AirLight"/>).</summary>
        Air,

        /// <summary>The light by how steeply it stands over the pixel, of the lights that fall on the rock (<see cref="TerrainLight"/>): what a surface facing whoever looks on takes of it.</summary>
        Over,

        /// <summary>
        /// Which way the lights that fall on the rock come from, across and down, each weighed by how bright it is, with
        /// that brightness beside them (red and green hold the two ways moved from -1..1 to 0..1 by the brightness, blue
        /// the brightness): what a surface turned aside takes more or less of.
        /// </summary>
        Way,
    }

    /// <summary>Every kind of field, in the order they are kept.</summary>
    internal static readonly Kind[] Kinds = Enum.GetValues<Kind>();

    /// <summary>The light mask of what reads a field of <paramref name="kind"/>: a light is in the field when it reaches that.</summary>
    internal static int LitBy(Kind kind) => kind switch
    {
        Kind.Air => AirLight.Mask,
        Kind.Over or Kind.Way => BehindFront.Lit,
        _ => throw new InvalidOperationException($"Nothing is said to read a field of the kind {kind}."),
    };

    /// <summary>
    /// Whether <paramref name="light"/> is in the fields read by what carries the light mask <paramref name="lit"/>:
    /// whether Godot would hand it to an item on the main canvas that carried it. It carries one of the mask's bits, is
    /// enabled, shown and not the editor's alone. One that is not added on, or that lights only some depths or layers,
    /// throws: a rectangle added on, in a field read at every depth, cannot draw it.
    /// </summary>
    internal static bool Reaches(PointLight2D light, int lit)
    {
        if ((light.RangeItemCullMask & lit) == 0 || !light.Enabled || !light.IsVisibleInTree() || light.EditorOnly)
            return false;
        if (light.BlendMode != Light2D.BlendModeEnum.Add)
            throw new InvalidOperationException($"{light.GetPath()} is blended as {light.BlendMode}: the light's fields can only add a light on.");
        if (light.RangeZMin > LowestLit || light.RangeZMax < HighestLit || light.RangeLayerMin > 0 || light.RangeLayerMax < 0)
            throw new InvalidOperationException($"{light.GetPath()} lights only some depths or layers: the light's fields are read at every depth of the main canvas.");
        return true;
    }

    /// <summary>The depths a light lights as Godot makes it: one that lights fewer lights only some of what reads the fields.</summary>
    private const int LowestLit = -1024, HighestLit = 1024;

    /// <summary>One field: its picture, and what holds its lights' rectangles.</summary>
    private sealed class Field
    {
        public readonly SubViewport Picture;

        /// <summary>No canvas item, so that the rectangles are on the field's canvas and stand where their lights do.</summary>
        public readonly Node Held = new() { Name = "Beams" };

        /// <summary>How many lights it holds this frame.</summary>
        public int Shown;

        /// <summary>Whether its picture is drawn each frame, or was drawn empty and is left so.</summary>
        public bool Drawn = true;

        public Field(Kind kind)
        {
            // More than 8 bits a colour: many lights over one pixel add up past what 8 hold, and a faint one keeps its steps.
            Picture = new SubViewport
            {
                Name = kind.ToString(), Disable3D = true, TransparentBg = true, UseHdr2D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            };
            Picture.AddChild(Held);
        }
    }

    private readonly WorldLight _world;
    private readonly Field[] _fields = new Field[Kinds.Length];
    private readonly Dictionary<PointLight2D, FieldLight?> _lights = [];
    private readonly bool[] _reaches = new bool[Kinds.Length];
    private readonly Func<Kind, FieldBeam> _beamIn;
    private Vector2I _size;
    private bool _resting;

    /// <summary>The fields of <paramref name="world"/>'s lights; it is put under what the world is drawn under, on the main canvas.</summary>
    internal LightFields(WorldLight world)
    {
        _world = world;
        Name = "LightFields";

        // After everything else of a frame: a light made, moved or switched late in a frame is in that frame's fields.
        ProcessPriority = int.MaxValue;

        // Held beneath it, so within the game's own picture: Godot draws a picture held within another before it, so
        // what reads the fields reads this frame's.
        foreach (Kind kind in Kinds)
        {
            var field = new Field(kind);
            _fields[(int)kind] = field;
            AddChild(field.Picture, forceReadableName: false, InternalMode.Back);
        }

        _beamIn = BeamIn;
        world.LightLeft += Left;
        world.ShadowsChanged += ShadowsChanged;
    }

    /// <summary>The picture of the field of <paramref name="kind"/>.</summary>
    internal Texture2D Picture(Kind kind) => _fields[(int)kind].Picture.GetTexture();

    /// <summary>
    /// What a place on the display, as a share of it each way, is multiplied by to find it in a field's picture: a
    /// display whose size is no whole number of a field's pixels has the last of them reach past its edge.
    /// </summary>
    internal Vector2 PictureScale { get; private set; } = Vector2.One;

    /// <summary>A light that left the game takes its rectangles with it.</summary>
    private void Left(Light2D light)
    {
        if (light is PointLight2D point && _lights.Remove(point, out FieldLight? followed))
            followed?.Free();
    }

    /// <summary>What casts shadows changed in <paramref name="area"/> of the canvas: each row that reaches it is made again.</summary>
    private void ShadowsChanged(Rect2 area)
    {
        foreach (FieldLight? followed in _lights.Values)
            followed?.ShadowsChanged(area);
    }

    private FieldBeam BeamIn(Kind kind)
    {
        var beam = new FieldBeam(kind);
        _fields[(int)kind].Held.AddChild(beam);
        return beam;
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        foreach (Field field in _fields)
            field.Shown = 0;

        // With the lighting switched off, or the world not shown, the fields hold no light.
        if (_world.Shows(Look.Lighting) && IsVisibleInTree())
        {
            _resting = false;
            Transform2D toField = Fit();
            var area = new Rect2(Vector2.Zero, _fields[0].Picture.Size);
            bool followed = false;
            foreach (Light2D light in _world.Lights)
            {
                if (light is not PointLight2D point)
                {
                    foreach (Kind kind in Kinds)
                    {
                        if ((light.RangeItemCullMask & LitBy(kind)) != 0)
                            throw new InvalidOperationException($"{light.GetPath()} is a {light.GetType().Name}: the light's fields draw a point light's rectangle, and it has none.");
                    }

                    continue;
                }

                bool any = false;
                for (int i = 0; i < Kinds.Length; i++)
                    any |= _reaches[i] = Reaches(point, LitBy(Kinds[i]));
                if (!any || point.Texture is not { } picture)
                {
                    if (_lights.Count > 0 && _lights.TryGetValue(point, out FieldLight? resting))
                        resting?.Rest();
                    continue;
                }

                // A light of another canvas is no light of this world's: it is in no field.
                if (!_lights.TryGetValue(point, out FieldLight? field))
                    _lights[point] = field = point.GetCanvas() == GetCanvas() ? new FieldLight() : null;
                if (field is null)
                    continue;

                // What casts is followed once a frame, and only on a frame with a light in the fields.
                if (!followed)
                {
                    followed = true;
                    foreach (ShadowOutlines outlines in _world.Casting)
                        outlines.Follow();
                }

                if (!field.Follow(point, picture, toField, area, _world.Casting, _reaches, _beamIn))
                    continue;
                for (int i = 0; i < Kinds.Length; i++)
                {
                    if (_reaches[i])
                        _fields[i].Shown++;
                }
            }
        }
        else if (!_resting)
        {
            _resting = true;
            foreach (FieldLight? field in _lights.Values)
                field?.Rest();
        }

        // A field with no light in it is drawn once more, so that it holds none, and then left.
        foreach (Field field in _fields)
        {
            bool drawn = field.Shown > 0;
            if (drawn == field.Drawn)
                continue;
            field.Drawn = drawn;
            field.Picture.RenderTargetUpdateMode = drawn ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Once;
        }
    }

    /// <summary>
    /// Has the fields the size the display's now asks, and show the canvas as the display does, that much smaller.
    /// Gives how the canvas is shown in them.
    /// </summary>
    private Transform2D Fit()
    {
        Vector2I display = GamePicture.PixelsAround(this);
        var size = new Vector2I((display.X + Divisor - 1) / Divisor, (display.Y + Divisor - 1) / Divisor);
        if (size != _size)
        {
            _size = size;
            PictureScale = new Vector2(display.X / (float)(size.X * Divisor), display.Y / (float)(size.Y * Divisor));
            foreach (Field field in _fields)
            {
                field.Picture.Size = size;

                // A picture of a new size holds nothing drawn: it is drawn again, with its lights or empty.
                field.Drawn = true;
                field.Picture.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
            }
        }

        Transform2D toField = new Transform2D(new Vector2(1f / Divisor, 0), new Vector2(0, 1f / Divisor), Vector2.Zero) * GetViewportTransform();
        foreach (Field field in _fields)
            field.Picture.CanvasTransform = toField;
        return toField;
    }

    /// <summary>
    /// What a look that reads the fields is handed (#4892): the pictures it reads, each under its uniform's name, once,
    /// and each frame where on them a place on the display lies. It finds the fields of the world its item stands in,
    /// its room's session's; what stands in no room is handed none, and its look reads no light.
    /// </summary>
    internal sealed class Reader
    {
        /// <summary>What a look that reads the fields declares for where on them a place on the display lies, beside its pictures.</summary>
        private static readonly StringName ScaleUniform = "light_scale";

        private readonly ShaderMaterial _look;
        private readonly (StringName Uniform, Kind Kind)[] _reads;
        private LightFields? _fields;

        /// <summary>A reader for <paramref name="look"/>, which reads each field of <paramref name="reads"/> under its uniform's name.</summary>
        internal Reader(ShaderMaterial look, params (StringName Uniform, Kind Kind)[] reads)
        {
            _look = look;
            _reads = reads;
        }

        /// <summary>Hands the look what it reads this frame, for <paramref name="item"/>, whose look it is.</summary>
        internal void Follow(Node item)
        {
            if (_fields is null)
            {
                for (Node? at = item; at is not null && _fields is null; at = at.GetParent())
                    _fields = (at as Room)?.Session.Light.Fields;
                if (_fields is null)
                    return;
                foreach ((StringName uniform, Kind kind) in _reads)
                    _look.SetShaderParameter(uniform, _fields.Picture(kind));
            }

            _look.SetShaderParameter(ScaleUniform, _fields.PictureScale);
        }

        /// <summary>Its item has left the game: it finds its world's fields again when it next follows.</summary>
        internal void Forget() => _fields = null;
    }
}
