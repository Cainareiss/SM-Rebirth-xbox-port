using Engine.Actors;
using Engine.Actors.Components;
using Engine.Content;
using Engine.Shared;
using Engine.Ui;
using Engine.World;
using Game.Compatibility;
using Game.Data;
using Godot;

namespace Game.Objects;

/// <summary>
/// The eye set in the wall near the Morph Ball. Once the world has given Samus the Morph Ball (not one she carried over
/// from another, the Spacetime Beam's reset) it opens when she comes near, turns to
/// follow her and plays a beam of light on her, and closes again when she goes. It does nothing else.
/// </summary>
/// <remarks>
/// Its timelines are "closed", "opening" and "closing", each ending in "_left" or "_right" for the way it faces; the
/// closing one plays to its end, the eye shut, however soon the eye is ready to open again. Its data also names
/// "aims", the pictures of it looking each way round from the right, clockwise, and "mounts": for each side its
/// socket can be on ("left", "right", "above", "below"), the socket's "picture" and how far "x" across and "y" down
/// from the eye it sits. Its visual "Mount" shows the socket; its "Beam" is the light it casts, and with the lights
/// off its "AddedBeam" is the cartridge's wedge of light added to the screen in its place.
/// </remarks>
public partial class MorphBallEye : RoomObject
{
    /// <inheritdoc/>
    public override MorphBallEyeValues Values => (MorphBallEyeValues)base.Values;

    /// <inheritdoc/>
    protected override MorphBallEyeValues NewValues() => new();

    /// <summary>The sides of the eye its socket can be on.</summary>
    public enum Side
    {
        /// <summary>To its left.</summary>
        Left,

        /// <summary>To its right.</summary>
        Right,

        /// <summary>Above it.</summary>
        Above,

        /// <summary>Below it.</summary>
        Below,
    }

    /// <summary>The way it faces.</summary>
    [Export]
    public Facing Faces { get; set; } = Facing.Left;

    /// <summary>The side its socket is on.</summary>
    [Export]
    public Side MountedOn { get; set; }

    /// <summary>
    /// The look it is drawn in where it is placed, the cartridge drawing it in one room's colours here and another's
    /// there: the word its pictures are named with in place of <see cref="Enemy.LookPlaceholder"/>, as they are
    /// read. Empty where its pictures name no look.
    /// </summary>
    [Export]
    public string Look { get; set; } = "";

    /// <summary>How near Samus must come for it to open, in pixels across and down.</summary>
    [Export]
    public Vector2I OpensWithin { get; set; } = new(128, 128);

    /// <summary>How near Samus must stay for it to stay open, in pixels across and down.</summary>
    [Export]
    public Vector2I StaysOpenWithin { get; set; } = new(176, 128);

    private enum Doing
    {
        WaitingForSamus,
        Opening,
        Open,
        Closing,
    }

    private enum Beam
    {
        Off,
        Widening,
        Full,
        Fading,
    }

    /// <summary>How wide the beam is to each side at its fullest, and how much faster it widens each update, in 256ths of a step of angle.</summary>
    private const int FullHalfWidth = 4 * 256, WidthGrowth = 64;

    /// <summary>How many shades its light goes through, down and back up, and how bright the dimmest is.</summary>
    private const int LightShades = 16;

    private TimelineSet _timelines = TimelineSet.None;
    private TimelinePlayer? _look;
    private readonly Dictionary<string, (string Picture, Vector2I At)> _mounts = new(StringComparer.Ordinal);
    private readonly List<string> _aims = [];
    private Doing _doing;
    private int _timer;
    private int _angle;
    private Beam _beam;
    private int _halfWidth;
    private int _widthGrowth;
    private int _shade;

    private float _light;

    /// <summary>The name its glow's colours are asked under on its visuals.</summary>
    private const string GlowColours = "morph_ball_eye_glow";

    /// <summary>
    /// The levels of its glow, in the order it goes through them and round again: each a change of the colours of
    /// its pictures in the looks that glow, as the cartridge's eye shares the face blocks' colours in the rooms that
    /// have them. A look that does not is named by none, and shows no change.
    /// </summary>
    private ColourChange[] _glowLevels = [];

    /// <summary>Whether it glows yet, the level of its glow it shows, and the updates that level has left.</summary>
    private bool _glowing;
    private int _glowAt;
    private int _glowLeft;

    /// <inheritdoc/>
    protected override void ReadValues()
    {
        base.ReadValues();
        _timelines = TimelineSet.From(DataFile, Values.Timelines).WithPictures(InLook);
        _mounts.Clear();
        foreach ((string side, MorphBallEyeMountData mount) in Values.Mounts)
            _mounts[side] = (InLook(mount.Picture), new Vector2I(mount.X, mount.Y));
        _aims.Clear();
        _aims.AddRange(Values.Aims.Select(InLook));
        if (_aims.Count == 0)
            throw new InvalidDataException("The Morph Ball eye is given no \"aims\" to look with.");
        _glowLevels = [.. Values.Glow.Select(ColourChange.From)];
        if (_glowLevels.Length == 0)
            throw new InvalidDataException("The Morph Ball eye must be given at least one level of its glow.");
    }

    /// <summary>A picture its data names, in the look it is drawn in.</summary>
    private string InLook(string picture) =>
        Look.Length > 0 ? picture.Replace(Enemy.LookPlaceholder, Look, StringComparison.Ordinal) : picture;

    /// <inheritdoc/>
    protected override void OnEnterRoom()
    {
        (_doing, _beam, _halfWidth, _widthGrowth, _shade, _light) = (Doing.WaitingForSamus, Beam.Off, 0, 0, 0, 0f);
        _glowing = false;
        Play("closed");
        string side = MountedOn switch
        {
            Side.Left => "left",
            Side.Right => "right",
            Side.Above => "above",
            Side.Below => "below",
            _ => throw new InvalidOperationException($"The Morph Ball eye has no side {MountedOn}."),
        };
        if (!_mounts.TryGetValue(side, out (string Picture, Vector2I At) socket))
            throw new InvalidOperationException($"The Morph Ball eye's data gives no socket for its {side} side.");
        if (GetNodeOrNull<ActorVisual>("Mount") is { } mount)
        {
            mount.Position = socket.At;
            mount.Show(socket.Picture);
        }
        ShowBeam();

        // Set up, it glows from its first level if Samus already has the Morph Ball, as the face blocks whose colours
        // it shares on the cartridge do.
        if (Room.Player.Inventory.Collected(Equipment.MorphBall))
            Glow();
    }

    /// <inheritdoc/>
    protected override void OnStep()
    {
        Player samus = Room.Player;
        StepBeam();

        if (!samus.Inventory.Collected(Equipment.MorphBall))
        {
            ShowBeam();
            return;
        }

        Glow();

        PixelOffset to = samus.Position - Position;
        switch (_doing)
        {
            case Doing.WaitingForSamus:
                StepLook();
                if (Math.Abs(to.Y.Whole) >= OpensWithin.Y || Math.Abs(to.X.Whole) >= OpensWithin.X)
                    break;
                (_doing, _timer) = (Doing.Opening, Values.TransitionUpdates);
                Play("opening");
                break;

            case Doing.Opening:
                StepLook();
                if (--_timer > 0)
                    break;
                Sound(Values.ActivationSound);
                (_beam, _halfWidth, _widthGrowth, _shade, _light) = (Beam.Widening, 0, 0, 0, 1f);
                _doing = Doing.Open;
                LookAt();
                break;

            case Doing.Open:
                if (Math.Abs(to.Y.Whole) >= StaysOpenWithin.Y || Math.Abs(to.X.Whole) >= StaysOpenWithin.X)
                {
                    Sound(Values.BeamStopSound);
                    (_doing, _timer) = (Doing.Closing, Values.TransitionUpdates);
                    Play("closing");
                    break;
                }

                LookAt();
                break;

            case Doing.Closing:
                StepLook();
                if (--_timer <= 0)
                    _doing = Doing.WaitingForSamus;
                break;

            default:
                throw new InvalidOperationException($"The Morph Ball eye has no step {_doing}.");
        }

        ShowBeam();
    }

    /// <summary>
    /// Turns it to look along the way to Samus: the cartridge's aim between whole pixels, which counts up from right,
    /// taken backward to count clockwise from right as its angle does.
    /// </summary>
    private void LookAt()
    {
        PixelPosition samus = Room.Player.Position;
        _angle = Turns.Wrap(-CartridgeAngles.AimAngle(samus.X.Whole - Position.X.Whole, samus.Y.Whole - Position.Y.Whole));
        Show(_aims[Turns.Wrap(_angle) * _aims.Count / Turns.PerTurn]);
    }

    /// <summary>
    /// Its light comes on, at no width, as the eye opens, and widens from the next update; it wavers while it is on,
    /// and starts to fade the update after it finds the eye no longer open. It takes its step before the eye takes
    /// its own.
    /// </summary>
    private void StepBeam()
    {
        switch (_beam)
        {
            case Beam.Off:
                break;

            case Beam.Widening:
                _widthGrowth += WidthGrowth;
                _halfWidth += _widthGrowth;
                if (_halfWidth >= FullHalfWidth)
                    (_halfWidth, _beam) = (FullHalfWidth, Beam.Full);
                break;

            case Beam.Full:
                if (_doing != Doing.Open)
                {
                    _beam = Beam.Fading;
                    break;
                }

                // It dims by steps to half and brightens again.
                int along = _shade % LightShades;
                _light = (LightShades - (along <= LightShades / 2 ? along : LightShades - along)) / (float)LightShades;
                _shade++;
                break;

            case Beam.Fading:
                _light -= 1f / LightShades;
                if (_light <= 0f)
                    (_light, _beam, _halfWidth) = (0f, Beam.Off, 0);
                break;

            default:
                throw new InvalidOperationException($"The Morph Ball eye's light has no step {_beam}.");
        }
    }

    /// <summary>How much red and green the light adds at its brightest: level 16 of the cartridge's 31.</summary>
    private const float FullLight = 16f / 31f;

    /// <summary>
    /// Shows its light as a wedge from it toward Samus, as wide as the beam is now and as bright, out to its end 512
    /// pixels away: with the lights on, a light of the room; with them off, the cartridge's wedge (#4786).
    /// </summary>
    private void ShowBeam()
    {
        bool on = _beam != Beam.Off && _halfWidth > 0, lit = Room.Session.Light.Shows(Engine.World.Look.Lighting);
        ShowLight(on && lit);
        ShowAdded(on && !lit);
    }

    /// <summary>
    /// Its wedge as the cartridge draws it, as the game looked before its lights: the light added to everything already
    /// drawn, the room's front tiles and Samus too, from a line above the eye, each edge leaving the eye the way the
    /// cartridge's fine sine points it.
    /// </summary>
    private void ShowAdded(bool shown)
    {
        if (GetNodeOrNull<Polygon2D>("AddedBeam") is not { } beam)
            return;
        beam.Visible = shown;
        if (!shown)
            return;
        beam.ZAsRelative = false;
        beam.ZIndex = RoomDepth.Overlay;
        beam.Position = new Vector2(0, -1);
        beam.Material ??= new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        int half = _halfWidth >> 8;
        const float reach = 512f / 32767f;
        Vector2 Edge(int angle) => new Vector2(CartridgeAngles.FineSignedSine(angle + Turns.PerTurn / 4), CartridgeAngles.FineSignedSine(angle)) * reach;
        beam.Polygon = [Vector2.Zero, Edge(_angle - half), Edge(_angle + half)];
        beam.Color = new Color(_light * FullLight, _light * FullLight, 0f);
    }

    /// <summary>
    /// Its wedge as a light of the room (the experiment of #3999), evenly bright to its sides as the cartridge's wedge
    /// is: stopped by the terrain, as her visor's is, fading into rock and showing in the room's air.
    /// </summary>
    private void ShowLight(bool shown)
    {
        if (GetNodeOrNull<PointLight2D>("Beam") is not { } beam)
            return;
        beam.Enabled = shown;
        if (!shown)
            return;
        beam.Position = new Vector2(0, -1);
        // Its angles are 256 to a turn, clockwise from the right, as a turn of the light is; each step to a side is
        // 360/256 of a degree. It reaches 512 pixels out.
        // An even wedge, as bright to its sides as along its middle, as the cartridge's wedge of added light is.
        beam.Rotation = _angle * Mathf.Tau / Turns.PerTurn;
        LightPictures.Cast(beam, LightPictures.Wedge(Math.Max(1, _halfWidth >> 8) * 2 * 360f / Turns.PerTurn), 2f);
        beam.Color = new Color(1f, 1f, 0f);
        // At the share every light is given (#4673).
        beam.Energy = _light * FullLight * LightStrength * Room.Session.Light.Given;
        beam.Height = 160;
        beam.ShadowEnabled = true;
        beam.ShadowItemCullMask = 1 | BlocksLight.Mask;
        beam.ShadowFilter = Light2D.ShadowFilterEnum.Pcf13;
        AirLight.ShowIn(beam);
    }

    /// <summary>How strong its cone is at its brightest, against the cartridge's level of added light.</summary>
    private const float LightStrength = 3.5f;

    /// <summary>Starts the timeline of that name for the way it faces.</summary>
    private void Play(string name)
    {
        _look = new TimelinePlayer(_timelines.Get($"{name}_{(Faces == Facing.Right ? "right" : "left")}"));
        GetNodeOrNull<ActorVisual>("Visual")?.Show(_look.Shown);
    }

    /// <summary>Moves the timeline it is showing on by one update.</summary>
    private void StepLook()
    {
        if (_look is null)
            return;
        _look.Step();
        GetNodeOrNull<ActorVisual>("Visual")?.Show(_look.Shown);
    }

    private void Show(string picture) => GetNodeOrNull<ActorVisual>("Visual")?.Show(picture);

    /// <summary>
    /// Its glow, its own: it begins on its first level, and each level lasts its updates and gives way to the next,
    /// round and round, on the eye and its socket. It glows with its room's face blocks only because each counts
    /// alike, as the face blocks do among themselves.
    /// </summary>
    private void Glow()
    {
        if (!_glowing)
            (_glowing, _glowAt, _glowLeft) = (true, 0, Values.GlowUpdates);
        else if (--_glowLeft > 0)
            return;
        else
            (_glowAt, _glowLeft) = ((_glowAt + 1) % _glowLevels.Length, Values.GlowUpdates);
        foreach (ActorVisual visual in GetChildren().OfType<ActorVisual>())
            _glowLevels[_glowAt].ShowOn(visual, GlowColours);
    }

    private void Sound(string sound)
    {
        if (sound.Length > 0)
            Room.Session.Sounds.Request(sound, channel: "objects", from: this);
    }
}
