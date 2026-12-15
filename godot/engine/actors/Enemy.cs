using Engine.Actors.Components;
using Engine.Collision;
using Engine.Content;
using Engine.Core;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

/// <summary>
/// What an enemy is. The base owns what every enemy has: health, reacting to a hit, being hurt and stunned, statuses
/// such as frozen, dying and what it leaves, hurting the player on contact, its timelines and its shots, and being
/// stepped by its room. A particular enemy adds only its own behaviour. A boss is an enemy too: one scene, its parts
/// child nodes with their own hurtboxes.
/// </summary>
/// <remarks>
/// Beside its simple values, an enemy's data file may give:
/// <code>
/// "reactions": [ ... ], "drops": { ... }, "colliders": { ... }, "timelines": { ... },
/// "shots": { "spit": { "damage": 10, "speed": 2, "projectile": { ... } } },
/// "hurt_flash_updates": 8, "stunned_while_hurt": true, "hurt_sound": "cry", "status_sounds": { "frozen": "enemy_frozen" },
/// "dud": { "effect": "effects/dud_shot.json", "sound": "dud_shot:low" },
/// "death": { "effect": "effects/small_explosion.json", "sound": "enemy_killed",
///            "by_kind": { "power_bomb": "effects/other_explosion.json" } },
/// "picture_offset": { "x": -8, "y": -8 }, "standing": "in_front"
/// </code>
/// "standing" names where it stands against the player (<see cref="World.Standing"/>); without it, behind them.
/// "hurt_colours" is a change of its pictures' colours (<see cref="Ui.ColourChange"/>) shown while its hurt flash
/// shows, on each of its visuals; without it the flash is its picture shown brighter. "frozen_colours" is the same
/// for the look of a frozen one; without it a frozen one is shown in a blue tint.
/// "in_front_of_tiles": true has it drawn in front of every tile of the room, the ones in front of the room's things
/// too, and so over the player whatever its standing.
/// "dud" names what a shot that does it no harm leaves where the shot is, in place of the shot's own ending.
/// "death" names the timeline its death plays, which its <see cref="Remains"/> play out before its drop appears;
/// "by_kind" names another for a death by a hit carrying a kind, the first listed that the hit carries.
/// </remarks>
public abstract partial class Enemy : Node2D, IRoomEntity, IHittable, IPlaced, Movement.IMoves, ISoundSource
{
    /// <inheritdoc/>
    Collider Movement.IMoves.MovingBody => RequireBody();

    /// <summary>The name of the status in which an enemy is stopped and can be stood on.</summary>
    public const string Frozen = "frozen";

    /// <summary>The data file its values are read from (<see cref="Values"/>).</summary>
    [Export(PropertyHint.File)]
    public string DataFile { get; set; } = "";

    private EnemyValues? _values;

    /// <summary>The values its data file gives it, of the class its own kind reads (<see cref="NewValues"/>).</summary>
    public virtual EnemyValues Values => _values ?? throw new InvalidOperationException($"{Name} has not read its data file.");

    /// <summary>A set of values of the class its kind reads its data file as: a kind with values of its own makes its own.</summary>
    protected virtual EnemyValues NewValues() => new();

    /// <inheritdoc/>
    [Export]
    public Condition? PresentWhen { get; set; }

    /// <summary>The way it faces when its room is set up.</summary>
    [Export]
    public Facing StartsFacing { get; set; } = Facing.Left;

    /// <summary>Whether it goes on behaving however far from the view it is.</summary>
    [Export]
    public bool AlwaysActive { get; set; }

    /// <summary>
    /// Whether another just like it takes its place after it is killed: once what it left behind, its death effect and
    /// its drop, has gone, and a pause after that. Such an enemy is never recorded as gone. Turned off while it lives,
    /// none takes its place (#4502).
    /// </summary>
    [Export]
    public bool RespawnsWhenKilled { get; set; }

    /// <summary>How many updates it flashes for after being hurt.</summary>
    public int HurtFlashUpdates { get; private set; } = 8;

    /// <summary>Whether it stops behaving while it flashes from being hurt.</summary>
    public bool StunnedWhileHurt { get; private set; } = true;

    private Room? _room;
    private Health? _health;
    private Reactions _reactions = Reactions.None;
    private DropTable _drops = DropTable.Nothing;
    private Countdown _unhittable = Countdown.Over;
    private Countdown _statusLeft = Countdown.Over;
    private Countdown _flash = Countdown.Over;

    /// <summary>Whether a hit's hurt still holds it: from the hit until its flash has run down far enough.</summary>
    private bool _hurt;
    private TimelinePlayer? _animation;
    private readonly Dictionary<string, ShotType> _shots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _statusSounds = new(StringComparer.Ordinal);
    private string _hurtSound = "";
    private string _dudEffect = "";
    private string _dudSound = "";
    private Enemy? _replacement;
    private string _deathEffect = "";
    private readonly List<(HitKind Kind, string Effect)> _deathEffectsByKind = [];
    private Hit? _destroyedBy;
    private string _deathSound = "";

    /// <inheritdoc/>
    public new PixelPosition Position { get; set; }

    /// <summary>Its speed.</summary>
    public PixelVelocity Velocity { get; set; }

    /// <summary>The way it faces.</summary>
    public Facing Facing { get; set; }

    /// <summary>The room it is in.</summary>
    public Room Room => _room ?? throw new InvalidOperationException($"The enemy \"{Name}\" is not in a room.");

    /// <summary>Its health.</summary>
    public Health Health => _health ?? throw new InvalidOperationException($"The enemy \"{Name}\" is not in a room.");

    /// <summary>The status it is in, by name; empty for none.</summary>
    public string Status { get; private set; } = "";

    /// <summary>Whether it is frozen.</summary>
    public bool IsFrozen => Status == Frozen;

    /// <summary>How many more updates the enemy's status lasts; none when it is in no status.</summary>
    public int StatusUpdatesLeft => Status.Length > 0 ? _statusLeft.Remaining : 0;

    /// <summary>Whether it has been destroyed.</summary>
    public bool IsDead { get; private set; }

    /// <summary>Whether it is asleep: it neither behaves, nor can be hit, nor hurts on contact, until it is woken.</summary>
    public bool IsAsleep { get; private set; }

    /// <summary>Puts the enemy to sleep, as a boss is before its fight begins.</summary>
    public void Sleep() => IsAsleep = true;

    /// <summary>Wakes the enemy.</summary>
    public void Wake() => IsAsleep = false;

    /// <summary>
    /// How many turns it has taken while awake before the one it is taking: its first turn reads none. The count moves
    /// on once the turn's behaviour has been played, a hurt's or a frozen turn too, and before its timeline moves on,
    /// so a cue reads the turn counted. Play begun where another left off takes up its count.
    /// </summary>
    public int Updates { get; internal set; }

    /// <summary>Whether it was hurt in this update.</summary>
    public bool WasJustHurt { get; private set; }

    /// <summary>Whether it is flashing from being hurt.</summary>
    public bool IsFlashing => _flash.IsRunning;

    /// <summary>
    /// Whether it is hurt: from a hit that hurt it until its hurt ends, a little before its flash may (the hurt that
    /// holds its behaviour off where its data says it is stunned so). An enemy whose answer to a hit depends on
    /// whether it is hurt already asks this.
    /// </summary>
    protected bool IsHurt => _hurt;

    /// <summary>
    /// How many updates of its hurt's flash are left, none when it is not flashing: for an enemy that shows its hurt
    /// its own way and times that by the flash. Asked once its turn is over, it is what the turn left.
    /// </summary>
    protected int HurtFlashLeft => _flash.Remaining;

    /// <summary>Its timelines, by name.</summary>
    public TimelineSet Timelines { get; private set; } = TimelineSet.None;

    /// <summary>The name of the timeline it is showing; empty for none.</summary>
    public string Playing { get; private set; } = "";

    /// <summary>Whether its timeline is held where it is rather than moving on each update. An enemy sets this for as long as something keeps it from acting.</summary>
    protected bool HoldsTimeline { get; set; }

    /// <summary>
    /// Ends the step of its timeline it is on, whatever time the step had left (<see cref="TimelinePlayer.EndStep"/>):
    /// what it shows stays, and its timeline's next update is the first of what follows.
    /// </summary>
    protected void EndTimelineStep() => _animation?.EndStep();

    /// <summary>Whether the timeline it is showing, one that does not loop, has played through.</summary>
    public bool AnimationIsOver => _animation is { IsOver: true };

    /// <summary>The collider it moves through terrain with, if it has one.</summary>
    protected Collider? Body { get; private set; }

    /// <summary>The collider that blocks and carries the player, if its scene gives it one.</summary>
    protected Collider? Solid { get; private set; }

    /// <summary>
    /// The solid the engine gives an enemy that has no solid of its own, for the one state in which every enemy is
    /// solid: frozen, it blocks and carries by the shape its own size then has (<see cref="OwnSize"/>). It is made as
    /// the enemy freezes and taken away as it thaws, so that it is among the enemy's colliders only while the enemy
    /// does nothing: a class that goes through all its colliders never meets it. It is not the enemy's
    /// <see cref="Solid"/>.
    /// </summary>
    private Collider? _frozenSolid;

    /// <summary>What shows it, if its scene gives it a visual.</summary>
    protected ActorVisual? Visual { get; private set; }

    /// <summary>Where the player is: what most enemies aim at and move toward.</summary>
    protected PixelPosition Target => Room.Player.Position;

    /// <summary>
    /// Whether its place is inside the room's turn window now: the view widened as the game's definition says, and to
    /// either side by its own half-width, whatever else has it take turns (being always active, being frozen).
    /// </summary>
    protected bool IsWithinTurnReach => Room.IsWithinTurnReach(this);

    /// <summary>
    /// The side of it the player is on, by whole pixels: left when the player's whole pixel across is less than its
    /// own, right otherwise, so right when the two are in the same pixel.
    /// </summary>
    protected Facing TowardPlayer => Room.Player.Position.X.Whole < Position.X.Whole ? Facing.Left : Facing.Right;

    /// <summary>The gameplay random generator.</summary>
    protected GameRandom Random => Room.Session.Random;

    /// <inheritdoc/>
    public void EnterRoom(Room room)
    {
        // The one that takes its place is a copy of it as it was placed, taken before anything about it changes.
        if (RespawnsWhenKilled)
            _replacement = (Enemy)Duplicate();
        _room = room;
        Position = EntityNode.StartingPlace(this, Position);
        Facing = StartsFacing;
        EnemyValues values = NewValues();
        room.Content.ReadData(DataFile, values.Deserialize);
        _values = values;
        ContentLibrary.Made(DataFile, ReadValues);
        _health = new Health(Values.MaxHealth);
        Body = EntityNode.ColliderOf(this, ColliderRole.Body);
        Solid = EntityNode.ColliderOf(this, ColliderRole.Solid);
        _solidWhenNotFrozen = Solid is { Enabled: true };
        // Its own visual is the one named "Visual", wherever among its visuals that stands; failing that, the first.
        foreach (ActorVisual visual in Visuals)
        {
            visual.Bind(room.Content);
            if (Visual is null || (visual.Name == "Visual" && Visual.Name != "Visual"))
                Visual = visual;
        }

        // An enemy glows faintly all over, but for what glows of it already, so it can be made out in the dark (#4395).
        if (GlowsFaintly)
            GlowFaintly();
        OnEnterRoom();
    }

    /// <summary>
    /// Gives each of its visuals the faint glow (<see cref="SurfaceEmission.AddFaintTo"/>): as it enters the room, for one
    /// that <see cref="GlowsFaintly"/>, or when it comes to, for one that glows faintly only once it is seen.
    /// </summary>
    protected void GlowFaintly()
    {
        foreach (ActorVisual visual in Visuals.ToArray())
            SurfaceEmission.AddFaintTo(visual, SurfaceEmission.CreatureGlow);
    }

    /// <summary>
    /// Whether its visuals glow faintly all over, but for what glows of them already (<see
    /// cref="SurfaceEmission.AddFaintTo"/>), so it can be made out in the dark (#4395): every enemy's but what is the
    /// room's rock, as a face block and Spore Spawn's body are, and one that glows only once it is seen, which calls
    /// <see cref="GlowFaintly"/> itself then.
    /// </summary>
    protected virtual bool GlowsFaintly => true;

    /// <summary>
    /// The enemy's visuals: those that are its children, and those of a group of its scene that draws its children as
    /// one picture (Godot's <see cref="CanvasGroup"/>). An enemy of several visuals that is to be seen through as a
    /// whole stands them in such a group and sets the group's opacity, so that where one visual lies over another
    /// the one beneath does not show through.
    /// </summary>
    internal IEnumerable<ActorVisual> Visuals => GetChildren().SelectMany(child => child switch
    {
        ActorVisual visual => [visual],
        CanvasGroup group => group.GetChildren().OfType<ActorVisual>(),
        _ => Enumerable.Empty<ActorVisual>(),
    });

    private Standing _standing = Standing.Behind;

    /// <summary>
    /// Where it stands against the player and the rest of what stands in the room: as its data says as it enters, and
    /// as it sets for itself after, where its standing changes in play.
    /// </summary>
    public Standing Standing
    {
        get => _standing;
        set
        {
            _standing = value;
            ShowDepth();
        }
    }

    private bool _inFrontOfTiles;

    /// <summary>
    /// Whether its pictures lie in front of every tile of the room, the ones in front of the room's things too, as
    /// its data says ("in_front_of_tiles"). It is then drawn there, over the player as well, whatever its standing:
    /// the room draws in one order, and a thing in front of the tiles the player passes behind is in front of the
    /// player.
    /// </summary>
    public bool InFrontOfTiles
    {
        get => _inFrontOfTiles;
        set
        {
            _inFrontOfTiles = value;
            ShowDepth();
        }
    }

    private void ShowDepth()
    {
        RoomDepth.Stand(this, _standing);
        if (_inFrontOfTiles)
            ZIndex = RoomDepth.InFrontOfRoom;
    }

    /// <summary>What a picture's name holds where the word of the look it is shown in goes (<see cref="Look"/>).</summary>
    public const string LookPlaceholder = "{look}";

    /// <summary>
    /// The look it is drawn in where it is placed, for an enemy whose pictures come in one look for some rooms and
    /// another for others: the word its timelines' pictures are named with in place of
    /// <see cref="LookPlaceholder"/>, as they are read. Empty for an enemy every room draws alike.
    /// </summary>
    [Export]
    public string Look { get; set; } = "";

    /// <summary>
    /// Takes from its values, once they are read, what it keeps of them in forms of its own. A kind that keeps more of
    /// its own values takes them here too, after its base.
    /// </summary>
    /// <exception cref="InvalidDataException">The values cannot be used.</exception>
    protected virtual void ReadValues()
    {
        EnemyValues values = Values;
        _reactions = Reactions.From(values.Reactions);
        _drops = values.Drops is { } drops ? DropTable.From(drops) : DropTable.Nothing;
        Timelines = TimelineSet.From(DataFile, values.Timelines);
        if (Look.Length > 0)
            Timelines = Timelines.WithPictures(picture => picture.Replace(LookPlaceholder, Look, StringComparison.Ordinal));
        EntityNode.SizeColliders(this, values.Colliders);
        HurtFlashUpdates = values.HurtFlashUpdates ?? 8;
        _hurtColours = values.HurtColours is { } hurt ? Ui.ColourChange.From(hurt) : null;
        _frozenColours = values.FrozenColours is { } frozen ? Ui.ColourChange.From(frozen) : null;
        _inFrontOfTiles = values.InFrontOfTiles ?? false;
        Standing = values.Standing ?? Standing.Behind;
        StunnedWhileHurt = values.StunnedWhileHurt ?? true;
        _hurtSound = values.HurtSound ?? "";
        _dudEffect = values.Dud?.Effect ?? "";
        _dudSound = values.Dud?.Sound ?? "";
        _deathEffect = values.Death?.Effect ?? "";
        _deathSound = values.Death?.Sound ?? "";
        _deathEffectsByKind.Clear();
        foreach ((string kind, string effect) in values.Death?.ByKind ?? [])
            _deathEffectsByKind.Add((new HitKind(kind), effect));
        _statusSounds.Clear();
        foreach ((string status, string sound) in values.StatusSounds ?? [])
            _statusSounds[status] = sound;
        _shots.Clear();
        foreach ((string name, ShotData shot) in values.Shots ?? [])
            _shots[name] = ShotType.From(shot, Room.Content);
        if (values.PictureOffset is { } offset)
        {
            foreach (ActorVisual visual in Visuals)
                visual.PictureOffset = new Vector2I(offset.X, offset.Y);
        }
    }

    /// <summary>Called once as the enemy enters its room, after its values are loaded.</summary>
    protected virtual void OnEnterRoom()
    {
    }

    /// <summary>
    /// Counts on, for an update the enemies are held still through, the one thing of an enemy that does not stand
    /// still then: the time it cannot be hit for. The room asks it of each enemy whose turn it would have been. The
    /// time counts on only while the settling of hits reaches the enemy (<see cref="UnhittableTimeRuns"/>).
    /// </summary>
    internal void CountWhileHeldStill()
    {
        if (UnhittableTimeRuns)
            _unhittable = _unhittable.Stepped();
        WhileHeldStill();
    }

    /// <summary>
    /// Called on an update the enemies are held still through, when the enemy's turn would have come: for what of it,
    /// besides the time it cannot be hit for, does not stand still then, as a time of that kind one of its parts
    /// keeps for itself.
    /// </summary>
    protected virtual void WhileHeldStill()
    {
    }

    /// <summary>
    /// Whether the time the enemy cannot be hit for counts on this turn. What it is a time of is the settling of
    /// hits, which passes an enemy by while nothing of the player's can reach it: so it runs while the player's side
    /// can hit the enemy at all (<see cref="IsHitBy"/>). An enemy of several parts whose time is one part's says
    /// when that part is in reach, as one whose head is away while the rest of it still takes shots.
    /// </summary>
    protected virtual bool UnhittableTimeRuns => IsHitBy(HitSide.Player);

    /// <summary>Whether it has taken a turn yet.</summary>
    private bool _hadTurn;

    /// <summary>
    /// A copy of the timeline it shows, played for the look alone while it takes no turn but is in sight; dropped as it
    /// next takes a turn.
    /// </summary>
    private TimelinePlayer? _shownOutOfTurn;

    /// <summary>
    /// Plays one update of the timeline it shows, for the look alone, on an update it takes no turn but is in sight, as
    /// on a display wider than the camera's view, where it would otherwise stand pinned in one picture. Its own timeline
    /// stays where it stood and the copy's cues never come, so nothing of play changes; it shows its own timeline again
    /// as it next takes a turn. One frozen, asleep, dead or holding its timeline is shown as it is.
    /// </summary>
    internal void AnimateOutOfTurn()
    {
        if (_animation is not { } playing || HoldsTimeline || IsFrozen || IsAsleep || IsDead)
            return;

        // A timeline that does not loop is followed in play by whatever its cue starts, which the copy never hears: once
        // it has played out, the copy plays the enemy's rest from its start instead, and again each time that plays out,
        // so it is never seen held in one picture.
        if (_shownOutOfTurn is null)
            _shownOutOfTurn = playing.IsOver ? Rest() : TimelinePlayer.Resuming(playing.Timeline, playing.StepIndex, playing.Timeline.Steps[playing.StepIndex].Cues.Count);
        else if (_shownOutOfTurn.IsOver)
            _shownOutOfTurn = Rest();
        if (_shownOutOfTurn is null)
            return;
        _shownOutOfTurn.Step();
        ShowStep(_shownOutOfTurn.Shown);
    }

    /// <summary>The timeline it showed first, as it entered the room: its rest.</summary>
    private string _rest = "";

    /// <summary>A copy of its rest from the start, for the look alone.</summary>
    private TimelinePlayer? Rest() => _rest.Length > 0 ? new TimelinePlayer(Timelines.Get(_rest)) : null;

    /// <summary>
    /// Plays one update, its turn: its timers move on; its hits are settled, the player's shots tried against it and
    /// then its touch against the player, where it stood before moving; it behaves, unless a status or a hurt stops
    /// it; and its timeline moves on, unless it is frozen.
    /// </summary>
    internal void Step()
    {
        WasJustHurt = false;

        // What was shown for the look alone gives way to its own timeline, where that stood.
        if (_shownOutOfTurn is not null)
        {
            _shownOutOfTurn = null;
            if (_animation is { } own)
                ShowStep(own.Shown);
        }

        if (IsAsleep)
            return;
        bool unhittableAtStart = _unhittable.IsRunning;

        // The time it cannot be hit for counts on only on a turn the settling of hits reaches it: it passes it by
        // otherwise, and the time stands.
        if (UnhittableTimeRuns)
            _unhittable = _unhittable.Stepped();

        // Its hits are settled in its own turn, before it acts and where it stood before moving: the player's shots
        // are tried against it, then its touch against the player. An enemy that could not be hit as its turn began
        // takes part in neither, on the update that ends that too; nor does one on the first turn it ever takes,
        // which has shown nothing yet for a shot to land on or a touch to be made with.
        bool hadTurn = _hadTurn;
        _hadTurn = true;
        bool settlesHits = !unhittableAtStart && hadTurn;
        if (settlesHits && !SettlesHitsAfterActing && !SettleHits())
            return;

        // A hurt stops its behaviour from the turn the hit lands on, and holds off a status's time meanwhile. A
        // status holds the turn that finds its time run out, or finds that it no longer lasts, and ends with it;
        // on any other turn its time runs down. Being frozen ends the hurt's flash. A freeze whose time runs out on
        // this turn lets its body go at once: it holds the enemy still until it ends, but blocks no more.
        bool heldByHurt = StunnedWhileHurt && _hurt;
        bool heldByStatus = false;
        if (!heldByHurt && Status.Length > 0)
        {
            heldByStatus = IsFrozen;
            if (heldByStatus)
                (_flash, _hurt) = (Countdown.Over, false);
            if (_statusLeft.IsOver || !Room.Session.Definition.StatusLasts(Room.Session, Status))
            {
                EndStatus();
            }
            else
            {
                _statusLeft = _statusLeft.Stepped();
                if (!FreezeHolds && IsFrozen)
                    LetGoOfFrozenBody();
            }
        }

        // Held off from outside, it does nothing of its own on this turn, hurt or frozen or neither.
        bool heldOff = _heldOff.IsRunning, timelineHeldOff = _timelineHeldOff.IsRunning;
        (_heldOff, _timelineHeldOff) = (_heldOff.Stepped(), _timelineHeldOff.Stepped());
        bool behaves = !heldByHurt && !heldByStatus && !IsFrozen;
        if (heldOff)
            WhileHeldOff();
        else if (heldByHurt)
            WhileHurt();
        else if (behaves)
            Behave();
        else
            WhileFrozen();

        // Its own count moves on once the turn has been acted, whatever held it, and before its timeline does. The
        // timeline moves on through a hurt, whose hold is on the behaviour alone; only being frozen stops it, or a
        // hold from outside that says so.
        Updates++;
        if (!IsFrozen && !IsDead && !timelineHeldOff)
            StepAnimation();

        if (IsDead)
            return;
        AfterTimeline();

        // One whose hits are settled after it acts settles them here, with the parts its turn has just shaped.
        if (settlesHits && SettlesHitsAfterActing && !SettleHits())
            return;

        // The flash runs down once the turn has been played, and the hurt ends while some of it is left. A hurt with
        // no flash at all ends with the turn it began on.
        if (_flash.IsRunning)
            _flash = _flash.Stepped();
        if (_hurt && _flash.Remaining < Math.Max(1, Room.Session.Definition.EnemyHurtEndsAtFlashLeft))
            _hurt = false;

        // It is shown as it stands once its turn is over.
        ShowLook();
    }

    /// <summary>
    /// Whether it takes its whole turn with the room's objects, after the player and the projectiles and once the
    /// room's objects have had theirs, wherever the view is, in place of a turn in the enemies' pass: a kind that
    /// takes hits and acts as an enemy does but belongs to the room's fittings. The player's shots meet it as they
    /// move, as they meet the room's objects, since it may lie within one that stops them; one still standing on it
    /// is tried against it in that turn, and it touches the player there. No enemy does unless its kind says so.
    /// </summary>
    public virtual bool ActsWithObjects => false;

    /// <summary>
    /// Whether its hits are settled at the end of its turn, once it has acted and its timeline has moved on, with the
    /// parts that turn has shaped, in place of before it acts: a kind whose part that touches the cartridge ran as an
    /// enemy of its own, placed after the one that shapes it, which took the player's shots and touched the player in
    /// its own later turn. No enemy does unless its kind says so.
    /// </summary>
    public virtual bool SettlesHitsAfterActing => false;

    /// <summary>
    /// Settles the hits of its turn: the player's shots are tried against it, then its touch against the player, if
    /// it is not frozen. Returns whether it is still alive after them.
    /// </summary>
    private bool SettleHits()
    {
        Room.TryPlayerShotsAgainst(this);
        if (IsDead)
            return false;
        if (!FreezeHolds)
            TouchPlayer();
        return !IsDead;
    }

    /// <summary>This enemy's own behaviour for one update.</summary>
    protected abstract void Behave();

    /// <summary>
    /// Called in its behaviour's place on each turn a hurt holds the behaviour off: what of the enemy goes on while
    /// its body flashes. Nothing, unless the enemy says otherwise.
    /// </summary>
    protected virtual void WhileHurt()
    {
    }

    /// <summary>Shows the timeline named <paramref name="name"/> from its start. Naming the one showing changes nothing unless <paramref name="restart"/> is asked for.</summary>
    protected void Play(string name, bool restart = false)
    {
        if (name == Playing && !restart && _animation is not null)
            return;
        Playing = name;
        if (_rest.Length == 0)
            _rest = name;
        _animation = new TimelinePlayer(Timelines.Get(name));
        ShowStep(_animation.Shown);
    }

    /// <summary>
    /// Shows the timeline named <paramref name="name"/> from its start once the step showing has had its time: the
    /// picture showing stays out its updates, none of the cues left of the timeline it leaves come, and the new
    /// timeline's first cues come as its first step begins. It is the timeline playing from now.
    /// </summary>
    /// <exception cref="InvalidOperationException">It shows no timeline for another to follow.</exception>
    protected void PlayAfterStep(string name)
    {
        TimelinePlayer playing = _animation ?? throw new InvalidOperationException($"The enemy \"{Name}\" shows no timeline for \"{name}\" to follow.");
        Playing = name;
        playing.FollowWith(Timelines.Get(name));
    }

    /// <summary>
    /// Shows the timeline named <paramref name="name"/> from its start once the picture showing has been held
    /// <paramref name="updates"/> more updates, whatever time its step had left: none of the cues left of the
    /// timeline it leaves come. It is the timeline playing from now.
    /// </summary>
    /// <exception cref="InvalidOperationException">It shows no timeline for another to follow.</exception>
    protected void PlayAfterHolding(string name, int updates)
    {
        TimelinePlayer playing = _animation ?? throw new InvalidOperationException($"The enemy \"{Name}\" shows no timeline for \"{name}\" to follow.");
        Playing = name;
        playing.FollowAfterHolding(Timelines.Get(name), updates);
    }

    /// <summary>
    /// The place its timeline has reached, to pick it up from again later. Asked while a cue is being acted on, that is
    /// just past that cue, with the rest of the step still to come; asked at any other time, it is the start of the
    /// step that follows the one showing.
    /// </summary>
    /// <exception cref="InvalidOperationException">It shows no timeline, or the one it shows has ended.</exception>
    protected TimelineMark MarkTimeline()
    {
        TimelinePlayer playing = _animation ?? throw new InvalidOperationException($"The enemy \"{Name}\" shows no timeline to mark a place in.");
        if (_cueBeingActedOn >= 0)
            return new TimelineMark(Playing, _cueStep, _cueBeingActedOn + 1);
        if (playing.IsOver)
            throw new InvalidOperationException($"The timeline \"{Playing}\" of the enemy \"{Name}\" has ended and has no place to mark.");
        if (playing.IsAtStepStart || playing.IsFollowed)
            return new TimelineMark(Playing, playing.IsFollowed ? 0 : playing.StepIndex, 0);
        int next = playing.StepIndex + 1 < playing.Timeline.Steps.Count
            ? playing.StepIndex + 1
            : playing.Timeline.LoopsTo ?? throw new InvalidOperationException($"The timeline \"{Playing}\" of the enemy \"{Name}\" ends after the step showing.");
        return new TimelineMark(Playing, next, 0);
    }

    /// <summary>Picks its timeline up again from a place marked earlier.</summary>
    protected void ResumeTimeline(TimelineMark mark)
    {
        Playing = mark.Name;
        _animation = TimelinePlayer.Resuming(Timelines.Get(mark.Name), mark.Step, mark.CuesPassed);
        ShowStep(_animation.Shown);
    }

    /// <summary>
    /// The picture shown for a step of its timeline. The engine's enemy shows the step's own; an enemy whose pictures
    /// depend on something more, such as what state its body is in, says which here.
    /// </summary>
    protected virtual string PictureOf(TimelineStep step) => step.Picture;

    /// <summary>
    /// Shows a step of its timeline on its own visual: the picture it shows for the step, where the step puts its
    /// picture. A timeline that places its own pictures is shown where it places them.
    /// </summary>
    private void ShowStep(TimelineStep step) => Visual?.Show(step with { Picture = PictureOf(step) });

    /// <summary>
    /// Called for each cue the enemy's timeline reaches that is the enemy's own. The base acts on three itself:
    /// "sound:" and a sound's name asks for that sound, "always_active" makes the enemy go on behaving however far
    /// from the view it is, and "not_always_active" ends that.
    /// </summary>
    protected virtual void OnCue(string cue)
    {
    }

    /// <summary>The shot of the given name from its data file.</summary>
    /// <exception cref="InvalidOperationException">The enemy's data gives it no shot of that name.</exception>
    protected ShotType Shot(string name) =>
        _shots.TryGetValue(name, out ShotType? shot) ? shot : throw new InvalidOperationException($"The enemy \"{Name}\" has no shot named \"{name}\".");

    /// <summary>
    /// Launches one of its shots from <paramref name="at"/> at <paramref name="velocity"/>, and returns the
    /// projectile. The shot begins on the whole pixels of the place given, whatever part of a pixel the enemy's own
    /// place lends it, as the cartridge starts nearly everything its enemies launch; with
    /// <paramref name="keepsPartPixel"/> it begins exactly there, part of a pixel and all, as a Cacatac's spike does.
    /// </summary>
    protected Projectile Fire(string shot, PixelPosition at, PixelVelocity velocity, bool keepsPartPixel = false)
    {
        ShotType type = Shot(shot);
        Projectile projectile = type.Launch(keepsPartPixel ? at : PixelPosition.FromWhole(at.X.Whole, at.Y.Whole), velocity, HitSide.Enemies, this, this);

        // With no place free in the room the shot is not fired: what is returned is in no room, and is done with.
        if (Room.Spawn(projectile) && type.Sound.Length > 0)
            Room.Session.Sounds.Request(type.Sound, channel: "enemies", from: this);
        return projectile;
    }

    /// <summary>Asks for a sound, with a priority for a name that does not say its own.</summary>
    protected void Sound(string sound, SoundPriority priority = SoundPriority.Normal)
    {
        if (sound.Length > 0)
            Room.Session.Sounds.Request(sound, channel: "enemies", priority: priority, from: this);
    }

    /// <inheritdoc/>
    public virtual bool IsHitBy(HitSide side) => side != HitSide.Enemies && !IsDead && !IsAsleep;

    /// <summary>An enemy is not part of the room, unless it is one the old game made of the room's blocks.</summary>
    public virtual bool IsOfTheRoom => false;

    /// <inheritdoc/>
    public virtual bool Stops(Hit hit, Collider part) => false;

    /// <summary>Makes the enemy flash for <paramref name="updates"/> updates, as a hit that hurt it does.</summary>
    protected void FlashFor(int updates)
    {
        _flash = Countdown.Of(updates);
        Room.MarkHurt(Name);
    }

    /// <summary>
    /// Makes the enemy hurt with no hit, flashing for <paramref name="updates"/> updates: whatever a hurt holds off
    /// is held off from its next turn, as after a hit that hurt it.
    /// </summary>
    protected void BeHurtFor(int updates)
    {
        FlashFor(updates);
        _hurt = true;
    }

    /// <summary>Makes it one no hit can land on for <paramref name="updates"/> updates, as after a hit whose reaction says so.</summary>
    protected void BeUnhittableFor(int updates) => _unhittable = Countdown.Of(updates);

    /// <summary>Ends its hurt and its flash at once: its behaviour is held off no longer, from the turn this is called on.</summary>
    protected void EndHurt() => (_flash, _hurt) = (Countdown.Over, false);

    /// <summary>
    /// Has the player's shots tried against the enemy again, each where it stands and the enemy where it now is: for
    /// an enemy a part of which meets shots at a moment of its own turn, and not with the rest of it before it acts.
    /// Its own answer to a hit (<see cref="TakeHit"/>) says which of its parts answer at which of the two moments.
    /// </summary>
    protected void TryPlayerShotsNow() => Room.TryPlayerShotsAgainst(this);

    /// <summary>
    /// The damage <paramref name="hit"/> does to the enemy, by its answer to it (<paramref name="reaction"/>): the damage
    /// the hit brings in this game (<see cref="GameDefinition.DamageToEnemies"/>), lessened or added to by the answer.
    /// </summary>
    protected int DamageOf(Reaction reaction, Hit hit)
    {
        ArgumentNullException.ThrowIfNull(reaction);
        ArgumentNullException.ThrowIfNull(hit);
        return reaction.DamageFrom(Room.Session.Definition.DamageToEnemies(Room.Session, hit));
    }

    /// <inheritdoc/>
    public virtual HitResult TakeHit(Hit hit, Collider part)
    {
        if (IsDead)
            return HitResult.Ignored;

        // A hit its reaction lets pass takes no notice of it, whatever state it is in.
        Reaction reaction = ReactionTo(hit, part);
        if (reaction.Passes)
            return HitResult.Ignored;

        // One it swallows does nothing to it and is spent on it, with nothing shown.
        if (reaction.Swallows)
            return HitResult.Dud;
        if (_unhittable.IsRunning)
            return HitResult.Absorbed;

        int damage = DamageOf(reaction, hit);
        Health health = HealthOf(part);
        bool lethal = damage > 0 && health.WouldBeEmptiedBy(damage);
        bool takesStatus = reaction.StatusWhen == StatusWhen.Always ||
            (reaction.StatusWhen == StatusWhen.InsteadOfDying && lethal && !(Status == reaction.Status && _statusLeft.IsRunning));
        bool wasFrozen = IsFrozen;
        if (takesStatus)
        {
            BeginStatus(reaction.Status, Room.StatusUpdatesFor(reaction.Status, reaction.StatusUpdates));
            _unhittable = Countdown.Of(reaction.StatusUnhittableUpdates);
        }

        if (reaction.StatusWhen == StatusWhen.InsteadOfDying && takesStatus)
        {
            // The hit that would have killed it hurts it in everything but its health: it flashes and is heard as
            // from any hit, and the hurt holds off its turns, the status's time with them, for as long.
            BeHurtFor(Math.Max(0, HurtFlashUpdates - hit.FlashFewer));
            if (!wasFrozen && !hit.Quiet)
                Sound(_hurtSound);
            return HitResult.Hurt;
        }
        if (damage == 0)
        {
            if (takesStatus)
                return HitResult.Hurt;
            // One its reaction says it is only struck by shows no dud.
            if (reaction.Touches)
            {
                OnAbsorbed(hit, part);
                return HitResult.Touched;
            }

            HitResult answer = LeaveDud(hit);
            OnAbsorbed(hit, part);
            return answer;
        }

        health.Take(damage);
        _unhittable = Countdown.Of(reaction.UnhittableUpdates);
        BeHurtFor(Math.Max(0, HurtFlashUpdates - hit.FlashFewer));
        WasJustHurt = true;
        if (!IsFrozen && !hit.Quiet)
            Sound(_hurtSound);
        if (health.IsEmpty)
        {
            _destroyedBy = hit;
            if (!DiesAtOnce(hit))
                return HitResult.Hurt;
            Die();
            return HitResult.Destroyed;
        }

        OnHurt(hit, part);
        return HitResult.Hurt;
    }

    /// <summary>
    /// Called when a hit has emptied the enemy's health. An enemy whose death plays out over some updates returns
    /// false, takes no more hits, and calls <see cref="Die"/> itself when it is done.
    /// </summary>
    protected virtual bool DiesAtOnce(Hit hit) => true;

    /// <summary>
    /// The reaction to a hit that landed on <paramref name="part"/>. An enemy whose parts react differently says so here.
    /// </summary>
    protected virtual Reaction ReactionTo(Hit hit, Collider part) => _reactions.To(hit);

    /// <summary>
    /// The health a hit that landed on <paramref name="part"/> is taken from; emptying it destroys the enemy. The
    /// engine's enemy has one health. An enemy whose parts each have health of their own says which here.
    /// </summary>
    protected virtual Health HealthOf(Collider part) => Health;

    /// <summary>What the enemy leaves when it is destroyed, as its data file gives it.</summary>
    protected DropTable Drops => _drops;

    /// <summary>
    /// Leaves what the enemy's data gives for a shot that does it no harm ("dud"), where the shot is, and asks for
    /// the dud's sound. Only a hit that comes of something with a place leaves it, and only an enemy whose data gives
    /// one: the answer is then that the hit was a dud, and otherwise that it was absorbed. An enemy that answers a
    /// hit itself answers a harmless one with this.
    /// </summary>
    protected HitResult LeaveDud(Hit hit)
    {
        if (hit.At is not { } at || (_dudEffect.Length == 0 && _dudSound.Length == 0))
            return HitResult.Absorbed;
        if (_dudEffect.Length > 0)
            LeaveEffect(_dudEffect, at);
        Sound(_dudSound);
        return HitResult.Dud;
    }

    /// <summary>Called when a hit landed on the enemy and did it no damage and gave it no status.</summary>
    protected virtual void OnAbsorbed(Hit hit, Collider part)
    {
    }

    /// <summary>Called when a hit hurt the enemy without destroying it.</summary>
    protected virtual void OnHurt(Hit hit, Collider part)
    {
    }

    /// <summary>
    /// Destroys the enemy: it is recorded as gone and taken out of its room, and it leaves its <see cref="Remains"/>,
    /// which play its death and then leave its drop. One with no death to play leaves its drop at once. The death is
    /// the one its data gives for what destroyed it.
    /// </summary>
    public void Die() => Die(DeathEffectFor(_destroyedBy));

    /// <summary>
    /// Destroys the enemy in the death its data gives when no hit decides it, whatever hit last emptied its health: for
    /// an end that does not strike it, as Mother Brain's end of her first form ends her Rinkas, one of which a hit
    /// emptied before and which formed again whole since.
    /// </summary>
    protected void DieUnstruck() => Die(DeathEffectFor(null));

    /// <summary>
    /// Destroys the enemy as <see cref="Die()"/> does, in the death it names itself: <paramref name="death"/>, the
    /// data file of the timeline its remains play, in place of the one its data gives for what destroyed it; empty
    /// for no death to play. For an enemy whose death is settled by something of its own as it dies.
    /// </summary>
    protected void Die(string death)
    {
        ArgumentNullException.ThrowIfNull(death);
        if (IsDead)
            return;
        IsDead = true;

        // Dead, it stands in nobody's way from this moment: what moves later on the update it died on, as the
        // player does who stood on it frozen, does not meet it.
        DropFrozenSolid();
        if (Solid is not null)
            Solid.Enabled = false;
        if (CountsAmongKilled)
            Room.CountKilled();
        if (!RespawnsWhenKilled)
            Room.MarkGone(Name);
        Sound(_deathSound);
        // One that no longer comes back leaves its copy unused, and the copy goes with it as it leaves the room.
        Enemy? replacement = RespawnsWhenKilled ? _replacement : null;
        if (replacement is not null)
        {
            _replacement = null;
            // What comes back in its place takes its turns where it took them.
            Room.GiveTurnOf(this, replacement);
            OnReplacedBy(replacement);
        }
        if (death.Length > 0)
        {
            var remains = Remains.Of(FrameTimeline.Read(Room.Content, death), Position, _drops);
            LeftRemains = remains;
            if (replacement is not null)
                remains.ReplaceWith(replacement, Room.Session.Definition.SpentDropUpdates);
            Room.Spawn(remains);
        }
        else
        {
            Pickup? pickup = Drop(_drops, Position);
            if (replacement is not null)
                Room.SpawnLater(replacement, pickup is null ? [] : [pickup], Room.Session.Definition.SpentDropUpdates);
        }

        OnDied();
        Room.Remove(this);
    }

    /// <summary>What it left where it died, for what shows its death another way; none before it dies, or where its death leaves none.</summary>
    internal Remains? LeftRemains { get; private set; }

    /// <summary>The sound of its death, by name, as its data gives it ("death", "sound"); empty when it has none.</summary>
    protected string SoundOfDeath => _deathSound;

    /// <summary>The timeline of its death by <paramref name="hit"/>; of its death by nothing in particular when that is null.</summary>
    private string DeathEffectFor(Hit? hit)
    {
        if (hit is { } by)
        {
            foreach ((HitKind kind, string effect) in _deathEffectsByKind)
            {
                if (by.Carries(kind))
                    return effect;
            }
        }

        return _deathEffect;
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        // A copy never used, because the enemy left its room alive, goes with it.
        if (_replacement is { } unused && IsInstanceValid(unused))
            unused.Free();
        _replacement = null;
    }

    /// <summary>
    /// Leaves an effect in the room at <paramref name="at"/>, by the data file of its timeline; standing where
    /// <paramref name="standing"/> says, or where what is launched and left lies.
    /// </summary>
    protected Effect LeaveEffect(string file, PixelPosition at, Standing? standing = null)
    {
        Effect effect = Effect.Of(FrameTimeline.Read(Room.Content, file), at, standing: standing);
        Room.Spawn(effect);
        return effect;
    }

    /// <summary>
    /// What a hit has left of the enemy, as it stands: for a kind that carries a hit of its own onto another enemy
    /// (<see cref="TakeAftermath"/>).
    /// </summary>
    public HitAftermath AftermathOfHit => new(_shake.Remaining, _unhittable.Remaining, _flash.Remaining, Status, StatusUpdatesLeft);

    /// <summary>
    /// Gives the enemy what a hit left of another, or of a part of another: its shake, the time it cannot be hit, its
    /// hurt flash and its status take those counts in place of their own, a status of none ending the one it has.
    /// It counts them down on its own turns from then. Nothing of its health changes.
    /// </summary>
    public void TakeAftermath(HitAftermath left)
    {
        if (IsDead)
            return;
        _shake = Countdown.Of(left.ShakeShows);
        _unhittable = Countdown.Of(left.UnhittableUpdates);
        _flash = Countdown.Of(left.FlashUpdates);
        _hurt = left.FlashUpdates > 0;
        if (left.Status.Length > 0)
            BeginStatus(left.Status, left.StatusUpdates);
        else if (Status.Length > 0)
            EndStatus();
    }

    /// <summary>
    /// Takes the enemy out of its room at another's word, with no death: for a kind whose destroyed part deletes
    /// another enemy outright.
    /// </summary>
    public void BeTakenOut() => Vanish();

    /// <summary>Takes the enemy out of its room with no death: no effect, no drop, and not recorded as gone.</summary>
    protected void Vanish()
    {
        if (IsDead)
            return;
        IsDead = true;
        Room.Remove(this);
    }

    /// <summary>Rolls a drop table and leaves what it gives at <paramref name="at"/>. Returns the pickup left, if any.</summary>
    protected Pickup? Drop(DropTable table, PixelPosition at)
    {
        return Pickup.Dropped(Room, table, at);
    }

    /// <summary>Called as the enemy is destroyed, before it leaves its room.</summary>
    protected virtual void OnDied()
    {
    }

    /// <summary>
    /// Called as an enemy that is replaced when killed dies, with the copy that will take its place, which has not
    /// yet entered the room. A kind something of which is not set afresh by its setup, and so is found by the next
    /// of its place as the last one left it, hands that on here.
    /// </summary>
    protected virtual void OnReplacedBy(Enemy replacement)
    {
    }

    /// <summary>
    /// Whether the enemy is solid when it is not frozen, as a platform is: one that is not blocks only while frozen.
    /// </summary>
    public bool IsSolidWhenNotFrozen => _solidWhenNotFrozen;

    /// <summary>
    /// Runs a freeze's time out: the enemy is let go of it on its next turn, as a freeze whose time has run out is.
    /// An enemy that is not frozen is left as it is.
    /// </summary>
    public void Thaw()
    {
        if (IsFrozen)
            _statusLeft = Countdown.Over;
    }

    /// <summary>
    /// Puts the enemy in a status for a number of updates. Frozen, it stops and blocks and carries: by its solid
    /// collider, or, having none, by one the shape of its body.
    /// </summary>
    public void BeginStatus(string status, int updates)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        bool wasFrozen = IsFrozen;
        Status = status;
        _statusLeft = Countdown.Of(updates);
        if (IsFrozen && Solid is not null)
            Solid.Enabled = true;
        if (IsFrozen && Solid is null && OwnSize is { } own)
        {
            if (_frozenSolid is null)
            {
                _frozenSolid = new Collider { Name = "FrozenSolid", Role = ColliderRole.Solid };
                AddChild(_frozenSolid);
                Room.Collision.Register(_frozenSolid);
            }

            _frozenSolid.Rect = own.Rect;
        }
        else if (!IsFrozen)
        {
            DropFrozenSolid();
        }
        if (IsFrozen != wasFrozen || !wasFrozen)
            Sound(_statusSounds.GetValueOrDefault(status, ""));
        OnStatusBegan(status);
    }

    /// <summary>Called as the enemy is put in a status.</summary>
    protected virtual void OnStatusBegan(string status)
    {
    }

    /// <summary>Called as a status the enemy was in ends.</summary>
    protected virtual void OnStatusEnded(string status)
    {
    }

    /// <summary>
    /// Moves the enemy across by its speed and returns what happened. No solid stops an enemy but one that stands as
    /// part of the room, whatever the options say of solids.
    /// </summary>
    protected MoveResult MoveAcross(MoveOptions options) =>
        Room.Mover.MoveAcross(RequireBody(), Velocity.X, options with { StoppedBySolids = false });

    /// <summary>Moves the enemy down by its speed and returns what happened; as across, no solid but the room's stops it.</summary>
    protected MoveResult MoveDown(MoveOptions options) =>
        Room.Mover.MoveDown(RequireBody(), Velocity.Y, options with { StoppedBySolids = false });

    /// <summary>
    /// Whether the player stands on the enemy's solid collider: the two overlap across, the player's feet are no
    /// more than <paramref name="feetAbove"/> pixels over its top, and the middle of the player, reckoned that many
    /// pixels lower, lies above the collider's own. So a rider sunk into the top rides still, until their middle
    /// passes the collider's, and one that close over it rides already. How close is the game's to say, and may be
    /// one enemy's own.
    /// </summary>
    protected bool IsRiddenByPlayer(int feetAbove)
    {
        if (Solid is not { Enabled: true } solid)
            return false;
        PixelRect top = solid.RoomRect, rider = Room.Player.BodyRect;
        if (rider.Left >= top.Right || rider.Right <= top.Left)
            return false;
        return top.Top - rider.Bottom <= feetAbove && rider.Top + rider.Bottom + 2 * feetAbove < top.Top + top.Bottom;
    }

    /// <summary>
    /// Gives the player <paramref name="offset"/> to move by: for an enemy that takes its rider with it, or pushes
    /// whoever it meets. In its own turn, before the player has moved, the offset becomes part of the player's own
    /// move of that update (<see cref="Player.MoveFromOutside"/>), so the enemies whose turns come after meet
    /// the player where they were; given at any other time it moves them at once, as far as terrain lets them go.
    /// </summary>
    protected void ShiftPlayer(PixelOffset offset)
    {
        // Moved at once, the player is carried as far as terrain lets them go, and into a way out of the room as by
        // their own move.
        MoveOptions carried = MoveOptions.AmongBlocks with { Slopes = SlopeTreatment.Wall, StoppedByWaysOut = false };
        Room.Player.MoveFromOutside(offset, carried);
    }

    /// <inheritdoc/>
    public void ShowPosition()
    {
        if (!_shake.IsRunning)
        {
            EntityNode.Show(this, Position);
            return;
        }

        // Shaken, it is shown a pixel to one side, two of its turns each way by its own count; where it is stays.
        EntityNode.Show(this, Position + PixelOffset.FromWhole(Updates % 4 >= 2 ? -1 : 1, 0));
        _shake = _shake.Stepped();
    }

    /// <summary>The updates left for which it is shown shaken.</summary>
    private Countdown _shake = Countdown.Over;

    /// <summary>
    /// Shakes the enemy where it is shown: for the next <paramref name="shows"/> updates it is shown a pixel to the
    /// right or to the left by turns, by its own count of turns. Only what is seen moves: it is met where it is.
    /// </summary>
    public void ShakeFor(int shows) => _shake = Countdown.Of(shows);

    /// <summary>
    /// Holds the enemy off what it does of its own, from outside, for its next <paramref name="turns"/> turns: it
    /// takes them, its hits are settled and its count moves on, but it does not behave; and for the first
    /// <paramref name="timelineTurns"/> of them its timeline stands as well. A game whose player can stop an enemy
    /// short without hurting it, as this game's grapple line does the enemy its end reaches, asks it here.
    /// </summary>
    public void HoldOff(int turns, int timelineTurns = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(turns);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(timelineTurns, turns);
        (_heldOff, _timelineHeldOff) = (Countdown.Of(turns), Countdown.Of(timelineTurns));
    }

    /// <summary>The turns it is still held off its behaviour for, and those of them its timeline stands through.</summary>
    private Countdown _heldOff = Countdown.Over, _timelineHeldOff = Countdown.Over;

    /// <summary>
    /// Called on a turn the enemy is held off from outside (<see cref="HoldOff"/>), in place of its behaviour: for
    /// what of it is a thing of its own and goes on meanwhile. The engine's enemy does nothing.
    /// </summary>
    protected virtual void WhileHeldOff()
    {
    }

    /// <summary>Moves the enemy's timeline on by one update and hands it the cues reached.</summary>
    /// <summary>
    /// Called in each of its turns once its timeline has moved on, or would have: what of the enemy goes by where its
    /// timeline has left it takes its place here, as a part that the cartridge keeps as an enemy of its own, taking its
    /// turn after this one's.
    /// </summary>
    protected virtual void AfterTimeline()
    {
    }

    private void StepAnimation()
    {
        if (_animation is null || HoldsTimeline)
            return;
        // A cue may start another timeline. The rest of the old step's cues are then dropped, and the new timeline's
        // first step begins in this same update, so that nothing is lost between the two.
        for (int switches = 0; ; switches++)
        {
            if (switches > MostTimelineSwitches)
                throw new InvalidOperationException($"The timelines of the enemy \"{Name}\" start one another without end; the last was \"{Playing}\".");
            TimelinePlayer playing = _animation;
            FrameTimeline stepped = playing.Timeline;
            _cueStep = playing.StepIndex;
            IReadOnlyList<string> cues = playing.Step();
            for (int index = 0; index < cues.Count && _animation == playing; index++)
            {
                string cue = cues[index];
                _cueBeingActedOn = stepped.Steps[_cueStep].Cues.Count - cues.Count + index;
                // Three cues mean the same for every enemy; the rest are the enemy's own.
                if (cue.StartsWith("sound:", StringComparison.Ordinal))
                    Sound(cue["sound:".Length..]);
                else if (cue == "always_active")
                    AlwaysActive = true;
                else if (cue == "not_always_active")
                    AlwaysActive = false;
                else
                    OnCue(cue);
                _cueBeingActedOn = -1;
                if (IsDead)
                    return;
            }

            if (_animation == playing)
                break;
        }

        // The picture is that of the step this update fell in: it changes on the update the step's cues come.
        ShowStep(_animation.Shown);
    }

    /// <summary>How many times in one update its timelines may start one another before that is taken for a mistake in them.</summary>
    private const int MostTimelineSwitches = 64;

    /// <summary>The step whose cues are being acted on, and which of them; the latter is below nothing when none is.</summary>
    private int _cueStep;
    private int _cueBeingActedOn = -1;

    /// <summary>
    /// Shows the enemy as it is: frozen, flashing from a hurt, or neither. A look its data gives colours for is its
    /// own pictures in those colours; one it gives none for is a tint of its picture.
    /// </summary>
    private void ShowLook()
    {
        if (Visual is null)
            return;
        // The hurt flash is asked first, on its own turns, over the enemy's own look: a frozen enemy shows its frozen
        // look only while the flash does not, as the cartridge's draw chooses.
        bool flashes = ShowsHurtFlash, frozen = !flashes && ShowsFrozenLook;
        Visual.Tint(flashes && _hurtColours is null ? HurtTint : frozen && _frozenColours is null ? FrozenTint : Colors.White);
        ShowColours(_frozenColours, frozen, FrozenColours, _frozenShownOn);
        ShowColours(_hurtColours, flashes, HurtFlashColours, _flashShownOn);
    }

    /// <summary>
    /// Shows a look's colours on each of the enemy's visuals while the look shows, and takes them back when it does
    /// not: one drawn in parts takes the look whole. A change is worked out for a visual by the pictures it shows, so
    /// one that shows none yet is left until it does, and one that has the look is shown it again each update, since
    /// it may have taken up another set of its pictures.
    /// </summary>
    /// <param name="colours">The look's colours, as the enemy's data gives them; null for a look shown as a tint.</param>
    /// <param name="shows">Whether the look shows on this update.</param>
    /// <param name="name">The name the look's colours are shown under.</param>
    /// <param name="shownOn">The visuals the look's colours are showing on now.</param>
    private void ShowColours(Ui.ColourChange? colours, bool shows, string name, HashSet<ActorVisual> shownOn)
    {
        if (colours is null || (!shows && shownOn.Count == 0))
            return;
        foreach (ActorVisual visual in Visuals)
        {
            if (visual.Picture.Length == 0 || (!shows && !shownOn.Contains(visual)))
                continue;
            (shows ? colours : Ui.ColourChange.None).ShowOn(visual, name);
            if (shows)
                shownOn.Add(visual);
            else
                shownOn.Remove(visual);
        }
    }

    /// <summary>The name its hurt flash's colours are shown under.</summary>
    private const string HurtFlashColours = "HurtFlash";

    /// <summary>The name its frozen look's colours are shown under.</summary>
    private const string FrozenColours = "Frozen";

    /// <summary>
    /// The colours its pictures are shown in while it shows frozen, as its data gives them ("frozen_colours"); null
    /// for one whose data gives none, which is tinted instead.
    /// </summary>
    private Ui.ColourChange? _frozenColours;

    /// <summary>The visuals of its own its frozen look's colours are showing on now.</summary>
    private readonly HashSet<ActorVisual> _frozenShownOn = [];

    /// <summary>
    /// The colours its pictures are shown in while its hurt flash shows, as its data gives them ("hurt_colours");
    /// null for one whose data gives none, which is shown brighter instead.
    /// </summary>
    private Ui.ColourChange? _hurtColours;

    /// <summary>The visuals of its own its hurt flash's colours are showing on now.</summary>
    private readonly HashSet<ActorVisual> _flashShownOn = [];

    /// <summary>
    /// Whether the picture of this update shows the enemy's hurt flash: while the flash still runs once the turn
    /// has counted it down, on so many updates in turn as the game's definition gives the flash, by the enemies'
    /// passes counted with this one, which every enemy shares, so all that flash at once flash together. An enemy
    /// that shows its hurt its own way, and not by the flash every enemy shares, says so here.
    /// </summary>
    protected virtual bool ShowsHurtFlash
    {
        get
        {
            if (!_flash.IsRunning)
                return false;
            int each = Room.Session.Definition.EnemyFlashUpdatesEachWay;
            // The enemies are drawn once their pass is over, so the pass counted is this one too.
            return each == 0 || (Room.Session.EnemyPasses + 1) / each % 2 == 1;
        }
    }

    /// <summary>
    /// Whether the picture of this update shows the frozen look: steadily while as many updates of the freeze are
    /// left as the game's definition says, and then on so many updates in turn, by the updates left.
    /// </summary>
    public bool ShowsFrozenLook
    {
        get
        {
            if (!IsFrozen)
                return false;
            int each = Room.Session.Definition.FrozenLookBlinkUpdatesEachWay;
            return each == 0 || _statusLeft.Remaining >= Room.Session.Definition.FrozenLookSteadyUpdates
                || _statusLeft.Remaining % (2 * each) >= each;
        }
    }

    /// <summary>The tint of a frozen enemy whose data gives the look no colours.</summary>
    private static readonly Color FrozenTint = new(0.6f, 0.8f, 1.5f);

    /// <summary>The tint of an enemy flashing from a hit whose data gives the flash no colours.</summary>
    private static readonly Color HurtTint = new(2f, 2f, 2f);

    /// <summary>
    /// Takes away the solid the engine made for the enemy's freeze, if it has one. Its freeze goes on: an enemy that no
    /// longer meets the player while it stands frozen, as one that has hidden, gives up the solid it stood as.
    /// </summary>
    protected void DropFrozenSolid()
    {
        if (_frozenSolid is null)
            return;
        Room.Collision.Unregister(_frozenSolid);
        RemoveChild(_frozenSolid);
        _frozenSolid.QueueFree();
        _frozenSolid = null;
    }

    /// <summary>
    /// Called in its behaviour's place on each turn that begins with it frozen and no hurt holding it, as
    /// <see cref="WhileHurt"/> is on a turn a hurt holds it: what of the enemy goes on while its body stands frozen.
    /// The turn that finds the freeze's time run out is one of them: the freeze has ended by the time this is called
    /// on it (<see cref="IsFrozen"/> is false), and its behaviour comes back on the turn after. Nothing, unless the
    /// enemy says otherwise.
    /// </summary>
    protected virtual void WhileFrozen()
    {
    }

    /// <summary>Ends its being frozen at once, as the freeze's time running out does. Nothing for an enemy that is not frozen.</summary>
    protected void EndFreeze()
    {
        if (IsFrozen)
            EndStatus();
    }

    /// <summary>
    /// Whether its death counts it among the room's killed (<see cref="World.Room.EnemiesKilled"/>), which what opens
    /// on so many kills reads. Every enemy's does, but a kind whose death the game leaves out of that count.
    /// </summary>
    protected virtual bool CountsAmongKilled => true;

    /// <summary>
    /// Counts the enemy among the room's killed (<see cref="World.Room.EnemiesKilled"/>) as its death does, for one
    /// that is taken away without dying.
    /// </summary>
    protected void CountAsKilled() => Room.CountKilled();

    /// <summary>
    /// Whether a freeze holds the enemy's body: it is frozen with time of its freeze left. While it does the enemy
    /// blocks and is carried on, and touches no one; once the time has run out it stands still until the freeze ends
    /// on its next turn, but is no block and touches again, as the cartridge's frozen enemy is solid and harmless only
    /// while its freeze's count is above nought.
    /// </summary>
    private bool FreezeHolds => IsFrozen && _statusLeft.IsRunning;

    /// <summary>Lets go of the solid a freeze gave the enemy's body: its own solid goes back to how it is when not frozen.</summary>
    private void LetGoOfFrozenBody()
    {
        if (Solid is not null)
            Solid.Enabled = _solidWhenNotFrozen;
        DropFrozenSolid();
    }

    /// <summary>Ends the enemy's status.</summary>
    private void EndStatus()
    {
        if (IsFrozen)
            LetGoOfFrozenBody();
        else
            DropFrozenSolid();
        string ended = Status;
        Status = "";
        OnStatusEnded(ended);
    }

    /// <summary>Whether the enemy's solid collider is on when it is not frozen.</summary>
    private bool _solidWhenNotFrozen;

    /// <summary>
    /// Lets the enemy touch the player if a part of it overlaps the player's body. A player whose body is itself an
    /// attack is kept safe from no enemy by an earlier hurt: as an enemy that shows a picture takes its turn to
    /// touch, whatever safety a hurt left the player ends, whether or not the two then meet. A player still safe
    /// from a hurt is not touched at all: the touch is not looked for, and nothing the enemy does on touching
    /// them happens.
    /// </summary>
    private void TouchPlayer()
    {
        if (_animation is { Shown.Picture.Length: > 0 } && Room.Player.AttackEndsSafety && Room.Player.BodyPowers.Any(power => power.IsActive))
            Room.Player.BeInvincibleFor(0);
        if (Room.Player.IsInvincible)
            return;
        if (PartTouchingPlayer() is { } part)
            Touch(part);
    }

    /// <summary>
    /// The collider that is the enemy's own size: the one it moves through the room by, whatever shape its pose gives
    /// what can be hit of it; failing one, as for an enemy that never meets terrain, the solid it stands in the way
    /// by; failing that, its first hurtbox; failing any, its first hitbox. Null where it has none of the four.
    /// </summary>
    private Collider? OwnSize
    {
        get
        {
            var parts = EntityNode.CollidersOf(this).ToList();
            return parts.FirstOrDefault(collider => collider.Role == ColliderRole.Body)
                ?? parts.FirstOrDefault(collider => collider.Role == ColliderRole.Solid)
                ?? parts.FirstOrDefault(collider => collider.Role == ColliderRole.Hurtbox)
                ?? parts.FirstOrDefault(collider => collider.Role == ColliderRole.Hitbox);
        }
    }

    /// <summary>Half the width of the enemy's own size (<see cref="OwnSize"/>); nothing where it has none.</summary>
    public int BodyHalfWidth => OwnSize is { } own ? own.RoomRect.Width / 2 : 0;

    /// <summary>
    /// The enemy's own size where it stands, in room pixels (<see cref="OwnSize"/>); null where it has none. What
    /// measures itself against the enemy and not against what its pose gives of it to be hit, as a game's grappling
    /// line may, asks this.
    /// </summary>
    public PixelRect? OwnRect => OwnSize?.RoomRect;

    /// <summary>Whether no hit can land on it for the moment, as for the updates a hit whose reaction says so leaves it so.</summary>
    public bool IsSafeFromHits => _unhittable.IsRunning;

    /// <summary>The part of the enemy that overlaps the player's body, if one does: a hitbox, or failing any hitboxes a hurtbox.</summary>
    protected Collider? PartTouchingPlayer()
    {
        // Its hitboxes touch, if it has any enabled; failing them, its hurtboxes do.
        PixelRect player = Room.Player.BodyRect;
        Collider? hit = Touching(ColliderRole.Hitbox, player, out bool hasHitbox);
        return hasHitbox ? hit : Touching(ColliderRole.Hurtbox, player, out _);
    }

    /// <summary>The first of its enabled colliders of <paramref name="role"/> that overlaps <paramref name="player"/>; whether it has any enabled.</summary>
    private Collider? Touching(ColliderRole role, PixelRect player, out bool hasAny)
    {
        hasAny = false;
        foreach (Collider collider in EntityNode.CollidersOf(this))
        {
            if (!collider.Enabled || collider.Role != role)
                continue;
            hasAny = true;
            if (collider.RoomRect.Overlaps(player))
                return collider;
        }

        return null;
    }

    /// <summary>Whether the player is standing on the enemy's solid or pressed against it.</summary>
    protected bool PlayerRestsAgainstIt()
    {
        if (Solid is not { Enabled: true } solid)
            return false;
        PixelRect body = Room.Player.BodyRect;
        var reach = new PixelRect(body.Left - 1, body.Top - 1, body.Width + 2, body.Height + 2);
        return reach.Overlaps(solid.RoomRect);
    }

    /// <summary>
    /// Whether the enemy's touch is a hit on the player though it does no damage: it takes no energy, and leaves them
    /// safe for a while and knocked back as any hit does. An enemy with no contact damage otherwise does nothing by
    /// touching.
    /// </summary>
    protected virtual bool TouchesWithoutDamage => false;

    /// <summary>
    /// Called each update that a part of the enemy touches the player. The engine's enemy hurts the player with its
    /// contact damage; an enemy that does something else to whoever it touches says so here.
    /// </summary>
    protected virtual void Touch(Collider part)
    {
        if (Values.ContactDamage <= 0 && !TouchesWithoutDamage)
            return;
        // The player is knocked away from the enemy by where the two stand in whole pixels, to the right when level.
        var direction = new PixelOffset(Pixels.FromWhole(Room.Player.Position.X.Whole >= Position.X.Whole ? 1 : -1), Pixels.Zero);
        Collider hurtbox = Room.Player.Hurtbox;
        HitResult result = Room.Player.TakeHit(
            new Hit(Values.ContactDamage, HitSide.Enemies, HitKind.Contact) { Direction = direction, Source = this }, hurtbox);
        if (result is HitResult.Hurt or HitResult.Destroyed)
            OnTouchedPlayer();
    }

    /// <summary>Called when the enemy's touch has hurt the player.</summary>
    protected virtual void OnTouchedPlayer()
    {
    }

    /// <summary>The enemy's body collider, which moving needs.</summary>
    private Collider RequireBody() =>
        Body ?? throw new InvalidOperationException($"The enemy \"{Name}\" has no body collider to move with.");
}
