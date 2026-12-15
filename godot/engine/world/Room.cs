using Engine.Actors;
using Engine.Collision;
using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Ui;
using Godot;

namespace Engine.World;

/// <summary>
/// One room of the game: a scene. It owns its terrain, everything placed in it, its collision, and the lists of what
/// is alive in it. It sets itself up when entered, steps everything in it in a fixed order, and forgets everything
/// when it is left; only facts recorded in progress survive. It holds no enemy's or object's behaviour.
/// </summary>
public partial class Room : Node2D
{
    /// <summary>
    /// The name of the area the room is in as authored; empty for a room on no map. Play reads where the world's layout
    /// puts the room (<see cref="Place"/>), of which this is the template.
    /// </summary>
    [Export]
    public string Area { get; set; } = "";

    /// <summary>The map cell of the room's top-left corner as authored, the template of <see cref="Place"/>'s.</summary>
    [Export]
    public Vector2I MapCell { get; set; }

    /// <summary>
    /// The cells of its area's map that are the room's own, from <see cref="MapCell"/>: those it is drawn in, which go
    /// with it wherever the world's layout puts it. Empty for a room on no map, or one whose every cell another room
    /// holds, as a room lying over another does.
    /// </summary>
    [Export]
    public Godot.Collections.Array<Vector2I> MapCells { get; set; } = [];

    /// <summary>The width and height of one map cell, in room pixels.</summary>
    [Export]
    public Vector2I MapCellSize { get; set; } = new(256, 256);

    /// <summary>The name the world knows the room by: its scene, or for a room made by code, its node's name.</summary>
    public string Scene => SceneFilePath.Length > 0 ? SceneFilePath : Name.ToString();

    /// <summary>Where the world's layout puts the room on the maps (<see cref="WorldLayout.PlaceOf"/>).</summary>
    public RoomPlace Place => Session.Layout.PlaceOf(Scene);

    /// <summary>The room's versions, in order; the first whose condition holds is used. Empty for a room with one version.</summary>
    [Export]
    public Godot.Collections.Array<RoomVersion> Versions { get; set; } = [];

    /// <summary>
    /// How many updates a status lasts in this room, by the status's name, in place of what the hit that gave it says.
    /// A status not listed lasts as long as the hit says.
    /// </summary>
    [Export]
    public Godot.Collections.Dictionary<string, int> StatusUpdates { get; set; } = [];

    /// <summary>How many updates a status lasts in this room, when a hit says it lasts <paramref name="updates"/>.</summary>
    public int StatusUpdatesFor(string status, int updates) => StatusUpdates.TryGetValue(status, out int inRoom) ? inRoom : updates;

    private GameSession? _session;
    private Player? _player;
    private Terrain? _terrain;
    private CollisionWorld? _world;
    private Mover? _mover;

    private readonly List<Enemy> _enemies = [];

    /// <summary>
    /// Who takes a turn in the enemies' pass, in the order they joined: the enemies, and the objects that act with
    /// them. One that joins in another's stead takes its turn where that one did (<see cref="GiveTurnOf"/>).
    /// </summary>
    private readonly List<IRoomEntity> _enemyPass = [];

    /// <summary>Where each of those in the enemies' pass stands in it, and where each still to join in another's stead will.</summary>
    private readonly Dictionary<IRoomEntity, long> _turnRanks = new(ReferenceEqualityComparer.Instance);
    private long _nextTurnRank;

    /// <summary>
    /// Has <paramref name="successor"/>, when it joins the room, take its turns where <paramref name="of"/> takes
    /// them now, and not after everything that joined meanwhile: as what comes back in the place of an enemy
    /// destroyed does, the cartridge keeping the enemy's own slot for it.
    /// </summary>
    public void GiveTurnOf(IRoomEntity of, IRoomEntity successor)
    {
        ArgumentNullException.ThrowIfNull(of);
        ArgumentNullException.ThrowIfNull(successor);
        if (_turnRanks.TryGetValue(of, out long rank))
            _turnRanks[successor] = rank;
    }

    /// <summary>Puts something into the enemies' pass: where the one it succeeds stood, or last.</summary>
    private void JoinEnemyPass(IRoomEntity entity)
    {
        if (!_turnRanks.TryGetValue(entity, out long rank))
        {
            _turnRanks[entity] = _nextTurnRank++;
            _enemyPass.Add(entity);
            return;
        }

        int before = _enemyPass.FindIndex(other => _turnRanks[other] > rank);
        _enemyPass.Insert(before < 0 ? _enemyPass.Count : before, entity);
    }

    /// <summary>Takes something out of the enemies' pass.</summary>
    private void LeaveEnemyPass(IRoomEntity entity)
    {
        if (_enemyPass.Remove(entity))
            _turnRanks.Remove(entity);
    }
    private readonly List<Projectile> _projectiles = [];
    private readonly List<Pickup> _pickups = [];
    private readonly List<Effect> _effects = [];
    private readonly List<Remains> _remains = [];

    /// <summary>The places of what the enemies launch and leave behind, which decide whether each is made and when it takes its turn.</summary>
    private Places _places = new(0, []);

    /// <summary>Things waiting to be added to the room: each once what it waits for has gone, and then after its count of updates.</summary>
    private readonly List<(Node2D Node, List<Node> After, int Updates)> _arriving = [];
    private readonly List<RoomObject> _objects = [];
    private readonly List<RoomExit> _exits = [];
    private readonly List<ViewFloor> _viewFloors = [];
    private Vector2I _playerInView;
    private PixelPosition _playerAtUpdateStart;
    private readonly List<Trigger> _triggers = [];
    private readonly List<RoomEffect> _roomEffects = [];
    private readonly List<RoomSequence> _sequences = [];

    /// <summary>What takes its turn among the enemies and was left to enter later (<see cref="RoomEntry.EnemiesEnterLater"/>), in the order it is placed.</summary>
    private readonly List<IRoomEntity> _enemiesToEnter = [];
    private readonly List<Backdrop> _backdrops = [];
    private readonly List<IRoomEntity> _leaving = [];
    private readonly List<PatchSequence> _terrainChanges = [];

    /// <summary>
    /// The exit the player arrived at, until they have been in control and clear of it once. It takes no one until
    /// then, so that a player something brings in through it, as an elevator does, is not taken straight back.
    /// </summary>
    private RoomExit? _arrivedAt;
    private readonly HashSet<string> _gone = new(StringComparer.Ordinal);

    /// <summary>The enemies hurt since the room was set up, by name.</summary>
    private readonly HashSet<string> _hurt = new(StringComparer.Ordinal);

    /// <summary>The session the room is being played in.</summary>
    public GameSession Session => _session ?? throw NotSetUp();

    /// <summary>Where the room's assets are loaded from.</summary>
    public ContentLibrary Content => _content ?? Session.Content;

    /// <summary>The game's files as this room reads them: with pictures for its own set of graphics.</summary>
    private ContentLibrary? _content;

    /// <summary>The player.</summary>
    public Player Player => _player ?? throw NotSetUp();

    /// <summary>The room's terrain.</summary>
    public Terrain Terrain => _terrain ?? throw NotSetUp();

    /// <summary>The places the room's objects share (<see cref="RoomObjectPlaces"/>), made as the room is set up.</summary>
    public RoomObjectPlaces ObjectPlaces { get; private set; } = new(0);

    /// <summary>The room's collision.</summary>
    public CollisionWorld Collision => _world ?? throw NotSetUp();

    /// <summary>The room's mover.</summary>
    public Mover Mover => _mover ?? throw NotSetUp();

    /// <summary>The room's liquid, when it has one.</summary>
    public Liquid? Liquid { get; private set; }

    /// <summary>The version of the room's settings in use.</summary>
    public RoomVersion? Version { get; private set; }

    /// <summary>The version the room's terrain was loaded for as it was made ready (<see cref="Prepare"/>); none for a room not made ready, or once set up.</summary>
    private RoomVersion? _loadedFor;
    private bool _terrainLoaded;

    /// <summary>
    /// Whether the room's blocks show to an ability that reveals by sight (<see cref="RoomVersion.HidesBlocksFromSight"/>).
    /// What reveals asks before it shows anything of the terrain.
    /// </summary>
    public bool ShowsBlocksToSight => Version is not { HidesBlocksFromSight: true };

    /// <summary>Whether the room is a boss's, as the version of it in place says (<see cref="RoomVersion.HasBoss"/>).</summary>
    public bool HasBoss => Version is { HasBoss: true };

    /// <summary>The exit the player has entered, once they have; the mode in control begins the transition.</summary>
    public RoomExit? ExitEntered { get; private set; }

    /// <summary>
    /// Takes the player to have entered <paramref name="exit"/>, for whoever moves a player whose state keeps them
    /// from meeting exits by themselves. The first exit entered in an update stands.
    /// </summary>
    public void EnterExit(RoomExit exit)
    {
        ArgumentNullException.ThrowIfNull(exit);
        if (!_exits.Contains(exit))
            throw new InvalidOperationException($"The exit \"{exit.Name}\" is not one of the room \"{Name}\".");
        ExitEntered ??= exit;
    }

    /// <summary>
    /// The live enemies, in the order they take their turns: the order they joined the room, but for one that came back
    /// in the place of an enemy destroyed, which stands where that enemy stood (<see cref="GiveTurnOf"/>), as the
    /// cartridge keeps the enemy's own slot for it and goes through its enemies by slot.
    /// </summary>
    public IReadOnlyList<Enemy> Enemies => _enemies;

    /// <summary>The live projectiles, in the order they were launched.</summary>
    public IReadOnlyList<Projectile> Projectiles => _projectiles;

    /// <summary>The live pickups, in the order they appeared.</summary>
    public IReadOnlyList<Pickup> Pickups => _pickups;

    /// <summary>The room objects, in the order they joined the room.</summary>
    public IReadOnlyList<RoomObject> Objects => _objects;

    /// <summary>The room's exits.</summary>
    public IReadOnlyList<RoomExit> Exits => _exits;

    /// <summary>
    /// Whether a way out of the room lies over any of <paramref name="area"/>. A way out is open to whoever leaves
    /// by it, and a wall to a shot that meets terrain by its middle or by the edge it leads with.
    /// </summary>
    public bool HasExitOver(PixelRect area) => _exits.Any(exit => exit.Area.Overlaps(area));

    /// <summary>
    /// Whether a solid that stands as part of the room, as a door's cap or a gate does, lies over any of
    /// <paramref name="area"/>: other than <paramref name="except"/>'s own. To a shot that meets terrain by its middle
    /// or by the edge it leads with, the square of the room such a thing lies in is a wall.
    /// </summary>
    public bool HasStandingSolidOver(PixelRect area, ICollisionOwner? except = null) =>
        Collision.Overlapping(area, ColliderRole.Solid, except: except).Any(solid => solid.StandsAsTerrain);

    /// <summary>
    /// Whether <paramref name="target"/> is a thing that stands as part of a room, as a door's cap, a gate or an
    /// item's shell does: one with a solid that stands as terrain. What meets terrain where its move ends meets such
    /// a thing by the squares it lies in, as it meets blocks.
    /// </summary>
    public static bool IsStandingThing(IHittable target) =>
        target is Node node && EntityNode.CollidersOf(node).Any(collider => collider.Role == ColliderRole.Solid && collider.StandsAsTerrain);

    /// <summary>How many enemies have been killed in the room since it was set up, counting each time one that comes back is killed.</summary>
    public int EnemiesKilled { get; private set; }

    /// <summary>Counts an enemy's death.</summary>
    internal void CountKilled() => EnemiesKilled++;

    /// <summary>Whether any enemy in the room is alive.</summary>
    public bool HasLiveEnemies => _enemies.Any(enemy => !enemy.IsDead && !_leaving.Contains(enemy));

    /// <summary>
    /// Sets the room up for the player's arrival: chooses its version, loads its terrain, keeps the placed things whose
    /// conditions hold, puts each in its starting state, and places the player. A room set up to be played asks for
    /// its version's music once the version is chosen, before anything of the room enters, so that music its things
    /// ask for as they enter comes after the room's own.
    /// </summary>
    /// <summary>The steps of the room's preparation ahead of its setup (<see cref="BeginPreparing"/>) not yet taken, in order.</summary>
    private readonly Queue<Action> _preparing = new();

    /// <summary>
    /// Begins making the room ready ahead of its setup, as a door's passage begins (#4938), for <paramref name="player"/>'s
    /// arrival at <paramref name="entryPoint"/>. Its steps are taken one an update (<see cref="PrepareNext"/>), so that
    /// none of them makes an update long: its version chosen as things stand and its terrain loaded for it, then its
    /// backdrops' pictures loaded. Its setup does whatever of that is left, and loads the terrain again where the version
    /// it chooses then is another.
    /// </summary>
    public void BeginPreparing(GameSession session, Player player, string entryPoint)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(player);
        _session = session;
        _player = player;
        Entry = new RoomEntry(entryPoint, PixelVelocity.Zero, Facing.Right);
        _terrain = GetChildren().OfType<Terrain>().SingleOrDefault()
            ?? throw new InvalidOperationException($"The room \"{Name}\" must have exactly one Terrain.");
        _preparing.Clear();
        _preparing.Enqueue(PrepareTerrain);
        _preparing.Enqueue(PrepareBackdrops);
    }

    /// <summary>Takes the next step of the room's preparation (<see cref="BeginPreparing"/>), if one is left.</summary>
    public void PrepareNext()
    {
        if (_preparing.TryDequeue(out Action? step))
            step();
    }

    /// <summary>Chooses the room's version as things stand, and loads its terrain for it, its shadows built on a worker thread.</summary>
    private void PrepareTerrain()
    {
        RoomVersion? version = Versions.FirstOrDefault(version => version.When is null || version.When.IsTrue(this));
        LoadTerrain(version, ahead: true);
        (_loadedFor, _terrainLoaded) = (version, true);
    }

    /// <summary>Loads the pictures of the room's backdrops, drawn with its terrain's graphics.</summary>
    private void PrepareBackdrops()
    {
        ContentLibrary drawnWith = Session.Content.DrawnWith(Terrain.Graphics);
        foreach (Backdrop backdrop in GetChildren().OfType<Backdrop>())
            backdrop.LoadPictures(drawnWith);
    }

    /// <summary>
    /// Loads the room's terrain, in the layout of <paramref name="version"/> where it gives one: <paramref name="ahead"/>
    /// of the room's entering, its shadows built on a worker thread until it is settled (<see cref="Terrain.LoadAhead"/>).
    /// </summary>
    private void LoadTerrain(RoomVersion? version, bool ahead)
    {
        Terrain terrain = _terrain ?? throw new InvalidOperationException($"The room \"{Name}\" has no terrain.");
        if (version is not null && version.LayoutFile.Length > 0)
            terrain.LayoutFile = version.LayoutFile;
        if (ahead)
            terrain.LoadAhead(Session.Content);
        else
            terrain.Load(Session.Content);
    }

    public void Setup(GameSession session, Player player, RoomEntry entry, bool asksForMusic = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(entry);
        _session = session;
        _player = player;
        _gone.Clear();
        _hurt.Clear();
        ItemWasTaken = false;

        // A room is as dark as the world until something of it darkens it further.
        session.Light.RoomDark = 0;
        _places = new Places(session.Definition.EnemyPlaces, session.PlaceLeftovers);
        EnemiesKilled = 0;
        Entry = entry;
        ShownTurn = null;
        ExitEntered = null;

        _terrain = GetChildren().OfType<Terrain>().SingleOrDefault()
            ?? throw new InvalidOperationException($"The room \"{Name}\" must have exactly one Terrain.");

        // The room's tiles lie behind everything standing in it, wherever the terrain comes among its things.
        _terrain.ZIndex = RoomDepth.Tiles;
        // The conditions that choose a version, and that decide which placed things are present, are asked before the
        // room has any enemies: they are about what has happened, not about what is in the room.
        _world = new CollisionWorld(_terrain);
        _mover = new Mover(_world);
        Version = Versions.FirstOrDefault(version => version.When is null || version.When.IsTrue(this));
        session.Light.RoomLit = Version is { Lit: true };

        // A room made ready ahead has its terrain loaded already, unless the version it chooses now is another (#4938).
        // What is left of its preparation is done here as it is for any room.
        _preparing.Clear();
        if (!_terrainLoaded || _loadedFor != Version)
            LoadTerrain(Version, ahead: false);
        _terrain.Settle();
        (_loadedFor, _terrainLoaded) = (null, false);
        ObjectPlaces = new RoomObjectPlaces(Session.Definition.RoomObjectPlaces);
        _terrain.Places = ObjectPlaces;

        // The view takes up the room's screens and how each lets it in.
        int columns = Math.Max(1, (_terrain.WidthInPixels + Camera.Screen - 1) / Camera.Screen);
        int rows = Math.Max(1, (_terrain.HeightInPixels + Camera.Screen - 1) / Camera.Screen);
        ScreenScroll[] screens = Version is { Screens.Length: > 0 }
            ? [.. Version.Screens.Select(screen => (ScreenScroll)screen)]
            : [.. Enumerable.Repeat(ScreenScroll.Open, columns * rows)];
        Session.ScrollCells.Load(columns, rows, screens, Version?.ScrollLayout ?? "", Session.Content);
        Session.Camera.EnterRoom(Session.ScrollCells, columns, rows);
        // A room that holds the view at one place is a framed shot: its view is shown in the display's middle.
        Session.Shown.EnterRoom(Session.ScrollCells, columns, rows, viewOnly: ViewHeld, hidesBelowViewRest: HidesBelowViewRest, priority: PriorityScreens);
        _reach = new ViewReach(_terrain, Name);
        _playerInView = PlayerInView;
        // What stands in the room is drawn with the graphics the room's layout is drawn with.
        _content = Session.Content.DrawnWith(_terrain.Graphics);
        foreach (string patch in Version?.Patches ?? [])
            _terrain.ApplyPatch(patch);
        if (asksForMusic)
            Session.Sounds.EnterRoom(this);

        PutUpHeads();
        foreach (Node child in GetChildren())
        {
            if (child is IPlaced { PresentWhen: { } present } && !present.IsTrue(this))
            {
                RemoveChild(child);
                child.Free();
            }
        }

        WallUpExitsLeadingNowhere();

        if (player.GetParent() != this)
        {
            player.GetParent()?.RemoveChild(player);
            AddChild(player);
        }

        // The player has a depth of their own, so nothing is in front of them or behind them by when it came in.
        player.ZIndex = RoomDepth.Player;

        Join(player);

        // Said on the console, so that whoever plays can name the room when they report something, and kept by the
        // session for a recording of it to write.
        session.EnteredRoom(Scene, entry.EntryPoint);
        GD.Print($"[update {session.UpdateNumber}] room: {session.LastArrival!.Room}, entered at {(entry.EntryPoint.Length > 0 ? entry.EntryPoint : "a place given")}");
        // The player is put where they arrive before anything else enters, so that what enters finds them there.
        PlacePlayer(entry);
        _playerAtUpdateStart = Player.Position;

        // Whoever brings the player in keeping the view puts the view where it belongs.
        // A place play begins at may say where the view is put; otherwise it is put about the player.
        void PlaceFirstView()
        {
            if (!entry.KeepsView)
            {
                if (entry.ViewAt is { } view)
                    Session.Camera.Place(view.X, view.Y);
                else if (entry.At is null && entry.AtFoundBy is null && GetNodeOrNull(entry.EntryPoint) is EntryPoint { PlacesView: true } begun)
                    Session.Camera.Place(begun.ViewAt.X, begun.ViewAt.Y, keepsFractions: true);
                else
                    Session.Camera.Place(Player.Position.X.Whole - Session.Camera.Width / 2, Player.Position.Y.Whole - Session.Camera.Height / 2);
            }

            if (ViewHeld)
                Session.Camera.MoveTo(ViewHeldAt.X, ViewHeldAt.Y);
        }

        PlaceFirstView();

        // The room's own pictures are ready before anything enters, so that what enters may change their colours.
        foreach (Backdrop backdrop in GetChildren().OfType<Backdrop>())
        {
            // A backdrop lies behind everything else in its room, wherever it comes among the room's things. The
            // depth is the room's to give: a backdrop a screen shows by itself, as the title's floor, has none. One
            // taken from the room's colours lies over the room and all in it, which it darkens.
            backdrop.ZIndex = backdrop.DarkensRoom ? RoomDepth.TakenFromRoom : RoomDepth.Backdrop;
            backdrop.Setup(Content, new Vector2I(_terrain.WidthInPixels, _terrain.HeightInPixels));
            _backdrops.Add(backdrop);

            // A turning floor is a picture of the room's rock, lit as its tiles are.
            if (backdrop is TurningFloor floor)
                _terrain.LightAlso(floor.Lit());
        }

        // The room's liquid is there before anything enters, so that what enters may ask it or act on it, wherever
        // the liquid comes among the room's things.
        foreach (Liquid liquid in GetChildren().OfType<Liquid>())
        {
            liquid.Setup(Content);
            Liquid = liquid;
        }

        foreach (Node child in GetChildren())
        {
            switch (child)
            {
                case global::Engine.Actors.Player:
                case global::Engine.World.Terrain:
                case global::Engine.World.Liquid:
                    break;
                case IRoomEntity entity:
                    if (HoldsPlace(entity) && !_places.TryTake(entity))
                        throw new InvalidOperationException($"The room \"{Name}\" places more of what enemies launch and leave than it has places for: \"{child.Name}\" has none.");
                    if (entry.EnemiesEnterLater && entity is Enemy or RoomObject { ActsWithEnemies: true })
                        _enemiesToEnter.Add(entity);
                    else
                        Join(entity);
                    break;
                case RoomExit exit:
                    _exits.Add(exit);
                    break;
                case CameraZone zone:
                    zone.Setup(this);
                    break;
                case ScreenClosedToDisplay closed:
                    closed.Setup(this);
                    break;
                case ScreenShownToDisplay shownToDisplay:
                    shownToDisplay.Setup(this);
                    break;
                case ViewFloor floor:
                    floor.Setup();
                    _viewFloors.Add(floor);
                    break;
                case Trigger trigger:
                    trigger.Setup();
                    _triggers.Add(trigger);
                    break;
                case RoomEffect effect:
                    effect.Setup(this);
                    _roomEffects.Add(effect);
                    break;
                case RoomSequence sequence:
                    _sequences.Add(sequence);
                    break;
            }
        }

        // Where the room's ways out lie is a wall to the enemies' and creatures' own moves, as a doorway's blocks are.
        _world.WaysOut = [.. _exits.Select(exit => exit.Area)];

        // What the way in changes of the room, it changes now that everything of the room is in it, and the first
        // view is settled again by what it left: a screen it closed or held to its top is so from the first picture.
        bool arrivalChanged = false;
        foreach (Trigger trigger in _triggers)
            arrivalChanged |= trigger.FireOnArrival(this);
        if (arrivalChanged)
            PlaceFirstView();

        foreach (RoomSequence sequence in _sequences)
            sequence.Setup(this);
        ShowAll();
    }

    /// <summary>
    /// Plays one update of the room, in a fixed order: the opening, in which the liquid moves, the sequences and
    /// projectiles with a part in it play that part, and then the session services that open an update play
    /// theirs; the room's effects, all but those that step as the update ends, and the liquid's pictures; the first
    /// part of the player's
    /// update, in which their input is read and their weapons fire; the player's own shots; enemies; the rest of the
    /// player's update, in which they move; triggers and exits; every other projectile, pickups and the remains of
    /// the destroyed; room objects, the terrain, the room's sequences and the effects that step as the update ends,
    /// as its shaking does. Groups named in
    /// <paramref name="stopped"/> do not run; the services that open the update always do. What the player's state
    /// holds still as it is asked is held from then on, and what the player lets go of as they are asked runs from
    /// then on, unless the room's sequences hold it.
    /// </summary>
    /// <param name="input">The update's input.</param>
    /// <param name="stopped">The groups of things that do not run.</param>
    /// <param name="play">Whoever plays the room and settles what of the update is play's; null for a room stepped by itself.</param>
    /// <param name="opensStill">Whether the room's part of the opening waits though the room is not stopped: its liquid does not move.</param>
    public void Step(GameInput input, Stopped stopped = Stopped.Nothing, IRoomPlay? play = null, bool opensStill = false)
    {
        if (_suspended is not null)
            throw new InvalidOperationException($"The room \"{Name}\" was given a new update while one was still suspended for a message.");
        if (_enemiesToEnter.Count > 0)
            throw new InvalidOperationException($"The room \"{Name}\" is played while {_enemiesToEnter.Count} of its enemies, left to enter later, have not been brought in.");
        _play = play;
        _heldStill = stopped;
        EnergySettled = EmptyEnergy.NotGone;
        _playerAtUpdateStart = Player.Position;
        // A projectile's part in the opening is played whatever is held still: what it does there is no shot's flight,
        // and goes on through held time as a blast already loosed goes on growing.
        OpenUpdate(movesLiquid: !opensStill && !stopped.HasFlag(Stopped.Surroundings), opensProjectiles: true);

        SettleWhoTakesTurns();

        // The room's conditions play on before anyone acts, each unless its group is held still, and then the
        // liquid's pictures: one that is started or told something during an update first shows it in the next. A
        // kind that says it steps as the update ends waits until then.
        foreach (RoomEffect effect in _roomEffects)
        {
            if (!effect.StepsAsUpdateEnds && !stopped.HasFlag(effect.HeldBy))
                effect.Step(this);
        }

        if (!stopped.HasFlag(Stopped.Surroundings))
            Liquid?.Step();

        if (!stopped.HasFlag(Stopped.Player))
        {
            Stopped heldByPlayer = Player.Stops;
            Player.BeginUpdate(Session.Definition.InputOfPlay(Session, input));

            // A state that holds things still from the moment it is asked for holds them through the rest of this
            // update: what was played before the player was asked has been played. And what the player let go of as
            // they were asked is let go for the rest of it, unless the room's sequences hold it: what has played
            // already stays as it played.
            stopped |= Player.StopsAsAsked;
            stopped &= ~(heldByPlayer & ~Player.Stops & ~StoppedBySequences);
            _heldStill = stopped;
        }
        else
        {
            // Held, the player plays nothing; what moves them on this update is counted afresh all the same.
            Player.BeginUnplayedUpdate();
        }

        // Played or held still, the player has now read what they read of the update before: this one's input is seen.
        Player.SeeInput(input);

        // The player's shots move, and hit, before the enemies act; a shot fired this update among them.
        if (!stopped.HasFlag(Stopped.PlayerShots))
        {
            foreach (Projectile projectile in _projectiles.ToList())
            {
                if (projectile.Side == HitSide.Player && !_leaving.Contains(projectile))
                    projectile.Step();
            }

            // The barriers take the last hit the shots left each of them, unless the room's objects are held still.
            if (!stopped.HasFlag(Stopped.Objects))
            {
                foreach (Objects.Barrier barrier in _objects.OfType<Objects.Barrier>().ToList())
                    barrier.TakeLastHit();
            }
        }

        if (!stopped.HasFlag(Stopped.Enemies))
        {
            StepEnemyPass();
            AnimateEnemiesOutOfTurn();

            // What has been left to be seen takes its turn as the enemies' pass ends, and stands still when they do.
            // An effect left later in the update first takes a turn on the next.
            StepEffects();
        }
        else
        {
            // Held still, the enemies whose turn it would have been do nothing but count on the time they cannot be
            // hit for: the cartridge's pass still goes through them while time is frozen, and counts that alone.
            foreach (Enemy enemy in _enemyPass.OfType<Enemy>().ToList())
            {
                if (_takingTurns.Contains(enemy) && !_leaving.Contains(enemy))
                    enemy.CountWhileHeldStill();
            }
        }

        // The pass is counted whether or not the enemies were held still through it.
        Session.CountEnemyPass();

        if (!stopped.HasFlag(Stopped.Player))
        {
            Player.FinishUpdate();
            if (Player.State.TriggerReach(Player) is { } reach)
            {
                var raised = new Dictionary<PixelRect, bool>();
                foreach (Trigger trigger in _triggers.ToList())
                    trigger.Step(this, reach, raised);
            }

            MeetExits();
        }

        if (!stopped.HasFlag(Stopped.Launched))
            StepWhatEnemiesLaunched();

        // What the player has done to the room's objects is found first, held still or not: the touch is found at
        // once, and what follows from it waits for the object's turn. Then the room's objects and the terrain's
        // changes, then its animations: each group unless it is held still.
        foreach (RoomObject roomObject in _objects.ToList())
        {
            if (!roomObject.ActsWithEnemies && !_leaving.Contains(roomObject))
                roomObject.MeetPlayer();
        }

        if (!stopped.HasFlag(Stopped.Objects))
        {
            ObjectPlaces.TakeTurn();
            StepObjects();
            foreach (PatchSequence change in _terrainChanges.ToList())
                change.Step(this);
            _terrainChanges.RemoveAll(change => change.IsOver);
        }

        if (!stopped.HasFlag(Stopped.Animations))
            Terrain.StepAnimations();
        if (!stopped.HasFlag(Stopped.Objects))
            Terrain.StepChanges();
        if (!stopped.HasFlag(Stopped.Animations))
        {
            foreach (Backdrop backdrop in _backdrops)
                backdrop.Step();
        }

        if (!stopped.HasFlag(Stopped.Objects))
            TakeWhatBroke();

        // A message asked for by now is shown before the update goes on: the rest of the update waits for it.
        if (Session.HasMessageWaiting)
        {
            _suspended = stopped;
            return;
        }

        FinishWhatWaited();
        Finish(stopped);
    }

    /// <summary>
    /// Tests the player against the room's exits, as each update does once the player has moved: an exit takes a
    /// player who reaches into it (<see cref="Player.Reaches"/>), by their body or by a move of it tried into the exit
    /// that something beside the exit stopped short, as a jump at a doorway that the wall under it stops. The exit
    /// they arrived by does not take them until their body has left it in control of themselves, and a state that
    /// meets no exits is taken by none. For whoever moves the player later in an update than their own movement.
    /// </summary>
    public void MeetExits()
    {
        PixelRect body = Player.BodyRect;
        if (_arrivedAt is not null && Player.State.InControl && !_arrivedAt.Area.Overlaps(body))
            _arrivedAt = null;
        if (Player.State.MeetsExits)
            ExitEntered ??= _exits.FirstOrDefault(exit => exit != _arrivedAt && Player.Reaches(exit.Area));
    }

    /// <summary>What the room's playing sequences hold still between them.</summary>
    public Stopped StoppedBySequences =>
        _sequences.Where(sequence => sequence.IsRunning).Aggregate(Stopped.Nothing, (all, sequence) => all | sequence.Stops);

    /// <summary>What was stopped in the update that is suspended for a message; null when none is.</summary>
    private Stopped? _suspended;

    /// <summary>Whoever plays the room on the update being played, if anyone does.</summary>
    private IRoomPlay? _play;

    /// <summary>What the update being played, or the last one played, holds still, as far as it has gone (<see cref="HoldsStill"/>).</summary>
    private Stopped _heldStill;

    /// <summary>
    /// Whether the update being played holds <paramref name="group"/> still from where it has got to, or the last
    /// update played did: for something told now that can act only in its group's turns.
    /// </summary>
    public bool HoldsStill(Stopped group) => (_heldStill & group) == group;

    /// <summary>What the update last played to its end settled about the player's energy running out.</summary>
    public EmptyEnergy EnergySettled { get; private set; }

    /// <summary>
    /// Whether the update last begun stopped after the room's objects because a message had been asked for: the rest
    /// of it, the shaking, the room's sequences, the effects, what leaves and arrives, and the view, has yet to be
    /// played.
    /// </summary>
    public bool UpdateIsSuspended => _suspended is not null;

    /// <summary>Plays the rest of the update that was suspended for a message.</summary>
    public void FinishSuspendedUpdate()
    {
        Stopped stopped = _suspended ?? throw new InvalidOperationException($"The room \"{Name}\" has no suspended update to finish.");
        _suspended = null;
        FinishWhatWaited();
        Finish(stopped);
    }

    /// <summary>What has asked to finish once this update's messages have been shown, in the order it asked.</summary>
    private readonly List<IFinishesAfterMessages> _finishing = [];

    /// <summary>
    /// Has something of the room finish what it began this update once every message asked for by the time the
    /// room's objects have played has been shown: as this same update goes on, before its end, whether a message was
    /// shown or none was asked for.
    /// </summary>
    public void FinishAfterMessages(IFinishesAfterMessages who)
    {
        ArgumentNullException.ThrowIfNull(who);
        _finishing.Add(who);
    }

    private void FinishWhatWaited()
    {
        IFinishesAfterMessages[] waited = [.. _finishing];
        _finishing.Clear();
        foreach (IFinishesAfterMessages one in waited)
            one.FinishAfterMessages();
    }

    /// <summary>The end of an update, after the room's objects and its terrain.</summary>
    private void Finish(Stopped stopped)
    {
        // The enemies' shots are tried against the player only now, each once where it stands: all have moved, and
        // the room's objects have played. The player says first whether any is tried at all.
        // While the enemies themselves are held still, what they launched strikes no one, though it may go on moving;
        // held still itself, it still strikes where it stands.
        if (!stopped.HasFlag(Stopped.Enemies) && Player.BeginEnemyShots())
        {
            foreach (Projectile projectile in EnemyShotsInTurn())
            {
                if (!_leaving.Contains(projectile))
                    projectile.MeetTargetsWhereItStands();
            }

            Player.EndEnemyShots();
        }

        // Then the player's shots against the enemies' shots, each of the enemies' in turn against each of the
        // player's, whether or not any was tried against the player.
        if ((stopped & (Stopped.PlayerShots | Stopped.Enemies)) == 0 && !Player.IsDying)
        {
            List<Projectile> shots = PlayerShotsInPlaceOrder();
            foreach (Projectile enemyShot in EnemyShotsInTurn())
            {
                if (!_leaving.Contains(enemyShot))
                    enemyShot.MeetShots(shots.Where(shot => !_leaving.Contains(shot)));
            }
        }

        // Then whatever a projectile has left for the end of the update, and then whatever an enemy has.
        if (!stopped.HasFlag(Stopped.PlayerShots) && !Player.IsDying)
        {
            foreach (Projectile projectile in _projectiles.ToList())
            {
                if (projectile is IClosingStep closing && !_leaving.Contains(projectile))
                    closing.StepClosing(this);
            }
        }

        if (!stopped.HasFlag(Stopped.Enemies))
        {
            foreach (Enemy enemy in _enemies.ToList())
            {
                if (enemy is IClosingStep closing && !_leaving.Contains(enemy) && !enemy.IsAsleep && _takingTurns.Contains(enemy))
                    closing.StepClosing(this);
            }
        }

        // The view follows the player before the room's sequences play, so they see where it now is; the shaking
        // comes after them, once all that may start it has run.
        // A sequence that moves the player for the view to follow plays first.
        if (!stopped.HasFlag(Stopped.Surroundings))
        {
            foreach (RoomSequence sequence in _sequences)
            {
                if (sequence.PlaysBeforeView)
                    sequence.Step(this);
            }
        }

        Follow(frozen: stopped.HasFlag(Stopped.Surroundings));

        // Play's own part of the update that comes here: whatever lasts beyond the room plays its update.
        _play?.AfterView(this);
        foreach (RoomSequence sequence in _sequences)
        {
            // Held still, the room's sequences do not move on; each plays only what it keeps going through that.
            if (stopped.HasFlag(Stopped.Surroundings))
                sequence.StepHeld(this);
            else if (!sequence.PlaysBeforeView)
                sequence.Step(this);
        }

        // Only now is a player with no energy left asked what follows: they die, unless the update has also taken
        // them into an exit or play says the update leads elsewhere, or are saved. Being saved forgets an exit
        // entered on this update; and the room does not shake on the update either begins.
        (bool mayDie, bool mayBeSaved) = _play?.EmptyEnergyTerms(this) ?? (true, true);
        EnergySettled = Player.SettleEmptyEnergy(mayDie && ExitEntered is null, mayBeSaved);
        bool energyGone = EnergySettled is EmptyEnergy.Saved or EmptyEnergy.Dying;
        if (EnergySettled == EmptyEnergy.Saved)
            ExitEntered = null;
        // Held still, the room is shown still: a shake neither counts on nor throws anything on such an update.
        _shownStill = stopped.HasFlag(Stopped.Surroundings);
        bool shakesEnemies = false, throwsRock = false;
        if (!energyGone)
        {
            foreach (RoomEffect effect in _roomEffects)
            {
                if (!effect.StepsAsUpdateEnds || stopped.HasFlag(effect.HeldBy))
                    continue;

                // A shake with updates left throws the room on this step of it.
                shakesEnemies |= effect is Earthquake { IsShaking: true, ThrowsThings: true };
                throwsRock |= effect is Earthquake { IsShaking: true, ThrowsTiles: true };
                effect.Step(this);
            }
        }

        RemoveLeaving();
        CountArriving(counts: !stopped.HasFlag(Stopped.Launched));
        MarkExplored();
        _launchedHidden = stopped.HasFlag(Stopped.Launched);
        ShowAll();

        // A shake that reaches what the enemies have launched does not throw the enemies: it starts the own shake of
        // each that took its turn over, once they have been shown, so that they are shown shaken from the next update
        // and for their shake's length after the room's last. One set in the room's rock (a face block, ISetInRock) is
        // thrown with the rock by a shake that throws it, and takes no shake of its own as well: the two together
        // cancelled across, and it shook up and down alone, then sideways alone once the rock was still (#4402).
        if (shakesEnemies)
        {
            foreach (Enemy enemy in _takingTurns.Where(enemy => !(throwsRock && enemy is ISetInRock)))
                enemy.ShakeFor(Session.Definition.ShakenEnemyShows);
        }
    }

    /// <summary>
    /// Opens an update of the room without playing it: the liquid moves and the sequences and projectiles with a part
    /// in the opening play that part, unless told not to, and then the session's services that open an update play
    /// theirs, unless told that the session's update is not opening. <see cref="Step"/> opens its own update; this
    /// is for a mode that plays only some of a room's update, as a passage between rooms does.
    /// </summary>
    public void OpenUpdate(bool movesLiquid = true, bool opensProjectiles = true, bool opensSession = true)
    {
        if (movesLiquid)
        {
            if (Liquid is { } liquid)
            {
                // Its first move after the room is set up only begins its motion, and is told to no one.
                if (liquid.Move())
                {
                    foreach (ILiquidWatcher watcher in Session.Services.OfType<ILiquidWatcher>())
                        watcher.LiquidMoved(Session, liquid);
                }
            }

            foreach (RoomSequence sequence in _sequences)
                sequence.OpenUpdate(this);
        }

        if (opensProjectiles)
        {
            foreach (Projectile projectile in _projectiles.ToList())
            {
                if (projectile is IOpeningStep opening && !_leaving.Contains(projectile))
                    opening.StepOpening(this);
            }
        }

        if (opensSession)
            Session.OpenUpdate();
    }

    /// <summary>
    /// Plays the parts of an update a passage between rooms asks for, with the player and the view left where they
    /// are: the terrain's own changes, the enemies, the enemies' projectiles, the room's objects, each only when
    /// asked. The effects go on with the enemies, and those that hold a place with the enemies' projectiles. What
    /// left or arrived is settled and everything is shown where it stands. What the player holds still
    /// (<see cref="Player.Stops"/>) is held through the passage too: the terrain's changes and the objects with the
    /// room's objects, its moving tiles with its animations, and the enemies' projectiles with what they launch.
    /// </summary>
    public void StepForTransition(bool terrain = false, bool enemies = false, bool enemyProjectiles = false, bool objects = false)
    {
        Stopped held = Player.Stops;
        bool animates = terrain && !held.HasFlag(Stopped.Animations), changes = terrain && !held.HasFlag(Stopped.Objects);
        if (animates)
        {
            Terrain.StepAnimations();
        }

        if (changes)
            Terrain.StepChanges();
        if (animates)
        {
            foreach (Backdrop backdrop in _backdrops)
                backdrop.Step();
            foreach (RoomSequence sequence in _sequences)
                sequence.StepBlocks(this);
        }

        if (changes)
            TakeWhatBroke();

        if (enemies)
        {
            // Through a door the list of who takes a turn is made as the pass begins.
            SettleWhoTakesTurns();
            StepEnemyPass();
            Session.CountEnemyPass();
        }

        bool launches = enemyProjectiles && !held.HasFlag(Stopped.Launched);
        if (launches)
            StepWhatEnemiesLaunched(shotsOnly: true);

        // What has been left to be seen plays on with the enemies; an effect that holds one of the places of what
        // the enemies launch has had its turn among their projectiles.
        if (enemies)
            StepEffects();

        if (objects && !held.HasFlag(Stopped.Objects))
            StepObjects();
        RemoveLeaving();
        CountArriving(counts: launches);
        _launchedHidden = held.HasFlag(Stopped.Launched);
        ShowAll();
    }

    /// <summary>
    /// The effects that hold no place take their turns, in the order they were left. One that holds a place takes
    /// its turn in the order of the places, with everything else that holds one.
    /// </summary>
    private void StepEffects()
    {
        foreach (Effect effect in _effects.ToList())
        {
            if (!effect.HoldsPlace && !_leaving.Contains(effect))
                effect.Step();
        }
    }

    /// <summary>
    /// The enemies' pass: each enemy that is active takes its turn, and among them, in the order all joined the
    /// room, each object that acts with the enemies.
    /// </summary>
    /// <summary>
    /// Has each enemy that took no turn but is in sight on the display play its timeline for the look alone, so a
    /// display wider than the camera's view shows it moving as it would, not pinned in one picture: nothing of play
    /// changes (<see cref="Enemy.AnimateOutOfTurn"/>).
    /// </summary>
    private void AnimateEnemiesOutOfTurn()
    {
        PixelRect shown = Session.Shown.RectOf(Session.Camera);
        int margin = Camera.Screen / 4;
        foreach (Enemy enemy in _enemies)
        {
            int x = enemy.Position.X.Whole, y = enemy.Position.Y.Whole;
            if (!_takingTurns.Contains(enemy) && !_leaving.Contains(enemy)
                && x >= shown.Left - margin && x < shown.Right + margin && y >= shown.Top - margin && y < shown.Bottom + margin)
                enemy.AnimateOutOfTurn();
        }
    }

    private void StepEnemyPass()
    {
        foreach (IRoomEntity entity in _enemyPass.ToList())
        {
            if (_leaving.Contains(entity))
                continue;
            if (entity is Enemy enemy)
            {
                // One that acts with the room's objects takes its turn with them.
                if (!enemy.ActsWithObjects && _takingTurns.Contains(enemy))
                    enemy.Step();
            }
            else
            {
                // An object that takes its turn only in view takes none outside the window, as an enemy does not.
                var roomObject = (RoomObject)entity;
                if (!roomObject.TurnsOnlyInView || _objectsInView.Contains(roomObject))
                    roomObject.Step();
            }
        }
    }

    /// <summary>
    /// What the enemies have launched and left takes its turns: first every projectile not the player's that holds no
    /// place, in the order launched, and then whatever holds a place, their shots, the remains of the destroyed, the
    /// pickups and the effects left to hold one, in the order of the places. What takes the place of something that
    /// has just had its turn, as a pickup takes that of the remains that leave it, waits for the next update.
    /// </summary>
    /// <param name="shotsOnly">Whether only the projectiles, and the effects that hold a place as they do, take a turn.</param>
    private void StepWhatEnemiesLaunched(bool shotsOnly = false)
    {
        // What took a place over since the last turns were taken has waited its update.
        _takenOver.Clear();
        var turned = new HashSet<IRoomEntity>();
        _places.TakeTurns(thing =>
        {
            if (_leaving.Contains(thing) || _takenOver.Contains(thing) || !turned.Add(thing))
                return;
            switch (thing)
            {
                case Projectile projectile:
                    projectile.Step();
                    break;
                case Pickup pickup when !shotsOnly:
                    pickup.Step();
                    break;
                case Remains remains when !shotsOnly:
                    remains.Step();
                    break;
                case Effect effect:
                    effect.Step();
                    break;
            }
        });
        _takenOver.Clear();
        JoinArrived();
    }

    /// <summary>What has taken over a place during the turns being taken, and so waits for the next update's.</summary>
    private readonly HashSet<IRoomEntity> _takenOver = [];

    /// <summary>
    /// Whether <paramref name="entity"/> has just taken over the place of something that left it, since the turns were
    /// last taken: in its place (<see cref="SpawnInPlaceOf"/>), or given the place whose turn was being taken (<see cref="Spawn"/>).
    /// </summary>
    public bool TakesOverPlace(IRoomEntity entity) => _takenOver.Contains(entity);

    /// <summary>
    /// Whether something holds one of the room's places for what the enemies launch and leave: a pickup, the remains
    /// of the destroyed, a projectile that is not the player's, and an effect whose leaver said so.
    /// </summary>
    private static bool HoldsPlace(IRoomEntity entity) =>
        entity is Pickup or Remains or Projectile { Side: not HitSide.Player } or Effect { HoldsPlace: true };

    /// <summary>Whether the room has a place free for something more the enemies launch or leave.</summary>
    public bool HasFreePlace => _places.HasFree;

    /// <summary>Everything that holds one of the room's places for what its enemies launch and leave, in the order of their turns.</summary>
    public IReadOnlyList<IRoomEntity> PlaceHolders => _places.Held();

    /// <summary>The place something the enemies launched or left holds in the room, counted from none; null when it holds none.</summary>
    public int? PlaceOf(IRoomEntity entity) => _places.PlaceOf(entity);

    /// <summary>
    /// What something that holds one of the room's places found there as it took it: where the place's last holder
    /// was and the speed it had, in this room or the one before (<see cref="PlaceLeftover"/>). A thing that sets no
    /// place or speed of its own as it is made starts from them.
    /// </summary>
    /// <exception cref="InvalidOperationException">The thing holds no place.</exception>
    public PlaceLeftover FoundInPlace(IRoomEntity holder) => _places.FoundBy(holder);

    /// <summary>The enemies' projectiles in the order they are tried: that of their places.</summary>
    private List<Projectile> EnemyShotsInTurn() =>
        [.. _places.Held().OfType<Projectile>().Where(projectile => projectile.Side == HitSide.Enemies)];

    /// <summary>The room's objects take their turns, all but those that act with the enemies.</summary>
    private void StepObjects()
    {
        foreach (RoomObject roomObject in _objects.ToList())
        {
            if (!roomObject.ActsWithEnemies && !_leaving.Contains(roomObject))
                roomObject.Step();
        }

        // An enemy that acts with the room's objects takes its whole turn after them, wherever the view is.
        foreach (Enemy enemy in _enemies.ToList())
        {
            if (enemy.ActsWithObjects && !_leaving.Contains(enemy))
                enemy.Step();
        }
    }

    /// <summary>Shows everything where it stands, with the room where the view has it: for whoever has moved the view or the player outside an update.</summary>
    public void ShowNow() => ShowAll();

    /// <summary>
    /// Adds something to the room later: once everything in <paramref name="after"/> has left the room, and then
    /// <paramref name="updates"/> updates on, counting only those on which what the enemies launch plays. The room owns it until then, and frees it if the room is left first.
    /// It joins as what the enemies launch and leave take their turns on the update it is due, after them: what plays
    /// later in that update, as a power bomb's blast does, finds it there.
    /// </summary>
    public void SpawnLater(Node2D node, IEnumerable<Node> after, int updates)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        if (node is not IRoomEntity)
            throw new ArgumentException($"A {node.GetType().Name} is not something that lives in a room.", nameof(node));
        _arriving.Add((node, [.. after], updates));
    }

    /// <summary>
    /// Counts down what is waiting to be added to the room, as the update ends. The wait after what it waited on has
    /// gone is held by a spent drop, one of what the enemies launch and leave: it is counted only when
    /// <paramref name="counts"/> says those play on this update.
    /// </summary>
    private void CountArriving(bool counts)
    {
        if (!counts)
            return;
        for (int index = _arriving.Count - 1; index >= 0; index--)
        {
            (Node2D node, List<Node> after, int updates) = _arriving[index];
            if (LeftToWaitFor(after) == 0 && updates > 0)
                _arriving[index] = (node, after, updates - 1);
        }
    }

    /// <summary>
    /// Adds what is due of what waits to be added: as the spent drop that holds its wait does on the cartridge, at
    /// the end of its count, among what the enemies launch and leave, so it is in the room for the rest of the update.
    /// </summary>
    private void JoinArrived()
    {
        for (int index = _arriving.Count - 1; index >= 0; index--)
        {
            (Node2D node, List<Node> after, int updates) = _arriving[index];
            if (LeftToWaitFor(after) > 0 || updates > 0)
                continue;
            _arriving.RemoveAt(index);
            Spawn(node);
        }
    }

    /// <summary>How many of what something waits for are still in the room, forgetting those that have left.</summary>
    private int LeftToWaitFor(List<Node> after)
    {
        after.RemoveAll(waited => !IsInstanceValid(waited) || waited.GetParent() != this);
        return after.Count;
    }

    /// <summary>
    /// Adds something to the room while it is being played. It first takes part in the phase after the one it was added
    /// in. Something that holds one of the places of what the enemies launch and leave is not added when the room has
    /// none free: it is done with, and this returns false. One given the place whose turn is being taken, what held it
    /// having just left it, takes that place over (<see cref="TakesOverPlace"/>), as the cartridge's pass hands the
    /// rest of a place's turn to whatever holds the place then.
    /// </summary>
    public bool Spawn(Node2D node)
    {
        if (node is not IRoomEntity entity)
            throw new ArgumentException($"A {node.GetType().Name} is not something that lives in a room.", nameof(node));
        if (HoldsPlace(entity))
        {
            if (!_places.TryTake(entity))
            {
                node.QueueFree();
                return false;
            }

            if (_places.HoldsTurnUnderWay(entity))
                _takenOver.Add(entity);
        }

        AddChild(node);
        Join(entity);
        return true;
    }

    /// <summary>
    /// Adds something to the room in the place of <paramref name="leaving"/>, which is taken out of the room: what is
    /// added holds the place the other held, and waits for the next update for its first turn.
    /// </summary>
    public void SpawnInPlaceOf(IRoomEntity leaving, Node2D node)
    {
        if (node is not IRoomEntity entity)
            throw new ArgumentException($"A {node.GetType().Name} is not something that lives in a room.", nameof(node));
        _places.HandOver(leaving, entity);
        _takenOver.Add(entity);
        Remove(leaving);
        AddChild(node);
        Join(entity);
    }

    /// <summary>
    /// Has a free place of the room held, for the pause of a spent drop (<see cref="GameDefinition.SpentDropUpdates"/>),
    /// by something that shows nothing at <paramref name="at"/>: what a drop that rolled nothing leaves where it was
    /// to be a thing of its own. With no pause, or no place free, nothing is held.
    /// </summary>
    public void HoldFreePlace(PixelPosition at)
    {
        int updates = Session.Definition.SpentDropUpdates;
        if (updates > 0)
            Spawn(Effect.HoldingPlace(at, updates));
    }

    /// <summary>
    /// Takes a spent drop out of the room and has the place it held go on being held, for the pause the game's
    /// definition gives (<see cref="GameDefinition.SpentDropUpdates"/>), by something that shows nothing. With no
    /// pause it is only taken out.
    /// </summary>
    public void HoldPlaceOf(IRoomEntity spent, PixelPosition at)
    {
        int updates = Session.Definition.SpentDropUpdates;
        if (updates > 0 && PlaceOf(spent) is not null)
            SpawnInPlaceOf(spent, Effect.HoldingPlace(at, updates));
        else
            Remove(spent);
    }

    /// <summary>
    /// Takes something out of the room. It is out of play at once, and is gone from the room at the end of the update.
    /// </summary>
    public void Remove(IRoomEntity entity)
    {
        if (!_leaving.Contains(entity))
            _leaving.Add(entity);

        // The place it held is free at once, for whatever is made next.
        _places.Free(entity);
    }

    /// <summary>Whether something has been taken out of the room during this update.</summary>
    public bool IsLeaving(IRoomEntity entity) => _leaving.Contains(entity);

    /// <summary>How the room was entered this time.</summary>
    public RoomEntry? Entry { get; private set; }

    /// <summary>
    /// The turn the room is shown with, or null while it is level. The player and the room's objects are drawn where
    /// the turn puts them; where they are, and everything that acts on it, is unchanged.
    /// </summary>
    public RoomTurn? ShownTurn { get; set; }

    /// <summary>Records that the thing placed in the room under <paramref name="name"/> is gone: dead, or opened.</summary>
    public void MarkGone(string name) => _gone.Add(name);

    /// <summary>Whether the thing placed in the room under <paramref name="name"/> is gone.</summary>
    public bool IsGone(string name) => _gone.Contains(name);

    /// <summary>Records that the enemy placed in the room under <paramref name="name"/> has been hurt.</summary>
    public void MarkHurt(string name) => _hurt.Add(name);

    /// <summary>Whether the enemy placed in the room under <paramref name="name"/> has been hurt since the room was set up.</summary>
    public bool WasHurt(string name) => _hurt.Contains(name);

    /// <summary>Records that the player has taken an item in the room.</summary>
    public void MarkItemTaken() => ItemWasTaken = true;

    /// <summary>Whether the player has taken an item in the room since it was set up.</summary>
    public bool ItemWasTaken { get; private set; }

    /// <summary>
    /// Lands a hit on everything that can be hit within <paramref name="area"/>: each owner of a hurtbox there that
    /// takes hits from the hit's side, once, in the order the hurtboxes were registered. Each decides what the hit
    /// does to it. An owner whose part takes no notice of the hit (<see cref="HitResult.Ignored"/>) is tried again by
    /// its next part there: the hit has not landed on it yet. Each is given back with the part the hit landed on and
    /// its answer.
    /// </summary>
    /// <param name="hit">The hit.</param>
    /// <param name="area">Where it lands, in room pixels.</param>
    /// <param name="from">Whatever delivers the hit, which it never lands on.</param>
    /// <param name="skipping">Targets the hit passes over, such as those a piercing shot has already hurt.</param>
    /// <param name="landsOn">Which targets the hit is tried against at all; every one, when null.</param>
    public IReadOnlyList<(IHittable Target, Collider Part, HitResult Result)> DeliverHit(
        Hit hit, PixelRect area, ICollisionOwner? from = null, IReadOnlySet<IHittable>? skipping = null, Func<IHittable, bool>? landsOn = null)
    {
        var results = new List<(IHittable, Collider, HitResult)>();
        var seen = new HashSet<ICollisionOwner>();
        foreach (Collider hurtbox in Collision.Overlapping(area, ColliderRole.Hurtbox, except: from))
        {
            ICollisionOwner owner = hurtbox.CollisionOwner;
            if (owner is not IHittable target || !target.IsHitBy(hit.Side) || seen.Contains(owner))
                continue;
            if (skipping is not null && skipping.Contains(target))
                continue;
            if (landsOn is not null && !landsOn(target))
                continue;
            if (owner is IRoomEntity entity && _leaving.Contains(entity))
                continue;
            HitResult result = target.TakeHit(hit, hurtbox);
            if (result != HitResult.Ignored)
                seen.Add(owner);
            results.Add((target, hurtbox, result));
        }

        return results;
    }

    /// <summary>
    /// Tries the player's shots against one enemy, each where it stands, in the order they are in the room, until
    /// one is answered: an enemy answers one shot on a turn, by ignoring it too, and the shots after it are not tried
    /// against it then, as the cartridge's test of an enemy leaves at the first shot that meets it. An enemy asks
    /// this in its own turn, before it acts: the player's shots do not hit enemies as they move.
    /// </summary>
    internal void TryPlayerShotsAgainst(Enemy enemy)
    {
        // They are tried in the order of their places, and the first that meets the enemy is the only one this turn.
        foreach (Projectile projectile in PlayerShotsInPlaceOrder())
        {
            if (!_leaving.Contains(projectile) && projectile.MeetEnemy(enemy))
                return;
        }
    }

    /// <summary>The player's shots, in the order of their places (<see cref="Weapons.InPlaceOrder"/>).</summary>
    private List<Projectile> PlayerShotsInPlaceOrder() =>
        [.. Player.Weapons.InPlaceOrder(_projectiles.Where(projectile => projectile.Side == HitSide.Player))];

    /// <summary>
    /// Plays a change to the terrain that takes some updates. The room steps it once an update until it is over,
    /// whatever becomes of whoever set it off.
    /// </summary>
    public void Play(PatchSequence change)
    {
        ArgumentNullException.ThrowIfNull(change);
        _terrainChanges.Add(change);
    }

    /// <summary>
    /// The ongoing damage the room does at <paramref name="point"/> this update, each amount with its source's name:
    /// none from what <paramref name="held"/> holds still.
    /// </summary>
    public IEnumerable<(string Source, int Hundredths)> OngoingDamageAt(PixelPosition point, Stopped held)
    {
        // The room's effects first, which take their turn before anything in the room acts, and then its liquid.
        foreach (RoomEffect effect in _roomEffects)
        {
            if (effect.IsActive && effect.DamageHundredths > 0 && !held.HasFlag(effect.HeldBy))
                yield return (effect.EffectName, effect.DamageHundredths);
        }

        if (Liquid is not null && Liquid.Type.DamageHundredths > 0 && !held.HasFlag(Stopped.Surroundings) && Liquid.IsSubmerged(point))
            yield return (Liquid.Type.Name, Liquid.Type.DamageHundredths);
    }

    /// <summary>How hard the room is shaking right now; zero when it is still.</summary>
    public int ShakeStrength => _roomEffects.OfType<Earthquake>().FirstOrDefault(quake => quake.IsShaking)?.Strength ?? 0;

    /// <summary>
    /// Whether the room has just begun to shake as <paramref name="shake"/> says: a shake of that strength, length,
    /// way and reach was started on this update and has not yet taken an update of its own. For what answers one kind of
    /// shake, as it starts, and no other.
    /// </summary>
    public bool HasJustBegunShaking(RoomShake shake)
    {
        ArgumentNullException.ThrowIfNull(shake);
        return _roomEffects.OfType<Earthquake>().Any(quake =>
            quake.HasJustBegun && quake.Strength == shake.Strength && quake.Updates == shake.Updates && quake.Way == shake.Way
            && quake.Reach == shake.Reach);
    }

    /// <summary>
    /// Starts the room shaking: so hard, for so long, thrown which way, and what of it is thrown (its tiles, its
    /// backdrops, what its enemies have launched and left). A room with no earthquake of its own is given one.
    /// </summary>
    public void Shake(int strength, int updates, ShakeWay way, ShakeReach reach) => OwnEarthquake().Shake(strength, updates, way, reach);

    /// <summary>
    /// Keeps the room shaking for at least so many updates more without starting its shake over
    /// (<see cref="Earthquake.Sustain"/>). A room with no earthquake of its own is given one.
    /// </summary>
    public void SustainShake(int strength, int atLeast, ShakeWay way, ShakeReach reach) =>
        OwnEarthquake().Sustain(strength, atLeast, way, reach);

    /// <summary>
    /// Changes the look of the room's shake, leaving its run (<see cref="Earthquake.Change"/>): what is running goes
    /// on with it, and a still room keeps it for whatever next runs its shake. A room with no earthquake of its own
    /// is given one.
    /// </summary>
    public void ChangeShake(int strength, ShakeWay way, ShakeReach reach) => OwnEarthquake().Change(strength, way, reach);

    /// <summary>
    /// Runs the room's shake for so many updates with the look it has (<see cref="Earthquake.RunFor"/>); none stills
    /// the room, its look kept. A room with no earthquake of its own is given one.
    /// </summary>
    public void RunShake(int updates) => OwnEarthquake().RunFor(updates);

    /// <summary>
    /// Runs the room's shake with the look it has and no length, until something gives it one
    /// (<see cref="Earthquake.RunOn"/>). A room with no earthquake of its own is given one.
    /// </summary>
    public void RunShakeOn() => OwnEarthquake().RunOn();

    /// <summary>
    /// Takes its length from the room's shake, which goes on from where it is until something gives it one
    /// (<see cref="Earthquake.KeepOn"/>). A room with no earthquake of its own is given one.
    /// </summary>
    public void KeepShakeOn() => OwnEarthquake().KeepOn();

    /// <summary>The room's earthquake, made where it has none.</summary>
    private Earthquake OwnEarthquake()
    {
        Earthquake? quake = _roomEffects.OfType<Earthquake>().FirstOrDefault();
        if (quake is null)
        {
            quake = new Earthquake { Name = "Earthquake", EffectName = "earthquake", StartsActive = false };
            AddChild(quake);
            quake.Setup(this);
            _roomEffects.Add(quake);
        }

        return quake;
    }

    /// <summary>
    /// Shows a change of colours on the room's own pictures, its terrain and its backdrops, at once, in place of
    /// whatever <paramref name="source"/> last asked for there: what something does to the room's colours in its own
    /// turn, or as the room is set up, shown on the update it is done. <see cref="ColourChange.None"/> takes back
    /// what the source asked for.
    /// </summary>
    public void Recolour(string source, ColourChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        change.ShowOn(Terrain, source);
        foreach (Backdrop backdrop in _backdrops)
            change.ShowOn(backdrop, source);
    }

    /// <summary>
    /// Shows or hides the pictures behind the room (its backdrops): a player's scope that sees through the room hides
    /// them while it looks, as the cartridge's X-ray shows what it reveals in place of the room's background. A floor
    /// (<see cref="TurningFloor"/>) is the picture of the room's rock, the cartridge's first layer, which its X-ray keeps,
    /// not its background: it stays (#4688, where Ceres's whole elevator shaft went, floor and all).
    /// </summary>
    public void ShowBackdrops(bool shown)
    {
        foreach (Backdrop backdrop in _backdrops.Where(backdrop => backdrop is not TurningFloor))
            backdrop.Visible = shown;
    }

    /// <summary>
    /// Adds a room-wide condition to the room while it is being played: whatever starts one that the room's scene does
    /// not place. It is the room's from then on, set up at once and stepped with the room's other effects from the
    /// next update that steps them.
    /// </summary>
    public void AddEffect(RoomEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        AddChild(effect);
        effect.Setup(this);
        _roomEffects.Add(effect);
    }

    /// <summary>
    /// Gives the room's terrain up as the room is left, to whoever goes on showing it: a door's passage keeps the
    /// screen of the room left in sight while the next scrolls in. The terrain is taken out of the room and is the
    /// taker's to place and to free. The room is done with after this: it is taken down and freed, and nothing more
    /// is asked of it.
    /// </summary>
    public Terrain ReleaseTerrain()
    {
        Terrain terrain = Terrain;
        RemoveChild(terrain);
        return terrain;
    }

    /// <summary>
    /// Takes the room down as it is left: the player is taken out of it to go on to the next room, and everything else
    /// goes with the room.
    /// </summary>
    public void Teardown()
    {
        // What each place holds as the room is left is there for the next room's first holder of that place.
        Session.PlaceLeftovers = _places.Leftovers();
        if (_player is not null && _player.GetParent() == this)
        {
            _player.OnLeavingRoom(this);
            foreach (Collider collider in EntityNode.CollidersOf(_player))
                Collision.Unregister(collider);
            RemoveChild(_player);
        }

        foreach ((Node2D node, _, _) in _arriving)
            node.Free();
        _arriving.Clear();
    }

    /// <summary>
    /// The enemies that take a turn on the update being played. It is settled once, as the update opens and before
    /// the player's input, from where each enemy stands, whether it is frozen and where the view lies then, as the
    /// cartridge makes its list of them once a frame: an enemy that something moves across the edge of the view's
    /// reach later in the update is not asked again until the next.
    /// </summary>
    private readonly HashSet<Enemy> _takingTurns = [];

    /// <summary>
    /// The objects that take their turn only in view (<see cref="RoomObject.TurnsOnlyInView"/>) and lie within the
    /// window on the update being played, settled with the enemies.
    /// </summary>
    private readonly HashSet<RoomObject> _objectsInView = [];

    /// <summary>Settles which enemies, and which objects that take their turn only in view, take a turn on this update.</summary>
    private void SettleWhoTakesTurns()
    {
        _takingTurns.Clear();
        foreach (Enemy enemy in _enemies)
        {
            if (IsActive(enemy))
                _takingTurns.Add(enemy);
        }

        _objectsInView.Clear();
        foreach (RoomObject roomObject in _objects)
        {
            if (roomObject.TurnsOnlyInView && IsWithinTurnReach(roomObject.Position, roomObject.TurnHalfWidth))
                _objectsInView.Add(roomObject);
        }
    }

    /// <summary>
    /// Whether an enemy takes its turn this update: one that is always active or frozen does, and otherwise one whose
    /// middle lies within the view of play (<see cref="GameSession.PlayView"/>) widened as the game's definition says, and to either side by the enemy's own
    /// half-width besides. The edges count as within.
    /// </summary>
    private bool IsActive(Enemy enemy) => enemy.AlwaysActive || enemy.IsFrozen || IsWithinTurnReach(enemy);

    /// <summary>
    /// Whether an enemy's middle lies within the window in which enemies take their turns: the view widened as the
    /// game's definition says, and to either side by the enemy's own half-width besides. The edges count as within.
    /// </summary>
    internal bool IsWithinTurnReach(Enemy enemy) => IsWithinTurnReach(enemy.Position, enemy.BodyHalfWidth);

    /// <summary>
    /// Whether <paramref name="place"/> lies within the window in which enemies take their turns, widened to either
    /// side by <paramref name="halfWidth"/>. The edges count as within.
    /// </summary>
    private bool IsWithinTurnReach(PixelPosition place, int halfWidth)
    {
        PixelRect view = Session.PlayView;
        GameDefinition game = Session.Definition;
        int across = halfWidth + game.EnemyTurnMarginAcross;
        int x = place.X.Whole, y = place.Y.Whole;
        return x >= view.Left - across && x <= view.Left + view.Width + across &&
            y >= view.Top - game.EnemyTurnMarginAbove && y <= view.Top + view.Height + game.EnemyTurnMarginBelow;
    }

    /// <summary>
    /// Brings in what a way in left to enter later (<see cref="RoomEntry.EnemiesEnterLater"/>): each enters now, in
    /// the order it is placed. With nothing left to enter it does nothing.
    /// </summary>
    public void BringInEnemies()
    {
        foreach (IRoomEntity entity in _enemiesToEnter)
            Join(entity);
        _enemiesToEnter.Clear();
    }

    /// <summary>Makes something part of the room: registers its colliders, lists it, and tells it it has entered.</summary>
    private void Join(IRoomEntity entity)
    {
        switch (entity)
        {
            case Enemy enemy:
                JoinEnemyPass(enemy);
                long rank = _turnRanks[enemy];
                int before = _enemies.FindIndex(other => _turnRanks[other] > rank);
                _enemies.Insert(before < 0 ? _enemies.Count : before, enemy);
                break;
            case Projectile projectile:
                _projectiles.Add(projectile);
                break;
            case Pickup pickup:
                _pickups.Add(pickup);
                break;
            case Effect effect:
                _effects.Add(effect);
                break;
            case Remains remains:
                _remains.Add(remains);
                break;
            case RoomObject roomObject:
                _objects.Add(roomObject);
                if (roomObject.ActsWithEnemies)
                    JoinEnemyPass(roomObject);
                break;
        }

        // The thing enters first, since entering is when it sizes or makes its colliders; then they are registered.
        entity.EnterRoom(this);
        foreach (Collider collider in EntityNode.CollidersOf((Node)entity))
            Collision.Register(collider);
    }

    /// <summary>Puts the player where their way in says.</summary>
    private void PlacePlayer(RoomEntry entry)
    {
        if ((entry.At ?? entry.AtFoundBy?.Invoke(this)) is { } at)
        {
            // Put at a place of their own, the player has still come in by the exit the entry names, if it names one.
            _arrivedAt = entry.EntryPoint.Length > 0 ? GetNodeOrNull(entry.EntryPoint) as RoomExit : null;
            Player.Arrive(at, entry.Velocity, entry.Facing);
            return;
        }

        Node point = GetNodeOrNull(entry.EntryPoint)
            ?? throw new InvalidOperationException($"The room \"{Name}\" has no entry point named \"{entry.EntryPoint}\".");
        _arrivedAt = point as RoomExit;
        PixelPosition place = point switch
        {
            RoomExit exit => exit.ArrivalPoint,
            IRoomEntity entity and Node2D placed => EntityNode.StartingPlace(placed, entity.Position),
            Node2D node => EntityNode.PlaceOf(node),
            _ => throw new InvalidOperationException($"The entry point \"{entry.EntryPoint}\" has no place in the room."),
        };
        Player.Arrive(place, entry.Velocity, entry.Facing);
    }

    /// <summary>Takes everything that left during the update out of the room for good.</summary>
    private void RemoveLeaving()
    {
        foreach (IRoomEntity entity in _leaving)
        {
            var node = (Node)entity;
            foreach (Collider collider in EntityNode.CollidersOf(node))
                Collision.Unregister(collider);
            switch (entity)
            {
                case Enemy enemy:
                    _enemies.Remove(enemy);
                    LeaveEnemyPass(enemy);
                    break;
                case Projectile projectile:
                    _projectiles.Remove(projectile);
                    break;
                case Pickup pickup:
                    _pickups.Remove(pickup);
                    break;
                case Effect effect:
                    _effects.Remove(effect);
                    break;
                case Remains remains:
                    _remains.Remove(remains);
                    break;
                case RoomObject roomObject:
                    _objects.Remove(roomObject);
                    LeaveEnemyPass(roomObject);
                    break;
            }

            RemoveChild(node);
            node.Free();
        }

        _leaving.Clear();
    }

    /// <summary>
    /// Whether the room's map is shown and explored. Something of the room may say it is not for as long as the
    /// room lasts, as a boss whose room hides the map does; the cell the player is in is then not marked explored.
    /// </summary>
    public bool MapShown { get; set; } = true;

    /// <summary>Asks for the sounds of the blocks that have broken since last asked, and records the facts their breaking records.</summary>
    private void TakeWhatBroke()
    {
        foreach ((string sound, Block from) in Terrain.TakeBreakSounds())
            Session.Sounds.Request(sound, channel: "room", from: from);
        foreach (string fact in Terrain.TakeBrokenFacts())
            Session.Progress.Record(fact);
    }

    /// <summary>
    /// Puts up at each exit what the world's layout says stands there (<see cref="WorldLayout.Heads"/>, #4956): its barriers
    /// (<see cref="RoomExit.HeadsOf"/>) are made of that kind, held shut and open by nothing, each there when it was:
    /// a room of two halves has each half's barriers only while the player is in that half. One that was there only as the
    /// player came in by its own exit is there always, beside the doorway, where it is one to be opened and remembered.
    /// </summary>
    private void PutUpHeads()
    {
        foreach (RoomExit exit in GetChildren().OfType<RoomExit>())
        {
            if (!Session.Layout.Heads.TryGetValue(new ExitRef(Scene, exit.Name), out ExitHead? head))
                continue;
            List<Objects.Barrier> barriers = exit.HeadsOf(GetChildren().OfType<Objects.Barrier>(), _terrain!.TileSize);
            foreach (Objects.Barrier barrier in barriers)
            {
                (barrier.DataFile, barrier.RememberedAs, barrier.PlainOnce) = (head.DataFile, head.RememberedAs, head.PlainOnce);
                (barrier.HeldShutBy, barrier.HeldOpenBy, barrier.Remembered) = (null, null, World.Objects.Barrier.RememberedAsWhat.Plain);
                if (head.RememberedAs.Length > 0 && barrier.PresentWhen is { Kind: ConditionKind.EnteredAt } entered && entered.About == exit.Name)
                {
                    barrier.PresentWhen = null;
                    exit.PutBeside(barrier, _terrain.TileSize);
                }
            }
        }
    }

    /// <summary>
    /// Walls up every exit the world's layout leads nowhere that its scene leads somewhere (#4886), as a world laid out
    /// anew leaves a door no room meets: its doorway takes the tile above it (<see cref="Terrain.WallUp"/>), its head,
    /// a barrier whose corner lies within a tile of the doorway across it, is not there, its tiles as large as the
    /// doorway from the barrier's corner empty air (<see cref="Terrain.ClearToAir"/>), and it is no exit of the room.
    /// </summary>
    private void WallUpExitsLeadingNowhere()
    {
        List<RoomExit> walled = [.. GetChildren().OfType<RoomExit>()
            .Where(exit => exit.LeadsToRoom.Length > 0 && Session.Layout.LeadsTo(new ExitRef(Scene, exit.Name)) is null)];
        int size = _terrain!.TileSize;
        foreach (RoomExit exit in walled)
        {
            PixelRect doorway = exit.Area;
            _terrain.WallUp(new Rect2I(doorway.Left / size, doorway.Top / size, doorway.Width / size, doorway.Height / size));
            foreach (Objects.Barrier barrier in GetChildren().OfType<Objects.Barrier>().Where(barrier => exit.StandsAt(barrier, size)).ToList())
            {
                var corner = new Vector2I(Mathf.RoundToInt(((Node2D)barrier).Position.X) / size, Mathf.RoundToInt(((Node2D)barrier).Position.Y) / size);
                _terrain.ClearToAir(new Rect2I(corner, doorway.Width / size, doorway.Height / size));
                RemoveChild(barrier);
                barrier.Free();
            }

            RemoveChild(exit);
            exit.Free();
        }
    }

    /// <summary>
    /// Records the map cell the player is in as explored. Nothing is recorded while the player's place lies outside
    /// the room's blocks: beyond an edge they are in no cell of the room's.
    /// </summary>
    private void MarkExplored()
    {
        // A room on no map as authored is on none however the world is laid out, and may be no room of the world at all,
        // as a cinematic's is: its place is not asked for.
        if (Area.Length == 0 || !MapShown)
            return;
        RoomPlace place = Place;
        int x = Player.Position.X.Whole, y = Player.Position.Y.Whole;
        if (x < 0 || y < 0 || x >= Terrain.WidthInPixels || y >= Terrain.HeightInPixels)
            return;
        Session.Progress.MarkExplored(place.Area, place.MapCell.X + x / MapCellSize.X, place.MapCell.Y + y / MapCellSize.Y);
    }

    /// <summary>
    /// Where in the view the player is kept: how many pixels from its left edge while they face right, and while they
    /// face left. The room's own until something says otherwise for a while (<see cref="KeepPlayerInViewAt"/>).
    /// </summary>
    [Export]
    public Vector2I PlayerInView { get; set; } = new(128, 128);

    /// <summary>
    /// Whether a display taller than the camera's view shows nothing lower than the view itself can reach: for a room
    /// that hides something in the rows of a screen the view rests short of. Elsewhere the display shows them.
    /// </summary>
    [Export]
    public bool HidesBelowViewRest { get; set; }

    /// <summary>
    /// The room's screens, by column and row, whose closing wins over another's on a display wider than the camera's
    /// view: where an open stretch is narrower than the display and it must show a closed screen on one side or the
    /// other, it shows the side without one of these while they are closed (<see cref="ShownView"/>). Not the
    /// cartridge's, whose screen is no wider than its view: Parlor's hidden area at its top left, closed beside its
    /// shaft, over the screens its triggers close only to steer the camera.
    /// </summary>
    [Export]
    public Godot.Collections.Array<Vector2I> PriorityScreens { get; set; } = [];

    /// <summary>How many pixels above the player the view's top makes for while they move up.</summary>
    [Export]
    public int ViewAboveWhileRising { get; set; } = 112;

    /// <summary>How many pixels above the player the view's top makes for while they move any other way.</summary>
    [Export]
    public int ViewAboveOtherwise { get; set; } = 112;

    /// <summary>Whether the view stays where the room holds it and does not follow the player.</summary>
    [Export]
    public bool ViewHeld { get; set; }

    /// <summary>Where the view's top-left corner stands in a room that holds it.</summary>
    [Export]
    public Vector2I ViewHeldAt { get; set; }

    /// <summary>Keeps the player elsewhere in the view until the room is next set up or this is called again: what a boss that fills the view asks for.</summary>
    public void KeepPlayerInViewAt(int facingRight, int facingLeft) => _playerInView = new Vector2I(facingRight, facingLeft);

    /// <summary>Moves the view to follow the player, as far as the room's screens let it, and brings it down to any floor that holds it.</summary>
    private void Follow(bool frozen)
    {
        if (ViewHeld)
        {
            Session.Camera.MoveTo(ViewHeldAt.X, ViewHeldAt.Y);
            return;
        }

        if (Player.State is DyingState)
            return;
        if (Player.ViewFollowsSlowly is { } slowly)
        {
            Session.Camera.TrackSlowly(Player.Position, slowly.Step, slowly.Middle, frozen);
        }
        else
        {
            // The view leads a player on the way up, which a rise gravity has slowed to rest or past it still is
            // until their state turns it into a fall: by their own word for it, not by the sign of their speed.
            var tracking = new ViewTracking(
                Player.ViewFacing == Facing.Right ? _playerInView.X : _playerInView.Y,
                Player.IsRising, ViewAboveWhileRising, ViewAboveOtherwise);
            Session.Camera.Track(_playerAtUpdateStart, Player.Position, tracking, frozen);
        }

        foreach (ViewFloor floor in _viewFloors)
        {
            if (floor.IsHolding)
                Session.Camera.KeepAtOrBelow(floor.LowestTop);
        }
    }

    /// <summary>
    /// The area the room is drawn over, in its own pixels: its terrain, and whatever its turning floors cover as they
    /// are now turned, where a floor reaches past the terrain (the Ceres shaft's is a plane far wider than its
    /// terrain). What lies behind the room and what is laid over it are drawn only within it; its liquid is drawn
    /// across all the display shows (<see cref="LiquidArea"/>).
    /// </summary>
    public Rect2 DrawnArea
    {
        get
        {
            // A floor cut at the room (Ceres Ridley's) adds nothing to it.
            var area = new Rect2(0, 0, Terrain.WidthInPixels, Terrain.HeightInPixels);
            foreach (TurningFloor floor in _backdrops.OfType<TurningFloor>())
            {
                if (floor.Visible && !floor.CutAtRoom && floor.Covers is { } covers)
                    area = area.Merge(covers);
            }

            return area;
        }
    }

    /// <summary>How far across the camera could show of the room from where the player can now get.</summary>
    private ViewReach? _reach;

    /// <summary>Whether the update last played held the room still, so that it is shown with nothing thrown by a shake.</summary>
    private bool _shownStill;

    /// <summary>Whether what the enemies have launched and left was held still on the update last played, and so is not shown.</summary>
    private bool _launchedHidden;

    /// <summary>What was hidden for being held still when the room was last shown, which is shown again once it is not.</summary>
    private readonly HashSet<Node2D> _hiddenLaunched = [];

    /// <summary>
    /// Shows what holds one of the room's places, or hides it while it is held still (<see cref="Stopped.Launched"/>):
    /// what was hidden and is no longer held still, or no longer holds a place, is shown again.
    /// </summary>
    private void ShowLaunched()
    {
        foreach (Node2D shown in _hiddenLaunched)
        {
            if (IsInstanceValid(shown))
                shown.Visible = true;
        }

        _hiddenLaunched.Clear();
        if (!_launchedHidden)
            return;
        foreach (Node2D held in _places.Held().OfType<Node2D>())
        {
            held.Visible = false;
            _hiddenLaunched.Add(held);
        }
    }

    /// <summary>
    /// The area the room's liquid is drawn across, and any look drawn in its place, in the room's own pixels: all the
    /// display shows, past the room's edges too, so that a liquid's level fills the view however wide it is (#4505).
    /// </summary>
    public PixelRect LiquidArea => Session.Shown.RectOf(Session.Camera);

    /// <summary>Puts every node where its exact place says, with the room where the display has it.</summary>
    private void ShowAll()
    {
        // The tiles changed this update are drawn and lit again, all at once (#4582).
        Terrain.ShowChanges();
        Camera camera = Session.Camera;
        ShownView shown = Session.Shown;
        ViewReach reach = _reach ?? throw NotSetUp();
        reach.Update(Player.Position, _playerInView.X, _playerInView.Y, ViewAboveWhileRising, ViewAboveOtherwise);

        // The reach is what a camera following the player could show: a camera moved by a door's passage, or held by
        // the room, is checked against nothing.
        if (!shown.IsHeld && !ViewHeld)
            reach.Check(camera.View);
        shown.Follow(camera, reach);

        // What lies behind the room and what is laid over it are drawn only within the room's area: of the display,
        // only the part the room covers. Its liquid is drawn across the whole display.
        Rect2 area = DrawnArea;
        PixelRect display = shown.RectOf(camera);
        int left = Math.Max(display.Left, Mathf.FloorToInt(area.Position.X)), top = Math.Max(display.Top, Mathf.FloorToInt(area.Position.Y));
        var onDisplay = new PixelRect(left, top,
            Math.Max(0, Math.Min(display.Right, Mathf.CeilToInt(area.End.X)) - left), Math.Max(0, Math.Min(display.Bottom, Mathf.CeilToInt(area.End.Y)) - top));

        // The room is put on screen where the display has it, the camera's view among it. A shake throws about what
        // it reaches of the room: its tiles, its backdrops, what its enemies have launched and left. The player and the
        // enemies themselves are never thrown, but for what is set in its rock (a face block, a door's cap: ISetInRock),
        // thrown with its tiles; and on an update the room is held still nothing is.
        Earthquake? quake = _shownStill ? null : _roomEffects.OfType<Earthquake>().FirstOrDefault(quake => quake.IsActive);
        Vector2I thrown = quake?.Thrown ?? Vector2I.Zero;
        Vector2I corner = shown.CornerOf(camera);
        Position = new Vector2(-corner.X, -corner.Y);
        Terrain.Thrown = quake is { ThrowsTiles: true } ? thrown : Vector2I.Zero;
        // The room's rock shown turned, where light stops turns with it.
        Terrain.TurnLight(ShownTurn is { } turning
            ? new Transform2D((float)turning.Radians, new Vector2(turning.Centre.X.Whole, turning.Centre.Y.Whole)) * new Transform2D(0, new Vector2(-turning.Centre.X.Whole, -turning.Centre.Y.Whole))
            : Transform2D.Identity);
        // What scrolls more slowly than the room scrolls as the display does, not as the camera does: where the
        // display stands still against the room, so does all of it. Where the camera's view is in the display's
        // middle the two are the same.
        var screenAt = new PixelRect(corner.X, corner.Y, camera.Width, camera.Height);
        BackdropWaveEffect? waver = _roomEffects.OfType<BackdropWaveEffect>().FirstOrDefault(effect => effect.IsActive);
        foreach (Backdrop backdrop in _backdrops)
        {
            backdrop.Follow(corner, quake is { ThrowsBackdrops: true } ? thrown : Vector2I.Zero, area);

            // What lies behind the room wavers as the room's effect for that says, row by row of the screen.
            backdrop.ShowWave(waver?.WaveOver(this, corner.Y, Mathf.FloorToInt(backdrop.Position.Y)));
        }
        foreach (OverlayEffect overlay in _roomEffects.OfType<OverlayEffect>())
            overlay.Follow(screenAt, onDisplay, display);
        Liquid?.Follow(display);
        EntityNode.Show(Player, ShownTurn is { } turn ? turn.Turned(Player.Position) : Player.Position);
        foreach (Enemy enemy in _enemies)
        {
            enemy.ShowPosition();
            if (quake is { ThrowsTiles: true } && enemy is ISetInRock)
                ((Node2D)enemy).Position += thrown;
        }
        foreach (Projectile projectile in _projectiles)
        {
            projectile.ShowPosition();
            // What the player launches is shown with them where the room is shown turned.
            if (ShownTurn is { } launchedTurn && ReferenceEquals(projectile.Launcher, Player))
                EntityNode.Show(projectile, launchedTurn.Turned(projectile.Position));
        }
        foreach (Pickup pickup in _pickups)
            pickup.ShowPosition();
        foreach (Effect effect in _effects)
            effect.ShowPosition();
        foreach (Remains remains in _remains)
            remains.ShowPosition();

        // What the enemies have launched and left, each of which holds one of the room's places, is shown thrown by a
        // shake that reaches it; and while it is held still it is not shown at all.
        if (quake is { ThrowsThings: true })
        {
            foreach (Node2D held in _places.Held().OfType<Node2D>())
                held.Position += thrown;
        }

        ShowLaunched();
        foreach (RoomObject roomObject in _objects)
        {
            roomObject.ShowPosition();
            if (quake is { ThrowsTiles: true } && roomObject is ISetInRock)
                ((Node2D)roomObject).Position += thrown;
            if (ShownTurn is { } turned && turned.Turns(roomObject))
                EntityNode.Show(roomObject, turned.Turned(roomObject.Position));
        }
    }

    /// <summary>The error for using a room before it is set up.</summary>
    private InvalidOperationException NotSetUp() => new($"The room \"{Name}\" has not been set up.");
}
