using Engine.Actors.Components;
using Engine.Content;
using Engine.Core;
using Engine.Shared;
using Engine.Ui;
using Engine.World;
using Game.Data;
using Game.Menus;
using Godot;

namespace Game.Cinematics;

/// <summary>
/// The ending. The gunship climbs out through Zebes's clouds; the planet cracks, glows and blows apart; the gunship
/// flies out of the blast and away, and the mission's result and clear time are typed over it. The credits roll.
/// Then, among shooting stars, Samus is seen waiting, shows herself as the clear time has earned, leaps and fires at
/// the screen; her emblem comes together, the share of items found is typed, and she signs off.
/// Shoot or start held through the credits skips them, as the opening's hold skips it (#4618), to the waiting that
/// follows them; start on the last screen leaves for the title, the game's save made at her ship, its game completed
/// (#4619). Neither is the cartridge's.
/// </summary>
/// <remarks>
/// It is written across three files: this one is its order of events, its floor and the things it shows; the others
/// are the credits and waiting, and Samus's reward and sign-off. Its data names the timelines of what it shows, its
/// pictures, and the names of its words.
/// </remarks>
public partial class Ending : Cinematic
{
    /// <summary>The data file of what it shows.</summary>
    public string DataFile { get; set; } = "cinematics/ending.json";

    /// <summary>The hours of play the game was cleared in.</summary>
    public int ClearHours { get; set; }

    /// <summary>The minutes of play past those hours.</summary>
    public int ClearMinutes { get; set; }

    /// <summary>
    /// The time the clear time shows in place of the hours and minutes of play, to the second (ACCURATE TIME, #3035);
    /// none to show those. The reward still goes by the hours of play.
    /// </summary>
    public TimeSpan? ShownTime { get; set; }

    /// <summary>How many of the hundred things to find were found.</summary>
    public int ItemsFound { get; set; }

    /// <summary>Whether the animals were let out during the escape.</summary>
    public bool AnimalsEscaped { get; set; }

    private enum Phase
    {
        Setup,
        WaitingForEscapeMusic,
        FadingInSideClouds,
        SideClouds,
        FadingOutSideClouds,
        FadingInTopAndBottomClouds,
        TopAndBottomClouds,
        FadingOutTopAndBottomClouds,
        FadingInExplosion,
        ExplosionCrossfade,
        ExplosionHold,
        ExplosionAnimation,
        WaitingForCreditsMusic,
        WaitingForCreditsMusicToCome,
        PlanetEscapeFast,
        PlanetEscapeSlow,
        PlanetEscapeAccelerating,
        CompletionText,
        FadingOutToCredits,
        Credits,
        PostCreditsBlank,
        PostCreditsFadeIn,
        ShootingStars,
        WaitingBackdrop,
        WaitingSamus,
        RewardReveal,
        Gesture,
        Jump,
        Shot,
        WhiteFlash,
        Logo,
        ItemPercentage,
        ItemPercentageDrop,
        FinalMessage,
    }

    private enum Motion
    {
        Still,
        SideCloudFromRight,
        SideCloudFromLeft,
        CloudDown,
        CloudUp,
        ExplosionLayer,
        FlyawayStars,
        FinaleExit,
        AnimalPod,
    }

    /// <summary>One thing the ending shows, with the way it moves.</summary>
    private sealed class Actor(string role, CinematicSprite sprite, Motion motion)
    {
        public string Role => role;
        public CinematicSprite Sprite => sprite;
        public Motion Motion => motion;
        public bool Released { get; set; }
        public bool Moving { get; set; }
        public Pixels Speed { get; set; }

        /// <summary>
        /// The colours it is loaded with, kept under their source, for a thing pictured in its sheet's own colours: shown
        /// once it shows its first picture, then left to whatever changes its colours after.
        /// </summary>
        public (ColourChange Colours, string Source)? LoadedColours { get; set; }

        /// <summary>A colour effect it plays on itself, a step each update it plays, for as long as it is there; none until given one.</summary>
        public ColourSteps? Colours { get; set; }
    }

    /// <summary>How many updates the set-up waits out before the update that sets the clouds up.</summary>
    private const int SetupWaits = 9;

    /// <summary>How many turns of the music's queue each of its pieces of music waits once at its front.</summary>
    private const int MusicWait = 14;

    /// <summary>How many updates a quick fade of the whole screen takes, and how many steps it goes in.</summary>
    private const int FadeUpdates = 30, FadeLevels = 15;

    /// <summary>How many steps a wash of white over the whole screen clears in: the cartridge's thirty-one levels of added white.</summary>
    private const int WashLevels = 31;

    /// <summary>The points of the floor that stay put as it turns: among the clouds and over the planet, and behind the gunship.</summary>
    private static readonly Vector2 AtmosphereCentre = new(128, 128), GunshipCentre = new(56, 24);

    /// <summary>How the gunship is shaken from side to side as it leaves fast, and then slowly.</summary>
    private static readonly double[] FastShake = [0.5, 0.5, 0.5, 0.5, -0.5, -0.5, 0.5, 0.5, 0.5, 0.5, -0.5, -0.5, 0.5, 0.5, -0.5, -0.5];
    private static readonly double[] SlowShake = [1, 1, 1, -1, -1, 1, 1, -1];

    private readonly List<Actor> _actors = [];
    private EndingData? _data;
    private TimelineSet _timelines = TimelineSet.None;
    private Phase _phase;
    private int _wait;
    private int _setupWaited;
    private ClosingSoundWork _closing = ClosingSoundWork.Usual;
    private int _frame;

    private ScreenFade? _fade;
    private ScreenFade? _white;

    /// <summary>The circle that fills as shoot or start is held to skip the credits.</summary>
    private HoldToSkip? _skip;

    private CanvasLayer? _picture;
    private ColorRect? _backdrop;
    private TurningFloor? _floor;
    private Node2D? _sprites;

    /// <summary>
    /// The things put up that are drawn in front of the floor wherever it shows, as the cartridge's highest-priority sprites
    /// are drawn over its mode 7 picture: the clear time's figures in front of the departing gunship.
    /// </summary>
    private Node2D? _spritesOverFloor;

    /// <summary>Where the things put up are drawn among the picture's parts, over the floor and the blast's picture, unless a floor is in front of them.</summary>
    private int _spritesPlace;
    private ActorVisual? _explosionPicture;
    private ActorVisual? _explosionGlow;
    private readonly Dictionary<string, PixelText> _resultTexts = [];
    private PixelText? _clearTime;

    private double _floorX, _floorY;
    private int _floorSize = 256;
    private int _floorAngle;
    private Vector2 _floorCentre = AtmosphereCentre;
    private int _crossfade;
    private int _shake;
    private bool _slowShake;
    private double _planetSpeed;
    private int _whiteHold;
    private string _typing = "";
    private int _typed;
    private int _typeWait;
    private int _digitsShown;

    /// <summary>The steps of white the wash over the screen has left, how many updates each takes, and how many until the next.</summary>
    private int _washLeft, _washPace, _washWait;

    /// <inheritdoc/>
    public override bool GivesMusicItsTurn => !WaitsOutDisplayFrame;

    /// <inheritdoc/>
    public override ClosingSoundWork SoundWorkAtClose => _closing;

    /// <summary>
    /// Whether the update finishes a wait of the set-up for a frame of the display, as every update of the old set-up
    /// after its first does, the one that sets the clouds up included: such an update gives the music and the sounds no turn.
    /// </summary>
    private bool WaitsOutDisplayFrame => _phase == Phase.Setup && _setupWaited > 0;

    /// <inheritdoc/>
    protected override void Enter()
    {
        _data = new EndingData();
        Session.Content.ReadData(DataFile, _data.Deserialize);
        EndingData read = _data;
        _timelines = ContentLibrary.Made(DataFile, () => TimelineSet.From(DataFile, read.Timelines));
        _picture = new ScreenLayer { Name = "Picture", Layer = 1 };
        AddChild(_picture);
        _backdrop = new ScreenCover { Name = "Backdrop", Color = Colors.Black };
        _picture.AddChild(_backdrop);
        _floor = new TurningFloor { Name = "Floor", Visible = false };
        _picture.AddChild(_floor);
        _explosionPicture = new ActorVisual { Name = "Explosion", Visible = false };
        _picture.AddChild(_explosionPicture);
        _explosionPicture.Bind(Session.Content);
        _sprites = new Node2D { Name = "Sprites" };
        _picture.AddChild(_sprites);
        _spritesPlace = _sprites.GetIndex();
        _spritesOverFloor = new Node2D { Name = "SpritesOverFloor" };
        _picture.AddChild(_spritesOverFloor);
        _explosionGlow = new ActorVisual
        {
            Name = "Glow", Visible = false, Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
        };
        // The blast's glow is drawn with its picture, added over it, and over all beneath it where the blast shows it so.
        _explosionPicture.AddChild(_explosionGlow);
        _explosionGlow.Bind(Session.Content);
        foreach ((string words, PlacedFontData line) in _data.ResultTexts)
        {
            var text = new PixelText
            {
                Name = words, Font = PixelFont.Read(Session.Content, line.Font), Position = new Vector2(line.X, line.Y),
                Text = Session.Text.Get(words), VisibleCharacters = 0, Visible = false,
            };
            _picture.AddChild(text);
            _resultTexts[words] = text;
        }

        PlacedFontData figures = _data.ClearTimeFigures;
        _clearTime = new PixelText
        {
            Name = "ClearTime", Font = PixelFont.Read(Session.Content, figures.Font), Position = new Vector2(figures.X, figures.Y),
            VisibleCharacters = 0, Visible = false,
        };
        _picture.AddChild(_clearTime);
        _white = new ScreenFade { Name = "White", Layer = 3, Colour = Colors.White };
        AddChild(_white);
        _fade = new ScreenFade { Name = "Fade", Layer = 5, Levels = FadeLevels };
        AddChild(_fade);
        _fade.FadeOut(1);
        _fade.Step();

        // The hold to skip's circle lies over everything, the fade's black included.
        var skipLayer = new ScreenLayer { Name = "Skip", Layer = 6 };
        AddChild(skipLayer);
        _skip = new HoldToSkip { Name = "HoldToSkip", Visible = false };
        skipLayer.AddChild(_skip);
        (_phase, _setupWaited) = (Phase.Setup, 0);
    }

    /// <inheritdoc/>
    protected override bool Play(int elapsed)
    {
        // Every update of the old credits draws a random number first, but for one that finishes a wait for a frame of
        // the display.
        if (!WaitsOutDisplayFrame)
            Session.OpenUpdate();

        // Start on the last screen leaves for the title, the game saved at her ship (#4619).
        if (_phase == Phase.FinalMessage && Input.WasPressed(Engine.Input.GameAction.Pause))
        {
            SaveAtShip();
            return true;
        }

        _closing = WaitsOutDisplayFrame ? ClosingSoundWork.None : ClosingSoundWork.Usual;
        if (_phase == Phase.Setup)
        {
            // The old set-up waits out nine updates and sets the clouds up on the tenth.
            if (_setupWaited < SetupWaits)
            {
                _setupWaited++;
                return false;
            }

            // The update that sets the clouds up goes on, as the old ending's does, and counts as one of its updates.
            SetUpSideClouds();
            Session.Sounds.RequestMusic("");
            Compatibility.CartridgeSounds.Of(Session).AskMusicSet("zebes_explosion");
            Session.Sounds.RequestMusic(Music.ZebesExplosion, MusicWait);
            _phase = Phase.WaitingForEscapeMusic;
        }
        else if (_phase < Phase.Credits)
            StepEscape();
        else if (_phase < Phase.Gesture)
            StepCreditsAndWaiting();
        else
            StepReward();
        if (_phase >= Phase.PostCreditsBlank)
            StepShootingStars();
        _frame++;
        ShowFloor();
        return false;
    }

    /// <inheritdoc/>
    protected override GameMode Next() => new TitleMode();

    /// <summary>
    /// Makes the game's save as though she had saved in her gunship and the game were completed (#4619): its last save,
    /// from before Mother Brain was beaten, so she can be fought again from it, resumed in the gunship, everything she
    /// carries refilled as the gunship refills it, that it was saved there remembered as a save there remembers it, and
    /// the game's completion recorded.
    /// </summary>
    private void SaveAtShip()
    {
        SaveData saved = Session.Saves.Read(Session.Slot);
        saved.Room = Gunship.Room;
        saved.EntryPoint = Gunship.EntryPoint;
        foreach ((string amount, int most) in saved.Capacities)
            saved.Amounts[amount] = most;
        saved.Facts = [.. saved.Facts.Union([SaveData.SavedAtFact(Gunship.EntryPoint), StoryEvents.GameCompleted]).Order(StringComparer.Ordinal)];
        Session.Saves.Write(Session.Slot, saved);
    }

    /// <summary>Whether shoot or start is held to skip: never under TAS SYNC, where the ending plays through as on the cartridge.</summary>
    private bool HoldsToSkip() =>
        !Settings.PlayerSettings.TasSync.In(Session.Settings)
        && (Input.IsHeld(Engine.Input.GameAction.Attack) || Input.IsHeld(Engine.Input.GameAction.Pause));

    /// <summary>
    /// Puts up something the data has a timeline for, at a place, with the way it moves: behind every other thing put up,
    /// as the old game's later actors are drawn behind its earlier ones (#4296), the planet in front of its lava, its glow
    /// and the stars. Over the floor (<paramref name="overFloor"/>) it is drawn in front of the floor even where the others
    /// pass behind it.
    /// </summary>
    private Actor Spawn(string role, string timeline, int x, int y, Motion motion, SidesBeyond shownBeyond = SidesBeyond.None,
        bool turnsOverBeyond = false, bool overFloor = false)
    {
        CinematicSprite sprite = CinematicSprite.Of(Session.Content, _timelines.Get(timeline), PixelPosition.FromWhole(x, y));
        sprite.Name = role;
        sprite.ShownBeyond = shownBeyond;
        sprite.TurnsOverBeyond = turnsOverBeyond;
        Node2D sprites = (overFloor ? _spritesOverFloor : _sprites) ?? throw NotEntered();
        int[] beside = _actors.Where(actor => actor.Sprite.GetParent() == sprites).Select(actor => actor.Sprite.GetIndex()).ToArray();
        int? behindAll = beside.Length > 0 ? beside.Min() : null;
        sprites.AddChild(sprite);
        if (behindAll is int place)
            sprites.MoveChild(sprite, place);
        var actor = new Actor(role, sprite, motion);
        _actors.Add(actor);
        return actor;
    }

    private void ClearActors()
    {
        foreach (Actor actor in _actors)
            actor.Sprite.QueueFree();
        _actors.Clear();
    }

    /// <summary>
    /// Moves and plays everything on show in order, acting on the cues its timelines give. Something a cue puts up
    /// after the one playing plays later in the same update; something put in ahead of it waits for the next.
    /// </summary>
    private void StepActors()
    {
        for (int place = 0; place < _actors.Count; place++)
        {
            Actor actor = _actors[place];
            bool stays = Move(actor);
            if (stays)
            {
                foreach (string cue in actor.Sprite.Step())
                    OnCue(cue);
                if (actor.LoadedColours is { } loaded && loaded.Colours.On(actor.Sprite).Count > 0)
                {
                    loaded.Colours.ShowOn(actor.Sprite, loaded.Source);
                    actor.LoadedColours = null;
                }

                actor.Colours?.Step();

                stays = !actor.Sprite.IsOver;
            }

            place = _actors.IndexOf(actor);
            if (place < 0)
                throw new InvalidOperationException($"The ending's {actor.Role} was taken off the stage by its own update.");
            if (stays)
                continue;
            _actors.RemoveAt(place--);
            actor.Sprite.QueueFree();
        }
    }

    /// <summary>Moves one thing by its way of moving, and returns whether it is still there.</summary>
    private bool Move(Actor actor)
    {
        CinematicSprite sprite = actor.Sprite;
        switch (actor.Motion)
        {
            case Motion.Still:
                return true;

            case Motion.SideCloudFromRight:
            case Motion.SideCloudFromLeft:
                // The clouds at the sides hang until the view has drawn back far enough, then slide past.
                if (!actor.Released)
                {
                    actor.Released = _floorSize >= 96;
                    return true;
                }

                sprite.Place += actor.Motion == Motion.SideCloudFromRight ? PixelOffset.FromWhole(-1, -2) : PixelOffset.FromWhole(1, 2);
                return true;

            case Motion.CloudDown:
            case Motion.CloudUp:
                if (!actor.Released)
                {
                    actor.Released = _floorSize < 176;
                    return true;
                }

                sprite.Place += PixelOffset.FromWhole(0, actor.Motion == Motion.CloudDown ? 1 : -1);
                return true;

            case Motion.ExplosionLayer:
                // What lies over the planet goes when the planet does.
                return _actors.Any(other => other.Role == "exploding_planet");

            case Motion.FlyawayStars:
                if (_phase == Phase.CompletionText)
                    return false;
                if (actor.Released && !actor.Moving && _phase == Phase.PlanetEscapeFast)
                    (actor.Moving, actor.Speed) = (true, Pixels.FromNumber(0.25));
                else if (actor.Moving)
                {
                    actor.Speed -= Pixels.FromNumber(1.0 / 2048);
                    sprite.Place = new PixelPosition(sprite.Place.X + actor.Speed, sprite.Place.Y);
                }

                return true;

            case Motion.FinaleExit:
                return _phase != Phase.CompletionText;

            case Motion.AnimalPod:
                sprite.Place = new PixelPosition(sprite.Place.X + Pixels.FromWhole(1), sprite.Place.Y + Pixels.FromNumber(1.0 / 512));
                return sprite.Place.X.Whole < 272;

            default:
                throw new InvalidOperationException($"The ending has no way of moving named {actor.Motion}.");
        }
    }

    /// <summary>
    /// Shows the floor's picture for a shot, level and at its own size until it is set otherwise, repeated beyond its
    /// edges or with nothing beyond them as <paramref name="repeats"/> says, and its colour added again over itself and
    /// all in front of it where <paramref name="addsOverFront"/> says, as the old game's escape through the clouds has it.
    /// The things put up are drawn in front of the floor, or behind it where <paramref name="inFrontOfThings"/> says, as the
    /// old game's flight away draws its actors behind the gunship.
    /// </summary>
    private void ShowFloorPicture(string file, Vector2 centre, bool repeats, bool addsOverFront = false, bool inFrontOfThings = false)
    {
        TurningFloor floor = _floor ?? throw NotEntered();
        Node2D sprites = _sprites ?? throw NotEntered();
        CanvasLayer picture = _picture ?? throw NotEntered();
        if (!inFrontOfThings)
            picture.MoveChild(sprites, _spritesPlace);
        else if (sprites.GetIndex() > floor.GetIndex())
            picture.MoveChild(sprites, floor.GetIndex());
        TakeBackFloorColours();
        floor.Picture = file;
        floor.Repeats = repeats;
        floor.AddsOverFront = addsOverFront;
        floor.Setup(Session.Content, new Vector2I(256, 224));
        floor.Visible = true;
        _floorCentre = centre;
    }

    /// <summary>Shows the floor as the view now has it. At its very nearest one point of it fills the screen.</summary>
    private void ShowFloor()
    {
        TurningFloor floor = _floor ?? throw NotEntered();
        if (!floor.Visible)
            return;
        floor.Turn(
            _floorAngle * Math.Tau / 256, Math.Max(_floorSize, 1) / 256.0, _floorCentre,
            new Vector2((float)Math.Floor(_floorX), (float)Math.Floor(_floorY)));
    }

    private void SetFloor(double x, double y, int size, int angle)
    {
        // Setting the floor's place keeps the part of a pixel it had across.
        _floorX = x + (_floorX - Math.Floor(_floorX));
        (_floorY, _floorSize, _floorAngle) = (y, size, angle);
    }

    /// <summary>Washes the screen fully white; it clears a step on the first update it is stepped and every <paramref name="pace"/> updates after.</summary>
    private void BeginWhiteWash(int pace)
    {
        (_washLeft, _washPace, _washWait) = (WashLevels, pace, 1);
        (_white ?? throw NotEntered()).Cover(WashLevels, WashLevels);
    }

    /// <summary>Plays one update of the wash of white, which stays clear once it has cleared.</summary>
    private void StepWhiteWash()
    {
        if (_washLeft == 0 || --_washWait > 0)
            return;
        (_washLeft, _washWait) = (_washLeft - 1, _washPace);
        (_white ?? throw NotEntered()).Cover(_washLeft, WashLevels);
    }

    private ScreenFade Fade() => _fade ?? throw NotEntered();

    private EndingData Data() => _data ?? throw NotEntered();

    private static InvalidOperationException NotEntered() => new("The ending has not begun.");

    /// <summary>
    /// How many of the hundred things to find an inventory holds: each tank and expansion, and each piece of
    /// equipment and beam that is found rather than given.
    /// </summary>
    public static int CountItems(Engine.Actors.Inventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        int count = inventory.Capacity(Amounts.Energy) / 100 + inventory.Capacity(Amounts.ReserveEnergy) / 100
            + inventory.Capacity(Amounts.Missiles) / 5 + inventory.Capacity(Amounts.SuperMissiles) / 5 + inventory.Capacity(Amounts.PowerBombs) / 5;
        string[] found =
        [
            Equipment.VariaSuit, Equipment.SpringBall, Equipment.MorphBall, Equipment.ScrewAttack, Equipment.GravitySuit,
            Equipment.HiJumpBoots, Equipment.SpaceJump, Equipment.Bombs, Equipment.SpeedBooster, Equipment.GrappleBeam,
            Equipment.XrayScope, Equipment.WaveBeam, Equipment.IceBeam, Equipment.Spazer, Equipment.PlasmaBeam, Equipment.ChargeBeam,
        ];
        count += found.Count(inventory.Owns);
        return Math.Clamp(count, 0, 100);
    }
}
