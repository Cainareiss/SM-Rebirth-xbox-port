using Engine.Actors.Components;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

/// <summary>
/// A short-lived visual: an explosion, dust, a splash. It plays its timeline and is gone. It does not collide, deal
/// damage, change anything in play or draw on the gameplay random generator; if it did any of those it would be a
/// projectile or an enemy. A cue of its timeline that is "sound:" and a sound's name asks for that sound; one that
/// is "drift:" and two numbers, pixels across and down an update, makes that its velocity from then on.
/// </summary>
public partial class Effect : Node2D, IRoomEntity, Ui.IRecoloured, ILeavesInPlace, Core.ISoundSource
{
    /// <summary>
    /// What it leaves in the place it holds among the room's: one whose leaver gave it a speed to leave
    /// (<see cref="SpeedLeftInPlace"/>) leaves that where it is; any other, null, leaves where it is with the speed it
    /// found there.
    /// </summary>
    public PlaceLeftover? LeftInPlace =>
        SpeedLeftInPlace is { } speed ? new PlaceLeftover(Position, speed)
        : null;

    /// <summary>
    /// The speed it leaves in the place it holds, where whoever leaves it says: it never moves by it. Null for one
    /// that leaves the speed it found.
    /// </summary>
    public PixelVelocity? SpeedLeftInPlace { get; set; }

    /// <inheritdoc/>
    public void Recolour(string source, IReadOnlyList<Shared.ColourSwap> swaps) => _visual?.Recolour(source, swaps);

    /// <inheritdoc/>
    public bool ShowsPicturesIn(string place) => _visual?.ShowsPicturesIn(place) ?? false;

    private FrameTimeline? _timeline;
    private TimelinePlayer? _player;
    private ActorVisual? _visual;
    private Room? _room;

    /// <summary>The effect's velocity, for one that drifts or falls.</summary>
    public PixelVelocity Velocity { get; set; }

    /// <summary>Where each picture's top-left corner lies from the effect's place, in pixels.</summary>
    public Vector2I PictureOffset { get; set; }

    /// <summary>
    /// Whether it holds one of the room's places for what its enemies launch and leave for as long as it plays, as
    /// dust or a sparkle that one of them throws off does where a game counts those: with no place free it is not
    /// made. It is still only looked at. Left in a free place, it plays its first update on its first turn in the order
    /// of the places, as what holds one does: on the update it is left if its place's turn is still to come, and
    /// otherwise on the next. Left in the place of something that leaves it (<see cref="World.Room.SpawnInPlaceOf"/>),
    /// it goes on from that thing, and plays its first update as it is left.
    /// </summary>
    public bool HoldsPlace { get; private init; }

    /// <summary>An effect playing <paramref name="timeline"/> once at <paramref name="at"/>.</summary>
    /// <param name="timeline">What it plays.</param>
    /// <param name="at">Where it is.</param>
    /// <param name="holdsPlace">Whether it holds one of the room's places for what its enemies launch and leave.</param>
    /// <param name="standing">Where it stands against the player; null for where what is launched and left lies.</param>
    /// <param name="staysWithin">The side of the square from the view's corner it must lie in to go on (<see cref="StaysWithin"/>); null for none.</param>
    public static Effect Of(FrameTimeline timeline, PixelPosition at, bool holdsPlace = false, Standing? standing = null, int? staysWithin = null)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        if (staysWithin is <= 0)
            throw new ArgumentOutOfRangeException(nameof(staysWithin), staysWithin, "The square an effect must lie in has no side.");
        return new Effect { _timeline = timeline, Position = at, Name = "Effect", HoldsPlace = holdsPlace, Standing = standing, StaysWithin = staysWithin };
    }

    /// <summary>
    /// The side, in pixels, of the square from the view's corner that it must lie in to go on. On any update of its
    /// own that finds its place left of or above the view's corner, or this far or further right of or below it, it
    /// is gone at once, the first such update among them, and a place it held is free. Null for one that plays where
    /// it is whatever the view shows.
    /// </summary>
    public int? StaysWithin { get; private init; }

    /// <summary>
    /// Where it stands against the player among the room's depths; null for where what is launched and left lies
    /// (<see cref="RoomDepth.Launched"/>).
    /// </summary>
    public Standing? Standing { get; private init; }

    /// <summary>
    /// Something that shows nothing for <paramref name="updates"/> updates at <paramref name="at"/> and holds one of
    /// the room's places for what its enemies launch and leave meanwhile: what a spent drop leaves in its place.
    /// </summary>
    public static Effect HoldingPlace(PixelPosition at, int updates) =>
        Of(new FrameTimeline([new TimelineStep("", updates, [])], null), at, holdsPlace: true);

    /// <summary>
    /// Something that shows nothing at <paramref name="at"/> and holds one of the room's places for what its enemies
    /// launch and leave until whoever made it takes it out of the room: the place a part of an enemy or a fitting of
    /// the room holds where a game counts those among them. With no place free it is not made
    /// (<see cref="World.Room.Spawn"/> says so), and what it stands for goes without.
    /// </summary>
    public static Effect HoldingPlace(PixelPosition at) =>
        Of(new FrameTimeline([new TimelineStep("", 1, [])], 0), at, holdsPlace: true);

    /// <summary>
    /// Holds a place at <paramref name="at"/> as <see cref="HoldingPlace(PixelPosition)"/> does, and on each of its
    /// turns among the places does <paramref name="onTurn"/> first: for something of the game's that acts on the turn
    /// its place takes, as a turret the cartridge counts among its enemies' shots goes on its own turn, after the
    /// enemies have had theirs. One that takes itself out of the room so has nothing more of its turn.
    /// </summary>
    public static Effect HoldingPlace(PixelPosition at, Action onTurn)
    {
        ArgumentNullException.ThrowIfNull(onTurn);
        Effect holder = HoldingPlace(at);
        holder._onTurn = onTurn;
        return holder;
    }

    /// <summary>What it does first on each of its turns, for a place held for something that acts then; none for any other.</summary>
    private Action? _onTurn;

    /// <inheritdoc/>
    public new PixelPosition Position { get; set; }

    /// <summary>
    /// Gives its picture a faint glow as strong as <paramref name="glow"/> (<see cref="SurfaceEmission.AddFaintTo"/>):
    /// for one that shows a creature, which glows as an enemy does (<see cref="SurfaceEmission.CreatureGlow"/>), so it
    /// can be made out in the dark: Draygon's brood (#4601). Given once it is in the room.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not in a room yet.</exception>
    public void GlowFaintly(float glow) =>
        SurfaceEmission.AddFaintTo(_visual ?? throw new InvalidOperationException("An effect glows faintly only once it is in a room."), glow);

    /// <inheritdoc/>
    public void EnterRoom(Room room)
    {
        _room = room;
        ZIndex = Standing is { } standing ? RoomDepth.Of(standing) : RoomDepth.Launched;
        FrameTimeline timeline = _timeline ?? throw new InvalidOperationException("The effect has no timeline.");
        _player = new TimelinePlayer(timeline);
        _visual = new ActorVisual { Name = "Visual", PictureOffset = PictureOffset };
        AddChild(_visual);
        _visual.Bind(room.Content);

        // It glows, and lights the room about it, by its pictures' emission maps where they have them, or shines
        // lighting nothing by their maps to shine by, as what an enemy launches does: Mother Brain's breath (#4282).
        // A picture with neither shows as it is.
        AddChild(new SurfaceEmission { Name = "Glow", GlowsByMap = true, ShinesPast = true });
        AddChild(new SurfaceEmission { Name = "Shine", GlowsByMap = true, Map = "shine", Strength = 0 });

        // Being left is the first update of its first picture, what comes with that picture coming now, for one that
        // holds no place and one that goes on from what held its place. One left in a free place plays it on its first
        // turn among the places.
        if (!HoldsPlace || room.TakesOverPlace(this))
            Play(room, _player);
        _visual.Show(_player.Shown);
    }

    /// <summary>
    /// Plays one update of the effect's timeline. One whose timeline does not loop is gone on the update after its
    /// last picture's last, showing nothing then.
    /// </summary>
    internal void Step()
    {
        Room room = _room ?? throw new InvalidOperationException("The effect is not in a room.");
        TimelinePlayer player = _player ?? throw new InvalidOperationException("The effect is not in a room.");
        if (_onTurn is { } onTurn)
        {
            onTurn();
            if (room.IsLeaving(this))
                return;
        }

        Position += Velocity.OverOneUpdate;
        if (player.IsOver || LiesOutsideItsSquare(room))
        {
            room.Remove(this);
            return;
        }

        Play(room, player);
        _visual?.Show(player.Shown);
    }

    /// <summary>Whether it is one that must lie in a square of the view to go on (<see cref="StaysWithin"/>), and lies outside it.</summary>
    private bool LiesOutsideItsSquare(Room room)
    {
        if (StaysWithin is not { } side)
            return false;
        Camera camera = room.Session.Camera;
        int across = Position.X.Whole - camera.Left, down = Position.Y.Whole - camera.Top;
        return across < 0 || across >= side || down < 0 || down >= side;
    }

    /// <summary>Moves its timeline on an update and acts on the cues reached.</summary>
    private void Play(Room room, TimelinePlayer player)
    {
        foreach (string cue in player.Step())
        {
            if (cue.StartsWith("sound:", StringComparison.Ordinal))
                room.Session.Sounds.Request(cue["sound:".Length..], channel: "effects", from: this);
            else if (cue.StartsWith("drift:", StringComparison.Ordinal))
                Velocity = DriftOf(cue);
        }
    }

    /// <summary>Reads the velocity a "drift:" cue names.</summary>
    private static PixelVelocity DriftOf(string cue)
    {
        string[] parts = cue.Split(':');
        System.Globalization.CultureInfo plain = System.Globalization.CultureInfo.InvariantCulture;
        if (parts.Length != 3 || !double.TryParse(parts[1], System.Globalization.NumberStyles.Float, plain, out double across)
            || !double.TryParse(parts[2], System.Globalization.NumberStyles.Float, plain, out double down))
            throw new InvalidOperationException($"An effect's timeline has the cue \"{cue}\", which is not \"drift:\" and two numbers.");
        return new PixelVelocity(Pixels.FromNumber(across), Pixels.FromNumber(down));
    }

    /// <inheritdoc/>
    public void ShowPosition() => EntityNode.Show(this, Position);
}
