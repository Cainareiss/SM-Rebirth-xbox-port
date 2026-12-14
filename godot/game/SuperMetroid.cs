using Engine.Core;
using Engine.Shared;
using Game.Cinematics;
using Game.Compatibility;
using Godot;

namespace Game;

/// <summary>
/// Super Metroid, as the engine sees it: the one thing the engine is pointed at. It names this game's actions and their
/// buttons; the player's scene and everything else that is a setting is in its resource, <c>game_definition.tres</c>.
/// </summary>
[GlobalClass]
public partial class SuperMetroid : GameDefinition
{
    /// <summary>The definition, with this game's actions.</summary>
    public SuperMetroid() => Actions = [.. Data.Actions.All.Select(action => action.Name)];

    /// <summary>
    /// The game as <typeparamref name="T"/> runs it, everything <paramref name="game"/> was given kept: the game hosted
    /// another way, by what plays a recording through it or renders it, or a check that begins it its own way.
    /// </summary>
    public static T Hosting<T>(GameDefinition game) where T : SuperMetroid, new()
    {
        ArgumentNullException.ThrowIfNull(game);
        var hosted = new T();
        foreach (Godot.Collections.Dictionary property in game.GetPropertyList())
        {
            var usage = (PropertyUsageFlags)property["usage"].AsInt64();
            if (!usage.HasFlag(PropertyUsageFlags.ScriptVariable) || !usage.HasFlag(PropertyUsageFlags.Storage))
                continue;
            StringName name = property["name"].AsStringName();
            hosted.Set(name, game.Get(name));
        }

        return hosted;
    }

    /// <inheritdoc/>
    public override Dictionary<string, List<string>> StandardBindings => Data.Actions.StandardBindings;

    /// <summary>The seven actions of play are on the cartridge's own controller's buttons, as a new file has them.</summary>
    public override IReadOnlyDictionary<string, string> StandardControls => Data.Actions.StandardControls;

#if GODOT_ANDROID
    /// <summary>On a handheld the game makes its own assets, from the ROM the player chooses.</summary>
    public override Engine.Content.AssetsMaker AssetsMaker => new RomAssets();
#else
    /// <summary>On a computer the program shipped beside the game makes its assets, from the ROM the player chooses.</summary>
    public override Engine.Content.AssetsMaker AssetsMaker => new ExtractorProgramAssets();
#endif

    /// <summary>The game starts on its title screen.</summary>
    public override GameMode CreateFirstMode() => new Menus.TitleMode();

    /// <summary>Pausing brings up the map and equipment screens.</summary>
    /// <remarks>The player's pause asked for by the HUD's energy opens on the equipment page (#4627).</remarks>
    public override GameMode CreatePauseMode(PlayingMode playing, PauseAsker askedBy) =>
        new PauseScreen(playing, askedBy, onEquipment: askedBy == PauseAsker.Player && playing.UpdateInput.WasPressed(Game.Data.Actions.PauseOnEquipment));

    /// <summary>
    /// The pause is not asked for while a power bomb's blast is under way, as on the cartridge. On Ceres the cartridge
    /// gives no pause; the game gives one there too, but where play is held to the cartridge's (TAS SYNC, #4459).
    /// </summary>
    public override bool PauseMayBeAsked(GameSession session, Engine.World.Room room) =>
        (room.Place.Area != Data.Areas.Ceres || !Settings.CartridgePlay.Holds(session)) && !Compatibility.CartridgeSounds.Of(session).PowerBombExploding;

    /// <summary>
    /// A new game begins with its page of difficulties and then the opening; under TAS SYNC with the opening alone, on
    /// Normal, as on the cartridge (#3038).
    /// </summary>
    public override GameMode CreateModeForNewGame(GameSession session) =>
        Settings.CartridgePlay.Holds(session) ? new Intro(new Dictionary<string, string>(session.GameLayer)) : new Menus.DifficultyMode();

    /// <summary>The game's words are in the language set (<see cref="Settings.PlayerSettings.Language"/>).</summary>
    public override string Language(GameSession session) => Settings.PlayerSettings.Language.In(session.Settings);

    /// <summary>
    /// A language's words are laid out on the cartridge's screens as those of the cartridge's language it is built on
    /// (<see cref="Settings.LanguageSetting.CartridgeLanguageOf(GameText)"/>), English's or Japanese's.
    /// </summary>
    public override string LayoutLanguage(GameText words) => Settings.LanguageSetting.CartridgeLanguageOf(words);

    /// <summary>Play goes by the display unless it is held to the cartridge's (TAS SYNC, a demo, the opening).</summary>
    public override bool PlaysByDisplay(GameSession session) => !Settings.CartridgePlay.Holds(session);

    /// <summary>
    /// The music and the sound effects play as loud as the player's settings have them; a piece of music heard as a
    /// sound effect (<see cref="Data.Music.HeardAsSounds"/>) plays as loud as the sound effects.
    /// </summary>
    public override (float Music, float Sounds) Volumes(GameSession session)
    {
        float sounds = Settings.PlayerSettings.SoundVolume.Share(session.Settings);
        return (Data.Music.HeardAsSounds.Contains(session.Sounds.Music) ? sounds : Settings.PlayerSettings.MusicVolume.Share(session.Settings), sounds);
    }

    /// <summary>The rumbles asked for are felt as the player's HAPTICS has it (<see cref="Settings.PlayerSettings.Haptics"/>).</summary>
    public override bool FeelsRumbles(GameSession session) => Settings.PlayerSettings.Haptics.In(session.Settings);

    /// <summary>Sounds are heard from where their makers stand as the player's STEREO has it (<see cref="Settings.PlayerSettings.Stereo"/>).</summary>
    public override bool PlacesSounds(GameSession session) => Settings.PlayerSettings.Stereo.In(session.Settings);

    /// <summary>
    /// A mod's file is only look or sound (#4860) where it is a picture, a sound or a piece of music (the game's Ogg, or a
    /// player's MSU-1 or WAV track), a sound's list of layers, a language's words, a RetroArch filter's file, Samus's
    /// colours, which a sprite set gives, or the list of the pictures' names. Every other data file may change play.
    /// </summary>
    public override bool IsLookOrSound(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string[] endings = [".png", ".ogg", Engine.Content.Msu1Track.Ending, Engine.Content.ContentLibrary.WavEnding, Engine.Content.ContentLibrary.SoundLayersEnding];
        return endings.Any(ending => path.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
            || path.StartsWith(LanguagesFolder + "/", StringComparison.Ordinal)
            || path.StartsWith(Filters.FilterPresets.Folder + "/", StringComparison.Ordinal)
            || path == Sprites.SamusSpriteImport.ColoursFile
            // The pictures' names, which say which stored picture shows each and at what size (#4860).
            || path == Engine.Content.PictureNames.File;
    }

    /// <summary>Play is held to the game's own while it is held to the cartridge's (<see cref="Settings.CartridgePlay"/>): TAS SYNC, or a recording played.</summary>
    public override bool HoldsPlayToItsOwn(GameSession session) => Settings.CartridgePlay.Holds(session);

    /// <summary>
    /// The window is as the player's ASPECT RATIO, RESOLUTION and FULL SCREEN have it (#4446); filling the screen, it is
    /// as large as the screen it is on, in the shape ASPECT RATIO names (<see cref="Settings.PlayerSettings.FullScreenSize"/>).
    /// </summary>
    public override (Vector2I Size, bool FullScreen) DisplayWindow(GameSession session)
    {
        bool full = Settings.PlayerSettings.FullScreen.In(session.Settings);
        return (full ? Settings.PlayerSettings.FullScreenSize(session.Settings, DisplayServer.ScreenGetSize(DisplayServer.WindowGetCurrentScreen()))
            : Settings.PlayerSettings.WindowSize(session.Settings), full);
    }

    /// <summary>F11 and Alt+Enter turn the player's FULL SCREEN over, as the options menu does, and keep it.</summary>
    public override void SwitchFullScreen(GameSession session)
    {
        Settings.PlayerSettings.FullScreen.Set(session.Options.Settings, !Settings.PlayerSettings.FullScreen.In(session.Settings));
        session.Options.Save();
    }

    /// <summary>The game is drawn with the player's RENDERER, or the computer's own for AUTO.</summary>
    public override Renderer? ChosenRenderer(LayeredSettings settings) => Settings.PlayerSettings.ChosenRenderer(settings);

    /// <summary>A diagnostic run plays every set of the title's demos, straight through, and no title (<see cref="DiagnosticGame"/>).</summary>
    public override GameDefinition CreateDiagnosticGame() => Hosting<DiagnosticGame>(this);

    /// <summary>A diagnostic run is over once the last of the title's demos has played out.</summary>
    public override bool HasDiagnosed(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Service<Menus.DemoSchedule>().HasShownAll;
    }

    /// <summary>The picture is shown through the RetroArch preset the player's settings name, if any (#4288).</summary>
    public override PictureFilter? FiltersPicture(GameSession session) => session.Service<Settings.ShownSettings>().Filter(session);

    /// <summary>A RetroArch preset whose filter was drawing the picture is not drawn on this device again (#4934).</summary>
    public override void ContextLost(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.Service<Settings.ShownSettings>().ContextLost();
    }

    /// <summary>An item is announced as its type has it, or as NO ITEM FANFARE has it where that is allowed.</summary>
    public override Engine.World.Objects.ItemAnnouncement AnnouncesItem(GameSession session, Engine.World.Objects.ItemType type) =>
        Settings.NoItemFanfare.Announces(session, type);

    /// <summary>
    /// Play goes by the input as the control style reads it (<see cref="Settings.ControlStyle"/>), with the way away from
    /// a wall held in it for as long as the touch controls' wall jump holds it for her (<see cref="Samus.HeldAwayIn"/>).
    /// </summary>
    public override Engine.Input.GameInput InputOfPlay(GameSession session, Engine.Input.GameInput input) =>
        ((Samus)session.Player).HeldAwayIn(Game.Settings.ControlStyle.Interprets(session, input));

    /// <summary>A message box cuts off the sounds playing as it opens, as on the cartridge, but under NO ITEM FANFARE.</summary>
    public override bool MessagesCutSoundsOff(GameSession session) => Settings.NoItemFanfare.MessagesCutSoundsOff(session);

    /// <summary>The item messages are written out, the manual's description of each item under its name (<see cref="Menus.ItemMessages"/>).</summary>
    public override Engine.Ui.WrittenMessage? WritesMessage(GameSession session, string message, Engine.Ui.MessageLettering lettering) =>
        Menus.ItemMessages.Write(session, message, lettering);

    /// <summary>Samus's death is played by its own mode, and the game over screen comes after it.</summary>
    public override GameMode CreateDeathMode(PlayingMode playing) => new DeathMode(playing);

    /// <summary>
    /// This game adds the escape countdown, the random number the cartridge drew every frame, which of the title's
    /// demos is due, the elevator's journey, what was held on the pause screen from one pause to the next, the
    /// count of steps the cartridge's gradual fades share, the count Ceres's falling ceiling goes by, the pace of a
    /// stride the cartridge never wrote, the explored maps the cartridge keeps for its scroll checks, and the tester's
    /// assists, and the looks shown as the player's settings have them.
    /// </summary>
    public override IReadOnlyList<ISessionService> CreateServices() =>
    [
        new Escape(),
        new Compatibility.FrameRandom(_random ?? throw new InvalidOperationException("The session's services were asked for before its random numbers.")),
        CreateDemoSchedule(),
        new Menus.ReleaseCheck(),
        new ElevatorJourney(),
        new SpacetimeTravel(),
        new PauseHeldButtons(),
        new Compatibility.EscapeAndDrainCount(),
        new Compatibility.SharedFadeCount(),
        new Rooms.Ceres.CeresDebrisCount(),
        new Compatibility.LeftoverStridePace(),
        new Compatibility.KeptExploredMaps(),
        CreateAssists(),
        new Settings.ShownSettings(Filters.UndrawablePresets.OfPlayer()),
    ];

    /// <summary>Makes the schedule of the title's demos for a session: the title's own, a set each time it is left alone.</summary>
    protected virtual Menus.DemoSchedule CreateDemoSchedule() => new();

    /// <summary>Makes the tester's assists for a session: with the settings the tester last kept.</summary>
    protected virtual Assists.TesterAssists CreateAssists() => new();

    /// <summary>The sequence of random numbers made for the session, which the service that draws each update's number also stirs.</summary>
    private Compatibility.CartridgeRandom? _random;

    /// <summary>This game's outcomes follow the cartridge's own sequence of random numbers.</summary>
    public override IRandomSequence CreateRandomSequence() => _random = new Compatibility.CartridgeRandom();

    /// <summary>An enemy stays frozen only while the ice beam is switched on: switched off, it thaws on its next turn.</summary>
    public override bool StatusLasts(GameSession session, string status) =>
        status != Engine.Actors.Enemy.Frozen || session.Player.Inventory.IsOn(Data.Equipment.IceBeam);

    /// <summary>Sounds and music wait their turn as the cartridge's do, the sound program answering by its own clock.</summary>
    public override ISoundFlow CreateSoundFlow(Engine.Content.ContentLibrary content) =>
        new CartridgeSounds(content, new SoundProgramClock(CartridgeSounds.Libraries), MusicLoadedAtOnce.Instance);

    /// <summary>
    /// Every way out of this game's rooms is a door, an elevator's and a fall through sand among them, and is passed
    /// through as the cartridge passes Samus through it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The way out is not a door.</exception>
    public override GameMode CreateRoomTransition(PlayingMode playing, Engine.World.RoomExit exit) =>
        exit is Door door
            ? new DoorTransitionMode(playing, door, RoomLoadPace)
            : throw new InvalidOperationException($"The way out \"{exit.Name}\" is not a door, and this game passes between its rooms only through doors.");

    /// <summary>The pace a door's passage loads its room at: the game's own, at once.</summary>
    protected virtual Compatibility.IRoomLoadPace RoomLoadPace => Compatibility.RoomLoadedAtOnce.Instance;

    /// <summary>The room's scroll cells are the cartridge's fifty, which outlive each room.</summary>
    public override Engine.World.IScrollCells CreateScrollCells(GameSession session) => new Compatibility.KeptScrollCells(session);

    /// <summary>The cartridge's death explosion in the first of the enemies' places never becomes a pickup, though its drop is rolled.</summary>
    public override bool RemainsLeaveDrop(int place) => place != 0;

    /// <summary>A drop is left as it was rolled, but in hard mode (<see cref="Settings.HardModeRules.DropLeft"/>).</summary>
    public override Engine.Actors.PickupType? DropLeft(GameSession session, Engine.Actors.PickupType rolled) =>
        Settings.HardModeRules.DropLeft(session, rolled);

    /// <summary>A hit brings its own damage, but one of her shots in hard mode (<see cref="Settings.HardModeRules.DamageToEnemies"/>).</summary>
    public override int DamageToEnemies(GameSession session, Hit hit) => Settings.HardModeRules.DamageToEnemies(session, hit);

    /// <summary>Samus's speed is read against its limits as the cartridge reads it.</summary>
    public override Engine.Actors.ISpeedReadings CreateSpeedReadings() => new Compatibility.CartridgeSpeedReadings();

    /// <summary>Samus's body is read for the blocks she is in as the cartridge reads it.</summary>
    public override Engine.Actors.IBodyReadings CreateBodyReadings() => new Compatibility.CartridgeBodyReadings();

    /// <summary>
    /// Samus's moves are tried as the cartridge tries them: only where each would end, so that she keeps her part of
    /// a pixel beside what she has not yet run into, rests at the far end of her pixel on the ground and against a
    /// wall to her right, passes what a fast move steps over, and is put on a slope's surface under her middle. The
    /// blocks under a move up or down are tried from her left on the clock's even updates and from her right on its
    /// odd ones, as the cartridge's scans alternate. Where her rules have her pass frozen enemies, she passes through one
    /// as her body attacks (<see cref="SwitchedRules.PassesFrozenEnemy"/>).
    /// </summary>
    public override Engine.Collision.MoveOptions BodyMoves(GameSession session, Engine.Collision.MoveOptions plain) =>
        plain with
        {
            Tries = Engine.Collision.WayTried.WhereItEnds,
            TriesFromRight = session.Clock.Updates % 2 != 0,
            PassesSolid = SwitchedRules.PassesFrozenEnemy,
        };
}
