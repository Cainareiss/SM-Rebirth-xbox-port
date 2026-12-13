using Engine.Actors;
using Engine.Content;
using Engine.Input;
using Engine.Shared;
using Engine.Ui;
using Engine.World;
using Godot;

namespace Engine.Core;

/// <summary>
/// One running game: the things that last for as long as it is played, built from the <see cref="GameDefinition"/> and
/// handed to whatever needs them. It holds no rules of play and names nothing of a particular game.
/// </summary>
public sealed class GameSession
{
    /// <summary>The picture the mode in control is shown in.</summary>
    private readonly GamePicture _host;

    /// <summary>The player, once one has been asked for.</summary>
    private Player? _player;

    /// <summary>
    /// Starts a session of <paramref name="definition"/>'s game, showing its modes in <paramref name="host"/> and
    /// loading its assets through <paramref name="content"/>, the switched-on <paramref name="mods"/> laid over them before
    /// anything is read (#4860).
    /// </summary>
    public GameSession(GameDefinition definition, GamePicture host, ContentLibrary content, InstalledMods mods, SaveFile saves, Options options)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(mods);
        ArgumentNullException.ThrowIfNull(saves);
        ArgumentNullException.ThrowIfNull(options);
        _host = host;
        Definition = definition;
        Content = content;
        Mods = mods;
        Saves = saves;
        Options = options;
        Settings = new LayeredSettings(options.Settings, GameLayer);
        LayMods();
        Random =new GameRandom(definition.CreateRandomSequence());
        Services = definition.CreateServices();
        ScrollCells = definition.CreateScrollCells(this);
        Clock = new GameClock(definition.ClockPeriod, definition.ShortClockPeriod);
        Sounds = new SoundRequests(definition.CreateSoundFlow(content));
        Vector2I standard = StandardScreen;
        Camera = new Camera(standard.X, standard.Y)
        {
            LowerRest = Camera.Screen - standard.Y - definition.ViewRestsShortBy,
            ClosedScreenDrift = definition.ClosedScreenDrift,
        };
        Shown = new ShownView(standard);
        Darkness = new ScreenDarkness(host, definition.ScreenDarknessLevels);
        Light = new WorldLight(host);
        Mode = definition.CreateFirstMode();
        ShowWithKept([.. Kept(Mode)]);
        Darkness.DrawWhile(KeepsPlay(Mode));
        Light.DrawWhile(KeepsPlay(Mode));
    }

    /// <summary>Whether <paramref name="mode"/> is play, or keeps play beneath it.</summary>
    private static bool KeepsPlay(GameMode mode) => Kept(mode).Any(kept => kept is PlayingMode);

    /// <summary>The game being played.</summary>
    public GameDefinition Definition { get; }

    /// <summary>The session-long services the game adds.</summary>
    public IReadOnlyList<ISessionService> Services { get; }

    /// <summary>The game's service of type <typeparamref name="T"/>.</summary>
    /// <exception cref="InvalidOperationException">The game has no such service.</exception>
    public T Service<T>()
        where T : class, ISessionService =>
        Services.OfType<T>().FirstOrDefault()
        ?? throw new InvalidOperationException($"The game has no session service of type {typeof(T).Name}.");

    /// <summary>Where the game's assets are loaded from.</summary>
    public ContentLibrary Content { get; }

    /// <summary>The mods installed, whose switched-on ones are laid over the assets (<see cref="LayMods"/>).</summary>
    public InstalledMods Mods { get; }

    /// <summary>The mods' files as last laid over the assets (<see cref="InstalledMods.Revision"/>).</summary>
    private int _modsRevision;

    /// <summary>
    /// Lays the mods switched on over the assets, but for those that change play while play is held to the game's own
    /// (<see cref="GameDefinition.HoldsPlayToItsOwn"/>): as the session begins, and again whenever the mods or the hold may
    /// have changed, their files read again where they have changed in their folders (an update). Where that changes what
    /// is laid, the words and their font are read again as next asked. Returns whether it changed what is laid.
    /// </summary>
    public bool LayMods()
    {
        IReadOnlyList<string> layers = Mods.Layers(Definition.HoldsPlayToItsOwn(this));
        // A mod updated keeps its folder: where the mods' files have changed since they were laid, they are read again.
        if (Mods.Revision != _modsRevision)
        {
            _modsRevision = Mods.Revision;
            Content.LayOverChanged(layers);
        }
        else if (!Content.LayOver(layers))
        {
            return false;
        }

        _text = null;
        _font = null;
        return true;
    }

    /// <summary>The save slots.</summary>
    public SaveFile Saves { get; }

    /// <summary>The player's settings.</summary>
    public Options Options { get; }

    /// <summary>
    /// The save slot this session's game is saved to, numbered from 1: the slot last chosen, which the saves keep
    /// (<see cref="SaveFile.ChosenSlot"/>), so a game started again begins on the slot it was last played in.
    /// </summary>
    public int Slot
    {
        get => Saves.ChosenSlot;
        set => Saves.ChosenSlot = value;
    }

    /// <summary>The game's words in the language they were last asked for in.</summary>
    private GameText? _text;

    /// <summary>The language <see cref="_text"/> is in.</summary>
    private string _textLanguage = "";

    /// <summary>The game's words in the player's language, read from the language's file in the game's text folder.</summary>
    public GameText Text
    {
        get
        {
            string language = Definition.Language(this);
            if (_text is null || _textLanguage != language)
            {
                GameText words = GameText.Read(Content, $"{Definition.LanguagesFolder}/{language}.json");
                string layout = Definition.LayoutLanguage(words);
                _text = layout == language ? words : words.LaidOutAs(GameText.Read(Content, $"{Definition.LanguagesFolder}/{layout}.json"));
                _textLanguage = language;
            }

            return _text;
        }
    }

    /// <summary>The languages the game's words are in, each by the name of its file in the game's languages folder, in order of their names.</summary>
    public IReadOnlyList<string> Languages => Content.DataNamesIn(Definition.LanguagesFolder);

    /// <summary>The font the game's words are drawn in, once it has been asked for.</summary>
    private PixelFont? _font;

    /// <summary>
    /// The font the game's words are drawn in where nothing says otherwise: the one the game definition names, or
    /// none for a game that names none, whose words cannot be drawn.
    /// </summary>
    public PixelFont? Font => Definition.FontFile.Length == 0 ? null : _font ??= PixelFont.Read(Content, Definition.FontFile);

    /// <summary>
    /// The game's own settings: the home layer of the options under the game's layer (<see cref="LayeredSettings"/>).
    /// </summary>
    public LayeredSettings Settings { get; }

    /// <summary>
    /// The game's layer of the game's own settings: those set while this game is played, which override the home layer
    /// for it alone. Begun empty with each game, filled from a save loaded, and kept with each save made.
    /// </summary>
    public Dictionary<string, string> GameLayer { get; } = [];

    /// <summary>The world as the game's rooms' scenes give it, read from them once when it is first asked for.</summary>
    public WorldIndex WorldIndex => _worldIndex ??= WorldIndex.Of(Definition, Content);

    private WorldIndex? _worldIndex;

    /// <summary>
    /// How the world of the game being played is put together: where its exits lead and what lies where. It is the
    /// authored world until a game says otherwise: one loaded takes its file's (<see cref="SaveData.ApplyTo"/>), a new
    /// one is given its own as it begins, a demo plays the authored world. Beginning again keeps it, as a death does
    /// to the game whose world it is.
    /// </summary>
    public WorldLayout Layout => _layout ??= WorldIndex.Authored;

    private WorldLayout? _layout;

    /// <summary>Has the game being played, and those it begins again, played in the world <paramref name="layout"/> lays out.</summary>
    public void UseLayout(WorldLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        _layout = layout;
    }

    /// <summary>
    /// Starts the session's game afresh, as after a death or on loading a save: what has happened is forgotten, the
    /// game's layer of its settings with it, and the player is a new one.
    /// </summary>
    public void BeginAgain()
    {
        Progress = new Progress();
        GameLayer.Clear();
        EnemyPasses = 0;
        PlaceLeftovers = [];
        // A player left in a room went with the room; one that is in no room is done with here.
        if (_player is not null && GodotObject.IsInstanceValid(_player) && _player.GetParent() is null)
            _player.Free();
        _player = null;

        // The view's measure of how far the player last moved across starts again with the new player.
        Camera.TakePlayerAsNew();

        // The screen is fully lit again, its fade at no pace, whatever the game before left it.
        Darkness.Restart(0, 0);
        _messages.Clear();
        (_pauseAskedBy, _whenPauseOver) = (null, null);
        SaveRequested = null;
        foreach (ISessionService service in Services)
            service.BeginAgain();
    }

    /// <summary>
    /// Makes the player anew within the game being played: a new one as the game definition makes it, carrying only
    /// what the one before carried (<see cref="Inventory.TakeAllOf"/>). Whatever else the one before was doing, held
    /// or had left of a hurt goes with it, and what has happened in the game stays. For a game that sets its player
    /// up afresh partway through, between rooms.
    /// </summary>
    public void RenewPlayer()
    {
        Player before = Player;
        Player made = Definition.CreatePlayer();
        made.Inventory.TakeAllOf(before.Inventory);

        // As when the game begins again: a player left in a room goes with the room; one in no room is done with here.
        if (before.GetParent() is null)
            before.Free();
        _player = made;

        // The view's measure of how far the player last moved across starts again with the new player.
        Camera.TakePlayerAsNew();
    }

    /// <summary>
    /// Starts the session's game afresh and, when the session's save slot holds a save, puts the saved game into it.
    /// Returns the save, which says where play resumes, or null when the slot holds none.
    /// </summary>
    public SaveData? LoadSlot()
    {
        BeginAgain();
        if (!Saves.Has(Slot))
            return null;
        SaveData save = Saves.Read(Slot);
        save.ApplyTo(this);
        return save;
    }

    /// <summary>The view onto the room being played.</summary>
    public Camera Camera { get; }

    /// <summary>
    /// The part of the room on the display, about the camera's view: presentation alone, which nothing in play reads.
    /// The host tells it the display's size.
    /// </summary>
    public ShownView Shown { get; }

    /// <summary>
    /// The part of the room play goes by: where enemies take their turns and how far shots go before they are gone.
    /// The camera's view, as on the cartridge; or, where the game lets play go by the display
    /// (<see cref="GameDefinition.PlaysByDisplay"/>), the camera's view and all the display shows besides.
    /// </summary>
    public PixelRect PlayView
    {
        get
        {
            PixelRect view = Camera.View;
            if (!Definition.PlaysByDisplay(this))
                return view;
            PixelRect shown = Shown.RectOf(Camera);
            int left = Math.Min(view.Left, shown.Left), top = Math.Min(view.Top, shown.Top);
            return new PixelRect(left, top, Math.Max(view.Right, shown.Right) - left, Math.Max(view.Bottom, shown.Bottom) - top);
        }
    }

    /// <summary>
    /// The size of the standard screen, which every screen of the game is laid out on and which the camera sees of a
    /// room: the project's viewport size. A display may be wider or taller (<see cref="ShownView"/>).
    /// </summary>
    public static Vector2I StandardScreen => new(
        ProjectSettings.GetSetting("display/window/size/viewport_width").AsInt32(),
        ProjectSettings.GetSetting("display/window/size/viewport_height").AsInt32());

    /// <summary>
    /// How dark the screen is beneath whatever shows play. It is the session's, so it outlasts whichever mode set it;
    /// it is drawn only while play is on screen or kept beneath the mode in control.
    /// </summary>
    public ScreenDarkness Darkness { get; }

    /// <summary>How lit the world is while play is on screen.</summary>
    public WorldLight Light { get; }

    /// <summary>Whether it rains out of doors, for show alone, decided anew every spell of real time.</summary>
    public Weather Weather { get; } = new();

    /// <summary>
    /// Opens an update: each session service that opens one plays its part (<see cref="IUpdateOpener"/>). A room opens
    /// its own updates with this; a mode whose update is no room's calls it where its update opens as one does.
    /// </summary>
    public void OpenUpdate()
    {
        foreach (IUpdateOpener opener in Services.OfType<IUpdateOpener>())
            opener.OpenUpdate(this);
    }

    /// <summary>How each screen of the room being played lets the view in.</summary>
    public IScrollCells ScrollCells { get; }

    /// <summary>What gameplay has asked to hear.</summary>
    public SoundRequests Sounds { get; }

    /// <summary>The player. One lasts the whole session, going from room to room.</summary>
    public Player Player => _player ??= Definition.CreatePlayer();

    /// <summary>The room the player stands in, or null while the player is in none (a screen of menus, or none made yet).</summary>
    public Room? RoomInPlay =>
        _player is not null && GodotObject.IsInstanceValid(_player) && _player.GetParent() is Room room ? room : null;

    /// <summary>The messages asked for and not yet shown, by name, in the order they were asked for.</summary>
    private readonly Queue<(string Message, string Fanfare, int HoldUpdates)> _messages = new();

    /// <summary>Asks for a message to be shown. The mode in control shows it.</summary>
    /// <param name="message">The message, by name.</param>
    /// <param name="fanfare">Music played while it shows, by name, after which the music there was comes back; empty for none.</param>
    /// <param name="holdUpdates">How many updates it stays up before it can be dismissed.</param>
    public void RequestMessage(string message, string fanfare = "", int holdUpdates = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentNullException.ThrowIfNull(fanfare);
        ArgumentOutOfRangeException.ThrowIfNegative(holdUpdates);
        _messages.Enqueue((message, fanfare, holdUpdates));
    }

    /// <summary>Whether a message or a question has been asked for and not yet shown.</summary>
    public bool HasMessageWaiting => _messages.Count > 0 || _question is not null;

    /// <summary>Takes the next message waiting to be shown, with its fanfare and how long it is held, or null when none is.</summary>
    public (string Message, string Fanfare, int HoldUpdates)? TakeMessage() => _messages.Count > 0 ? _messages.Dequeue() : null;

    /// <summary>Who asked for the pause that waits to be taken; null when none was asked for.</summary>
    private PauseAsker? _pauseAskedBy;

    /// <summary>What whoever asked for the pause left to be done as it ends; null for nothing.</summary>
    private Action? _whenPauseOver;

    /// <summary>
    /// Asks for the game to be paused, on its pause screen, as soon as no message is waiting to be shown, and says
    /// who asks (<paramref name="by"/>), which the game's pause is told. <paramref name="whenOver"/> is done as that
    /// pause ends, before play shows again: a station that holds the player through the pause it asks for lets them
    /// go so.
    /// </summary>
    public void RequestPause(PauseAsker by, Action? whenOver = null)
    {
        _pauseAskedBy = by;
        _whenPauseOver = whenOver;
    }

    /// <summary>
    /// Says a pause has ended, before play shows again: what whoever asked for it left to be done then is done. The
    /// mode that was the pause says so, whoever asked for it.
    /// </summary>
    public void EndPause()
    {
        Action? whenOver = _whenPauseOver;
        _whenPauseOver = null;
        whenOver?.Invoke();
    }

    /// <summary>Who asked for a pause, or null when none was asked for; asking takes the request.</summary>
    public PauseAsker? TakePauseRequest()
    {
        PauseAsker? by = _pauseAskedBy;
        _pauseAskedBy = null;
        return by;
    }

    /// <summary>The question asked and not yet shown, with who is to be given its answer.</summary>
    private (string Message, Action<bool> Answered, MessageAfterYes? AfterYes)? _question;

    /// <summary>
    /// Asks for a message that is answered yes or no to be shown. The mode in control shows it and gives the answer to
    /// <paramref name="answered"/>, after what <paramref name="afterYes"/> says follows a yes, if anything does.
    /// </summary>
    public void RequestQuestion(string message, Action<bool> answered, MessageAfterYes? afterYes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentNullException.ThrowIfNull(answered);
        if (_question is not null)
            throw new InvalidOperationException($"The question \"{message}\" was asked while \"{_question.Value.Message}\" was still waiting to be shown.");
        _question = (message, answered, afterYes);
    }

    /// <summary>Takes the question waiting to be shown, with what follows a yes to it, or null when none is.</summary>
    public (string Message, Action<bool> Answered, MessageAfterYes? AfterYes)? TakeQuestion()
    {
        (string, Action<bool>, MessageAfterYes?)? question = _question;
        _question = null;
        return question;
    }

    /// <summary>Where the game was last asked to be saved: the room's scene and the entry point in it. Null until it is asked.</summary>
    public (string Room, string EntryPoint)? SaveRequested { get; private set; }

    /// <summary>Asks for the game to be saved, to resume in <paramref name="room"/> at <paramref name="entryPoint"/>.</summary>
    public void RequestSave(string room, string entryPoint) => SaveRequested = (room, entryPoint);

    /// <summary>Takes the request to save, if there is one.</summary>
    public (string Room, string EntryPoint)? TakeSaveRequest()
    {
        (string, string)? request = SaveRequested;
        SaveRequested = null;
        return request;
    }

    /// <summary>The count of updates played.</summary>
    public GameClock Clock { get; }

    /// <summary>The gameplay random generator.</summary>
    public GameRandom Random { get; }

    /// <summary>What has happened that must not be forgotten.</summary>
    public Progress Progress { get; private set; } = new();

    /// <summary>The mode in control.</summary>
    public GameMode Mode { get; private set; }

    /// <summary>
    /// How many passes the rooms' enemies have had since the game was last begun: one for each update of a room, and
    /// one for each update of a passage between rooms on which the enemies take their turns. It is kept from room to
    /// room, and read by what is timed by the enemies' passes and not by the clock. Play begun where another left off
    /// takes up its count.
    /// </summary>
    public long EnemyPasses { get; internal set; }

    /// <summary>
    /// What the room last left had in each of its places for what the enemies launch and leave, for the next room's
    /// first holder of each place to start from (<see cref="World.PlaceLeftover"/>): nothing, as a game begins. The
    /// room being left gives it and the room entered takes it.
    /// </summary>
    internal IReadOnlyList<World.PlaceLeftover> PlaceLeftovers { get; set; } = [];

    /// <summary>Counts an enemies' pass that has just ended. The room does this.</summary>
    internal void CountEnemyPass() => EnemyPasses++;

    /// <summary>A room the player came into: the room, by its scene, and the entry point they came in by ("" for a place given).</summary>
    public sealed record RoomArrival(string Room, string EntryPoint);

    /// <summary>The player's last coming into a room, none before the first: a recording of the session writes each (<see cref="Input.InputRecording"/>).</summary>
    public RoomArrival? LastArrival { get; private set; }

    /// <summary>The player comes into <paramref name="room"/> by <paramref name="entryPoint"/>.</summary>
    public void EnteredRoom(string room, string entryPoint) => LastArrival = new RoomArrival(room, entryPoint);

    /// <summary>
    /// The number of the update being played, counted from the session's start whatever the clock counts: for telling
    /// one update from another, not for timing anything.
    /// </summary>
    public long UpdateNumber { get; private set; }

    /// <summary>
    /// Plays one update: the mode in control runs, the mode it names takes over if it is a different one, and the clock
    /// moves on.
    /// </summary>
    public void Step(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        // What of the sounds' own work the update does is the mode's to say: the music's turn as it begins, and
        // what closes it once the mode has played it.
        Sounds.OpenUpdate(Mode.GivesMusicItsTurn);
        Darkness.OpenUpdate();
        _host.Filter = Definition.FiltersPicture(this);
        GameMode next = Mode.Step(input)
            ?? throw new InvalidOperationException($"{Mode.GetType().Name} named no mode to be in control next.");
        ClosingSoundWork closing = Mode.SoundWorkAtClose;
        bool counts = Mode.CountsOnClock;
        if (KeepsPlay(Mode))
            Progress.CountGameUpdate();
        if (!ReferenceEquals(next, Mode))
        {
            // A mode the next one is laid over is kept, on screen, to be handed back to. The mode that finished, and
            // anything it was laid over, is done with unless the next mode is it or keeps it.
            List<GameMode> kept = [.. Kept(next)];
            List<GameMode> done = [.. Kept(Mode).Where(mode => !kept.Contains(mode))];

            // The player lasts the session. One standing in a room that goes with a mode done with is taken out of
            // it first, as on leaving any room, to go on to whatever room comes next; a player the session has already
            // replaced goes with its room.
            if (_player is not null && GodotObject.IsInstanceValid(_player) && _player.GetParent() is Room left
                && done.Any(mode => mode.IsAncestorOf(left)))
            {
                left.Teardown();
            }

            foreach (GameMode mode in done)
            {
                _host.RemoveChild(mode);
                mode.Free();
            }

            Mode = next;
            if (next.HasTakenControl)
                next.Resume();
            else
                ShowWithKept(kept);

            Darkness.DrawWhile(KeepsPlay(Mode));
        Light.DrawWhile(KeepsPlay(Mode));
        }

        Sounds.CloseUpdate(closing);
        if (counts)
            Clock.Advance();
        UpdateNumber++;
    }

    /// <summary>Puts a mode on screen and gives it control.</summary>
    /// <summary><paramref name="mode"/>, and every mode it keeps beneath it, the first the mode itself.</summary>
    private static IEnumerable<GameMode> Kept(GameMode mode)
    {
        for (GameMode? kept = mode; kept is not null; kept = kept.Keeps)
            yield return kept;
    }

    /// <summary>
    /// Puts a new mode on screen (the first of <paramref name="kept"/>, which lists it and the modes it keeps). Laid over
    /// modes that have not had control either, it brings them with it: each is put on screen and enters, from the one
    /// at the bottom up, and the new mode last.
    /// </summary>
    private void ShowWithKept(IReadOnlyList<GameMode> kept)
    {
        for (int index = kept.Count - 1; index >= 0; index--)
        {
            if (!kept[index].HasTakenControl)
                Show(kept[index]);
        }
    }

    private void Show(GameMode mode)
    {
        _host.AddChild(mode);
        mode.TakeControl(this);

        // Said on the console, so that whoever plays can name where they were when they report something.
        GD.Print($"[update {UpdateNumber}] in control: {mode.GetType().Name}");
    }
}
