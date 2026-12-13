using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Ui;
using Engine.World;
using Game.Settings;
using Godot;

namespace Game.Menus;

/// <summary>
/// The title. It opens with cards of words typed a letter at a time, each followed by a move across its backdrop
/// seen from close to, the last by the backdrop drawing back to its own size; then the title fades in over it and the
/// copyright under that, and it rests. A press during the opening cuts it short. At rest it offers PLAY, OPTIONS, MODS
/// (#4860) and QUIT (#4461), with UPDATE above QUIT once a newer full release is known, which opens its page in the web
/// browser (#4586), in the white lettering of the Godot game's own menus with their cursor and sounds: up and down
/// choose, confirm or Start takes the choice, to the choice of saved game, to the options or the page of mods (each of
/// which comes back to it at rest) or out of the game. Where play is held to the cartridge's (TAS SYNC) it offers nothing, as the cartridge's does: a press goes
/// to the choice of saved game. Left alone for a while it shows its demos, a set of them at a time, and comes back from
/// its opening once a set has played through, or straight to its rest when a demo is cut short. The larva in its tube
/// on the backdrop pulses throughout. Not the cartridge's: the Wrecked Ship's low haze lies over the lab's floor (#4536)
/// and its green screens give off a flickering light (#4537).
/// </summary>
/// <remarks>
/// Its data names its "music" at rest, asked for when the opening is cut short; its "backdrop" colour; its "floor",
/// the picture behind the title, with the point of the floor its top-left corner lies at ("floor_corner": the room the
/// title shows goes on around it, for a display wider than the standard screen), how much of it there is to each pixel
/// of the screen at rest ("floor_per_pixel"), the point of it that stays put
/// ("floor_centre") and how far it is moved at rest ("floor_scroll"); the "baby" on the floor (where, and its
/// "timeline"); how many updates it is left alone before it
/// shows a demo ("demo_after_updates"); its "demo_sets", each a list of the files of its demos, and the
/// "completed_demo_sets" that follow them once the game has been completed; and its "opening":
/// its "music"; how long each letter of a card but the last shows before the next is typed ("letter_updates") and
/// how far the letters typed move as each further one is ("letter_scroll"); its "steps" in turn, each a "card" (the
/// updates before its first letter, "opening_updates"; how long its last shows, "hold_updates"; and its "letters",
/// each a picture and where its corner goes as it is typed, a space having no picture), a "pan" (how much of the
/// floor there is to a pixel, "floor_per_pixel"; where it starts, "x" and "y"; how far it moves each update,
/// "move_x" and "move_y"; and when it "ends": "x_below" or "y_at_least" the number "at") or a "zoom" (the same
/// start, and how much more of the floor there is to a pixel, "grows_by", on every so many updates, "every", until
/// the floor is its own size); the "haze" over the floor (<see cref="Effects.TitleHaze"/>) and the lab's green
/// "screens" (<see cref="TitleScreenLight"/>); the "logo" and the "copyright" as they fade in (each a place, a "picture" and a "fade", steps of colours whose
/// first look shows on the update each first shows) and
/// how long each is given ("logo_hold", "copyright_hold"); and how long the fades take when the opening is cut
/// short ("skip_fade_updates") and when the title is left ("leave_fade_updates"), and the levels of brightness the
/// latter goes through ("leave_fade_levels").
/// </remarks>
public partial class TitleMode : GameMode
{
    private readonly Beginning _beginning;

    /// <summary>The title, from its opening, as the game starts or starts again.</summary>
    public TitleMode()
    {
    }

    /// <summary>The title, begun as <paramref name="beginning"/> says.</summary>
    public TitleMode(Beginning beginning) => _beginning = beginning;

    /// <summary>How the title begins.</summary>
    public enum Beginning
    {
        /// <summary>From its opening, as the game starts or starts again: the random numbers start over.</summary>
        Afresh,

        /// <summary>From its opening, once a set of demos has played through: the random numbers run on.</summary>
        AfterDemos,

        /// <summary>Straight at its rest, as a demo comes back cut short.</summary>
        AtRest,

        /// <summary>Straight at its rest, OPTIONS chosen, as the options are left.</summary>
        FromOptions,

        /// <summary>Straight at its rest, MODS chosen, as the page of mods is left (#4860).</summary>
        FromMods,
    }

    /// <summary>What its menu offers, top to bottom.</summary>
    private enum Choice
    {
        /// <summary>The choice of saved game.</summary>
        Play,

        /// <summary>The options menu.</summary>
        Options,

        /// <summary>The page of mods (#4860).</summary>
        Mods,

        /// <summary>The page of a full release newer than the game, offered only once there is one (#4586).</summary>
        Update,

        /// <summary>Out of the game.</summary>
        Quit,
    }

    /// <summary>Where the menu's names stand across, and where its first row stands down: between the title and the copyright.</summary>
    private const int MenuNameX = 100, MenuFirstRowY = 104;

    /// <summary>The data file of what the title shows, as the game has it: its demos among it (<see cref="DemoReel"/>).</summary>
    public const string StandardDataFile = "menus/title.json";

    /// <summary>The data file of what it shows.</summary>
    [Export(PropertyHint.File)]
    public string DataFile { get; set; } = StandardDataFile;

    /// <summary>What the title is doing.</summary>
    private enum Doing
    {
        /// <summary>Typing a card.</summary>
        Card,

        /// <summary>Moving across the floor.</summary>
        Pan,

        /// <summary>Drawing back from the floor.</summary>
        Zoom,

        /// <summary>The title is fading in.</summary>
        Logo,

        /// <summary>The copyright is fading in.</summary>
        Copyright,

        /// <summary>The skip has gone dark, and the title is put at its rest.</summary>
        Rebuilding,

        /// <summary>At rest.</summary>
        Resting,

        /// <summary>Going dark on the way to the choice of saved game.</summary>
        ToSavedGames,

        /// <summary>Going dark on the way to the options.</summary>
        ToOptions,

        /// <summary>Going dark on the way to the page of mods.</summary>
        ToMods,

        /// <summary>Going dark on the way out of the game.</summary>
        ToQuit,

        /// <summary>Going dark on the way to a demo.</summary>
        ToDemo,
    }

    private TitleData? _data;
    private TurningFloor? _floor;
    private CinematicSprite? _baby;

    /// <summary>The lights of the lab's green screens, with the lighting on (#4537); none with it off.</summary>
    private TitleScreenLight[] _screenLights = [];
    private Node2D? _card;
    private CinematicSprite? _logo;
    private CinematicSprite? _copyright;

    /// <summary>The steps of colours the title and the copyright come up by, each shown on its one picture.</summary>
    private ColourSteps? _logoFade;
    private ColourSteps? _copyrightFade;
    private ScreenFade? _fade;

    /// <summary>Whether it is at rest, its menu offered, come in from its opening or from wherever it was left for.</summary>
    public bool IsAtRest => _doing == Doing.Resting && _fade is { IsDone: true };
    private Doing _doing;
    private bool _skipping;
    private int _step;
    private int _age;
    private int _typed;
    private int _hold;
    private double _perPixel;
    private Vector2 _pan;
    private int _idle;
    private bool _starting;

    /// <summary>The menu at rest and its cursor, where play is not held to the cartridge's; the options' data, whose cursor and sounds it has.</summary>
    private MenuRows? _menu;
    private readonly TapTake _tapTake = new();
    private ScreenLayer? _menuLayer;

    /// <summary>The choices the menu offers, top to bottom.</summary>
    private List<Choice> _offered = [];
    private CinematicSprite? _cursor;
    private OptionsMenuData? _menuData;
    private Choice _choice;

    /// <inheritdoc/>
    protected override void Enter()
    {
        // The title begun afresh, as the game starts or starts again after a game is left, is no game's: the last
        // game is forgotten, its layer of settings with it, so that the title and the options laid over it go by the
        // player's own settings.
        if (_beginning == Beginning.Afresh)
            Session.BeginAgain();

        // However it is come to, the title shows the looks as the settings have them and lays the mods switched on: it
        // is no recording, so a mod that changes play that a demo played before it set aside is laid again, and the
        // game begun from it has it (the randomizer's page, Redux's physics).
        Game.Settings.ShownSettings.Apply(Session);

        _data = new TitleData();
        Session.Content.ReadData(DataFile, _data.Deserialize);
        var layer = new ScreenLayer { Name = "Screen" };
        AddChild(layer);
        var backdrop = new ScreenCover { Name = "Backdrop", Color = new Color(_data.Backdrop) };
        layer.AddChild(backdrop);
        _floor = new TurningFloor { Name = "Floor", Repeats = false, Picture = _data.Floor, PictureCorner = (Vector2I)Place(_data.FloorCorner) };
        layer.AddChild(_floor);
        _floor.Setup(Session.Content, new Vector2I(256, 224));
        TitleBabyData baby = _data.Baby;
        _baby = CinematicSprite.Of(Session.Content, ContentLibrary.Made(DataFile, () => FrameTimeline.From(baby.Timeline)), PixelPosition.FromWhole(baby.X, baby.Y));
        _baby.Name = "Baby";
        _floor.AddChild(_baby);
        // Not the cartridge's: the Wrecked Ship's low haze over the lab's floor, with 3D effects on (#4536), and the
        // light of its green screens, with the lighting on (#4537).
        if (Session.Light.Shows(Look.InDepth))
            _floor.AddChild(Effects.TitleHaze.Over(Session.Content, _data.Haze));
        if (Session.Light.Shows(Look.Lighting))
            _screenLights = [.. _data.Screens.Select((screen, index) => TitleScreenLight.Of(screen, index, _floor, Session.Content))];
        foreach (TitleScreenLight light in _screenLights)
            _floor.AddChild(light);
        _card = new Node2D { Name = "Card" };
        layer.AddChild(_card);
        TitleOpeningData opening = _data.Opening;
        (_logo, _logoFade) = Fading("Logo", opening.Logo);
        layer.AddChild(_logo);
        (_copyright, _copyrightFade) = Fading("Copyright", opening.Copyright);
        layer.AddChild(_copyright);
        _fade = new ScreenFade { Name = "Fade", Layer = 20 };
        AddChild(_fade);
        if (!CartridgePlay.Holds(Session))
            LayMenu(layer);
        if (_beginning is Beginning.AtRest or Beginning.FromOptions or Beginning.FromMods)
        {
            Rest(rebuilt: true);
            _fade.FadeIn(opening.SkipFadeUpdates);
            return;
        }

        // The title begun afresh starts on an update of its own; the one it rebuilds after a set of demos asks for its
        // music as it is rebuilt.
        _starting = _beginning == Beginning.Afresh;
        if (!_starting)
            AskForMusic(opening);
        Begin(0);
    }

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        foreach (TitleScreenLight light in _screenLights)
            light.Step(Session.Light.Given);
        TitleData data = Data();
        TitleOpeningData opening = data.Opening;
        if (_starting)
        {
            // The cartridge's start, as the game starts or starts again, is an update by itself: it starts the random
            // numbers over from its power-on number and draws one, puts its queues of sounds and music back as at
            // power-on, forgets the explored maps it keeps, puts its demos back to the first of the first set and asks
            // for the opening's music. The opening plays from the update after. It is also the one thing that takes
            // from the view the parts of a pixel the last game left it: every game, demo and continued game after it
            // starts from what the one before left.
            _starting = false;
            Session.Camera.Place(0, 0);
            Session.Random.Restart(Compatibility.CartridgeRandom.PowerOn);
            Session.Clock.Restart();
            Session.Random.Next();
            Compatibility.CartridgeSounds.Of(Session).Reset();
            Compatibility.KeptExploredMaps.Of(Session).ClearAll();
            Session.Service<DemoSchedule>().StartOver(Session.Saves);
            AskForMusic(opening);
            return this;
        }

        // Every update of the old title draws a random number before anything else of it.
        Session.OpenUpdate();
        ScreenFade fade = _fade ?? throw NotShown();
        (_baby ?? throw NotShown()).Step();
        _cursor?.Step();
        // The pointer pressed anywhere, or asking to go back, cuts the opening short as the buttons do (#4627).
        bool pressed = input.WasPressed(GameAction.Confirm) || input.WasPressed(GameAction.Pause) || input.AsksBack || input.Pointer.Pressed;
        switch (_doing)
        {
            case Doing.Card:
                StepCard(opening);
                break;
            case Doing.Pan:
                StepPan();
                break;
            case Doing.Zoom:
                StepZoom(opening);
                break;
            case Doing.Logo:
                (_logoFade ?? throw NotShown()).Step();
                if (--_hold <= 0)
                {
                    // The copyright shows its first look on the update its hold begins.
                    _doing = Doing.Copyright;
                    _hold = opening.CopyrightHold;
                    (_copyright ?? throw NotShown()).Visible = true;
                    (_copyrightFade ?? throw NotShown()).Step();
                }

                break;
            case Doing.Copyright:
                (_logoFade ?? throw NotShown()).Step();
                (_copyrightFade ?? throw NotShown()).Step();
                if (--_hold <= 0)
                    Rest(rebuilt: false);
                break;
            case Doing.Rebuilding:
                // The old game rebuilds the title at rest on the update after the skip's fade reaches black.
                Rest(rebuilt: true);
                fade.FadeIn(opening.SkipFadeUpdates);
                return this;
            case Doing.Resting:
                if (!fade.IsDone)
                {
                    fade.Step();
                    return this;
                }

                // Being left alone long enough wins over a press on the same update.
                if (DemoSets(data).Count > 0 && ++_idle >= data.DemoAfterUpdates)
                    (_doing, pressed) = (Doing.ToDemo, false);
                else if (_menu is not null)
                {
                    if (StepMenu(input) is not { } doing)
                        return this;
                    _doing = doing;
                }
                else if (pressed)
                    _doing = Doing.ToSavedGames;
                else
                    return this;

                // Leaving, the screen darkens a level every so many updates, the first on the last of them.
                fade.Levels = opening.LeaveFadeLevels;
                fade.FadeOut(opening.LeaveFadeUpdates);
                return this;
            case Doing.ToSavedGames:
                fade.Step();
                return fade.IsDone ? new FileSelectMode() : this;
            case Doing.ToOptions:
                fade.Step();
                return fade.IsDone ? OptionsMenuMode.AtHome() : this;
            case Doing.ToMods:
                fade.Step();
                return fade.IsDone ? new ModsMode() : this;
            case Doing.ToQuit:
                fade.Step();
                if (fade.IsDone)
                    GetTree().Quit();
                return this;
            case Doing.ToDemo:
                fade.Step();
                if (!fade.IsDone)
                    return this;
                string demo = Session.Service<DemoSchedule>().FromTitle(DemoSets(data));
                Session.BeginAgain();
                return AttractDemoMode.Of(Session.Content, demo);
            default:
                throw new InvalidOperationException($"The title has nothing to do called {_doing}.");
        }

        // A press while the cards, the moves or the drawing back are going on cuts the opening short, unless it is
        // already cut short; the step this update ends in decides.
        if (pressed && !_skipping && _doing is Doing.Card or Doing.Pan or Doing.Zoom)
        {
            _skipping = true;
            fade.FadeOut(opening.SkipFadeUpdates);
        }

        if (!_skipping)
            return this;

        // The opening goes on beneath the skip's fade, which steps after it, the first time on the update of the press.
        fade.Step();
        if (!fade.IsDone)
            return this;

        // Only a skip asks for the music at rest; the opening's own music runs on into it otherwise.
        Session.Sounds.RequestMusic(data.Music);
        _skipping = false;
        _doing = Doing.Rebuilding;
        return this;
    }

    /// <summary>Asks for the opening's music, with the set it is in.</summary>
    /// <summary>Lays the menu, hidden until the title rests, its cursor on OPTIONS or MODS where that page was left for it.</summary>
    private void LayMenu(ScreenLayer layer)
    {
        OptionsMenuData data = _menuData = new OptionsMenuData();
        Session.Content.ReadData(OptionsMenuLook.DataFile, data.Deserialize);
        _menuLayer = layer;
        _cursor = CinematicSprite.Of(Session.Content, ContentLibrary.Made(OptionsMenuLook.DataFile, () => TimelineSet.From(OptionsMenuLook.DataFile, data.Timelines)).Get("cursor"), PixelPosition.Origin);
        _cursor.Name = "Cursor";
        _cursor.Visible = false;
        _choice = _beginning switch
        {
            Beginning.FromOptions => Choice.Options,
            Beginning.FromMods => Choice.Mods,
            _ => Choice.Play,
        };
        ShowChoices();
        layer.AddChild(_cursor);
    }

    /// <summary>
    /// Lays the menu's rows for the choices it offers now: UPDATE among them once a newer full release is known
    /// (<see cref="ReleaseCheck"/>), which may be after the menu was first laid. The cursor stays on its choice.
    /// </summary>
    private void ShowChoices()
    {
        ScreenLayer layer = _menuLayer ?? throw NotShown();
        _offered = [Choice.Play, Choice.Options, Choice.Mods, .. Session.Service<ReleaseCheck>().NewerRelease is null ? Array.Empty<Choice>() : [Choice.Update], Choice.Quit];
        bool visible = _menu?.Visible ?? false;
        int at = _menu?.GetIndex() ?? layer.GetChildCount();
        if (_menu is { } laid)
        {
            layer.RemoveChild(laid);
            laid.QueueFree();
        }

        _menu = new MenuRows([.. _offered.Select(choice => new MenuRows.Row(Session.Text.Get(WordsOf(choice))))], MenuNameX, values: null, MenuFirstRowY) { Visible = visible };
        layer.AddChild(_menu);
        layer.MoveChild(_menu, at);
        PlaceCursor();
    }

    /// <summary>The name of the words a choice is shown by.</summary>
    private static string WordsOf(Choice choice) => choice switch
    {
        Choice.Play => "title_menu_play",
        Choice.Options => "title_menu_options",
        Choice.Mods => "title_menu_mods",
        Choice.Update => "title_menu_update",
        _ => "title_menu_quit",
    };

    /// <summary>
    /// Plays one update of input on the menu at rest: up and down move the cursor round it, and the pointer onto the
    /// choice it moves onto (#4627), which counts as not being left alone; confirm or Start takes the choice, as the
    /// pointer pressed on it does, and says what the title goes on to do.
    /// </summary>
    private Doing? StepMenu(GameInput input)
    {
        if (!_offered.Contains(Choice.Update) && Session.Service<ReleaseCheck>().NewerRelease is not null)
            ShowChoices();
        (int? pointed, bool taken) = input.Pointer.Asks((_menu ?? throw NotShown()).RowAt(input.Pointer));
        if (pointed is { } row && _offered[row] != _choice)
        {
            MoveTo(_offered[row]);
            if (!taken)
                return null;
        }

        // A tap flashes what it takes, and takes it once the flash has played (#4838).
        taken = _tapTake.Taken(taken, input.Pointer.Tapped, () => (_menu ?? throw NotShown()).Flash(_offered.IndexOf(_choice)));

        int choices = _offered.Count;
        int move = input.WasAsked(GameAction.MenuUp) ? choices - 1 : input.WasAsked(GameAction.MenuDown) ? 1 : 0;
        if (move != 0 && !taken)
        {
            MoveTo(_offered[(_offered.IndexOf(_choice) + move) % choices]);
            return null;
        }

        if (!taken && !input.WasPressed(GameAction.Confirm) && !input.WasPressed(GameAction.Pause))
            return null;
        MenuSound(menu => menu.SelectSound);
        if (_choice == Choice.Update)
        {
            // The release's page opens in the web browser; the title stays as it is.
            OS.ShellOpen(Session.Service<ReleaseCheck>().NewerRelease ?? throw new InvalidOperationException("UPDATE is offered with no newer release."));
            return null;
        }

        return _choice switch
        {
            Choice.Play => Doing.ToSavedGames,
            Choice.Options => Doing.ToOptions,
            Choice.Mods => Doing.ToMods,
            _ => Doing.ToQuit,
        };
    }

    /// <summary>Moves the cursor onto <paramref name="choice"/>, with the sound of it moving, which counts as not being left alone.</summary>
    private void MoveTo(Choice choice)
    {
        _choice = choice;
        _idle = 0;
        MenuSound(menu => menu.MoveSound);
        PlaceCursor();
    }

    private void PlaceCursor()
    {
        CinematicSprite cursor = _cursor ?? throw NotShown();
        cursor.Place = (_menu ?? throw NotShown()).Choose(_offered.IndexOf(_choice));
        cursor.ShowPlace();
    }

    private void MenuSound(Func<OptionsMenuData, string> sound) => Session.Sounds.Request(sound(_menuData ?? throw NotShown()), channel: "menu");

    private void AskForMusic(TitleOpeningData opening)
    {
        Compatibility.CartridgeSounds.Of(Session).AskMusicSet("title_sequence");
        Session.Sounds.RequestMusic(opening.Music);
    }

    /// <summary>Begins a step of the opening; past the last of them the title fades in.</summary>
    private void Begin(int step)
    {
        TitleOpeningData opening = Data().Opening;
        List<TitleStepData> steps = opening.Steps;
        _step = step;
        _age = 0;
        ClearCard();
        TurningFloor floor = _floor ?? throw NotShown();
        if (step >= steps.Count)
        {
            // The title shows its first look on the update the drawing back ends.
            _doing = Doing.Logo;
            _hold = opening.LogoHold;
            (_logo ?? throw NotShown()).Visible = true;
            (_logoFade ?? throw NotShown()).Step();
            return;
        }

        TitleStepData now = steps[step];
        if (now.Card is not null)
        {
            // A card stands alone on the backdrop's colour.
            _doing = Doing.Card;
            _typed = 0;
            floor.Visible = false;
            return;
        }

        TitleSceneData scene = (TitleSceneData?)now.Pan ?? now.Zoom
            ?? throw new ContentException(DataFile, $"gives its opening's step {step} no card, pan or zoom.");
        _doing = now.Pan is not null ? Doing.Pan : Doing.Zoom;
        _perPixel = scene.FloorPerPixel.ToDisplay();
        _pan = new Vector2(scene.X, scene.Y);
        floor.Visible = true;
        TurnFloor();
    }

    /// <summary>Plays one update of a card: nothing at first, then its letters one after another, the last staying a while.</summary>
    private void StepCard(TitleOpeningData opening)
    {
        TitleCardData card = opening.Steps[_step].Card ?? throw new InvalidOperationException("The title plays a card on a step that is no card.");
        PlacedWordsData words = card.Words;
        string text = Session.Text.Get(words.Words);
        int each = opening.LetterUpdates;
        int since = _age++ - card.OpeningUpdates;
        if (since < 0)
            return;
        if (since >= (text.Length - 1) * each + card.HoldUpdates)
        {
            Begin(_step + 1);
            return;
        }

        int typed = Math.Min(text.Length, since / each + 1);
        if (typed == _typed)
            return;
        _typed = typed;
        ClearCard();
        Node2D shown = _card ?? throw NotShown();
        PlaceData scroll = opening.LetterScroll;

        // The letter just typed lies at the card's place, and each typed before it is moved along once more for each
        // typed after it (#4829): the words, as far as they are typed, laid back from there.
        shown.AddChild(new PixelText
        {
            Name = "Words", Font = PixelFont.Read(Session.Content, words.Lettering), Text = text, VisibleCharacters = typed,
            Position = new Vector2(words.X + scroll.X * (typed - 1), words.Y + scroll.Y * (typed - 1)),
        });
    }

    /// <summary>Plays one update of a move across the floor, which ends where its step says.</summary>
    private void StepPan()
    {
        TitlePanData pan = Data().Opening.Steps[_step].Pan ?? throw new InvalidOperationException("The title pans on a step that is no pan.");
        _pan += new Vector2((float)pan.MoveX.ToDisplay(), (float)pan.MoveY.ToDisplay());
        bool ended = pan.Ends switch
        {
            "x_below" => Mathf.FloorToInt(_pan.X) < pan.At,
            "y_at_least" => Mathf.FloorToInt(_pan.Y) >= pan.At,
            string ends => throw new ContentException(DataFile, $"ends a pan \"{ends}\", where it must be \"x_below\" or \"y_at_least\"."),
        };
        if (ended)
            Begin(_step + 1);
        else
            TurnFloor();
    }

    /// <summary>Plays one update of the floor drawing back: a little on every so many updates, and on the first such update that finds it at its own size the title begins to fade in.</summary>
    private void StepZoom(TitleOpeningData opening)
    {
        TitleZoomData zoom = opening.Steps[_step].Zoom ?? throw new InvalidOperationException("The title zooms on a step that is no zoom.");
        if (_age++ % zoom.Every != 0)
            return;
        if (_perPixel >= 1)
        {
            Begin(_step + 1);
            return;
        }

        _perPixel = Math.Min(1, _perPixel + zoom.GrowsBy.ToDisplay());
        TurnFloor();
    }

    /// <summary>Lays the floor as the step under way has it: only whole pixels of a move count.</summary>
    private void TurnFloor()
    {
        (_floor ?? throw NotShown()).Turn(
            0, _perPixel, Place(Data().FloorCentre), new Vector2(Mathf.FloorToInt(_pan.X), Mathf.FloorToInt(_pan.Y)));
    }

    /// <summary>
    /// Puts the title at its rest: the floor at its own size, and the title and the copyright over it. Come to rest
    /// by itself, the copyright keeps the look its fade had reached; rebuilt after a skip, or as a demo comes back, it
    /// shows its fade's last look at once.
    /// </summary>
    private void Rest(bool rebuilt)
    {
        TitleData data = Data();
        _doing = Doing.Resting;
        _idle = 0;
        ClearCard();
        TurningFloor floor = _floor ?? throw NotShown();
        floor.Visible = true;
        floor.Turn(0, data.FloorPerPixel.ToDisplay(), Place(data.FloorCentre), Place(data.FloorScroll));
        // The title rests in the colours its fade ends on.
        CinematicSprite logo = _logo ?? throw NotShown();
        logo.Visible = true;
        ShowFaded(logo, _logoFade, data.Opening.Logo);
        CinematicSprite copyright = _copyright ?? throw NotShown();
        copyright.Visible = true;
        if (rebuilt)
            ShowFaded(copyright, _copyrightFade, data.Opening.Copyright);

        // The menu shows as the title rests.
        if (_menu is { } menu)
            menu.Visible = (_cursor ?? throw NotShown()).Visible = true;
    }

    /// <summary>Takes the letters of a card away.</summary>
    private void ClearCard()
    {
        Node2D card = _card ?? throw NotShown();
        foreach (Node letter in card.GetChildren())
        {
            card.RemoveChild(letter);
            letter.QueueFree();
        }
    }

    /// <summary>
    /// Shows one of the two in the colours its fade ends on, at once: the fade is stopped and its last step's colours
    /// are shown under the fade's own name, so that they stand in its place.
    /// </summary>
    private static void ShowFaded(CinematicSprite sprite, ColourSteps? fade, TitleFadingData named)
    {
        (fade ?? throw NotShown()).Stop();
        ColourChange.From(named.Fade.Steps[^1].Colours).ShowOn(sprite, FadeName(sprite));
    }

    /// <summary>The name a sprite's colours are changed under, by its fade and by the rest.</summary>
    private static string FadeName(CinematicSprite sprite) => sprite.Name + "Fade";

    /// <summary>
    /// A picture that fades in where the data puts it, unseen until its turn, with the steps of colours it comes up
    /// by: one picture, whose colours the steps change.
    /// </summary>
    private (CinematicSprite Sprite, ColourSteps Fade) Fading(string name, TitleFadingData placed)
    {
        var shown = new FrameTimeline([new TimelineStep(placed.Picture, 1, [])], 0);
        CinematicSprite sprite = CinematicSprite.Of(Session.Content, shown, PixelPosition.FromWhole(placed.X, placed.Y));
        sprite.Name = name;
        sprite.Visible = false;
        sprite.Step();
        var fade = ContentLibrary.Made(DataFile, () => new ColourSteps(placed.Fade, FadeName(sprite)));
        fade.ShowOn(sprite);
        return (sprite, fade);
    }

    private static Vector2 Place(PlaceData at) => new(at.X, at.Y);

    private TitleData Data() => _data ?? throw NotShown();

    private static InvalidOperationException NotShown() => new("The title has not been shown.");

    /// <summary>
    /// The sets of demos the title goes through now, each the files of its demos: its own, and after them those of a
    /// completed game where the schedule has them shown.
    /// </summary>
    private IReadOnlyList<IReadOnlyList<string>> DemoSets(TitleData data)
    {
        IEnumerable<List<string>> sets = data.DemoSets;
        if (Session.Service<DemoSchedule>().ShowsCompletionSets)
            sets = sets.Concat(data.CompletedDemoSets);
        return [.. sets];
    }
}
