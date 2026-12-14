using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Ui;
using Game.Assists;
using Game.Data;
using Game.Filters;
using Game.Settings;

namespace Game.Menus;

/// <summary>
/// The Godot game's own options menu: a page for each kind of setting (graphics, controls, gameplay, audio, text),
/// each a row for each setting with what it is now set to. The tester's debug settings are a page of their own, listed
/// nowhere: item select on the pause screen opens it alone (<see cref="DebugOver"/>, #4572). It is come to from the home
/// screen, where what is set is the home layer of the settings that every new game starts from, and over the paused
/// game, where what is set is that game's own layer, which overrides the home layer for it alone and is kept with its save
/// as the menu is left, so that going back to the save keeps it (<see cref="LayeredSettings"/>, #4506). Up and down move
/// between the rows; left, right and confirm change a setting, confirm opens a page; cancel goes back a page, and from the
/// first leaves, as confirm does on the row a page is left by. The pointer marks the row it moves onto and confirms the
/// one it presses; its wheel steps the setting it is over, as left and right do, and elsewhere moves through a page with
/// more rows than show, as up and down do; and it goes back as cancel does (#4627). Over the paused game, pause and item
/// select leave at once.
/// What a page holds and what the presses do are the menu's; how it shows is its look's (<see cref="IOptionsLook"/>). At
/// home, and over play that is not the pause screen, its first page lists the others, drawn as lists in the look of the
/// game's own menus (<see cref="ListedOptionsLook"/>), with a picture of the game kept beneath it at home
/// (<see cref="GraphicsPreview"/>), which the Graphics page shows over the whole display, playing and changing as its rows
/// change (#4293, #4453), with blasts going off while 3D EFFECTS is chosen (#4452). As a page of the pause screen its first
/// page holds every setting, a group for each kind, drawn as a page of the pause screen (<see cref="PauseOptionsLook"/>,
/// #4692). Nothing of it is the cartridge's.
/// </summary>
public partial class OptionsMenuMode : GameMode
{
    // Every word the menu shows is the game's, in its text, asked for by name (#4834); a page is known by the name of
    // its heading's words, which is the same in every language.

    /// <summary>The first page where it lists the others.</summary>
    private const string ListingPage = "menu_options";

    /// <summary>The first page as a page of the pause screen, which holds every setting.</summary>
    private const string ConfigurationPage = "menu_configuration";

    /// <summary>The tester's debug page, which is shown alone or not at all.</summary>
    private const string DebugPage = "menu_debug";

    /// <summary>The pages of the kinds of setting, and the pages they open.</summary>
    private const string GraphicsPage = "menu_graphics", ControlsPage = "menu_controls", GameplayPage = "menu_gameplay",
        AudioPage = "menu_audio", TextPage = "menu_text", MappingPage = "menu_mapping", AdvancedPage = "menu_advanced",
        FilterPage = "menu_filter", TouchMappingPage = "menu_touch_mapping", LanguagePage = "menu_language",
        GamepadPage = "menu_gamepad", TouchPage = "menu_touch", LightingPage = "menu_lighting", DisplayPage = "menu_display";

    /// <summary>The page TAS SYNC asks on before it is switched on (#4828), headed as the row is.</summary>
    private const string TasSyncPage = "menu_tas_sync";

    /// <summary>
    /// The groups of the first page as a page of the pause screen, in order: the tall GAMEPLAY last, so that on a wide
    /// screen the others stand in one column and it in the next.
    /// </summary>
    private static readonly string[] ConfigurationGroups = [GraphicsPage, ControlsPage, AudioPage, TextPage, GameplayPage];

    /// <summary>Where a list of the Mapping page's rows stands its buttons across, clear of its longest row.</summary>
    private const int MappingValueX = 200;

    /// <summary>Where a list of a page with long names and short settings stands its settings across, clear of its longest row.</summary>
    private const int WideValueX = 216;

    /// <summary>
    /// Where the Controls page's list stands its settings across: clear of BACKGROUND INPUT, which ends where the other
    /// pages' settings begin, with its longest setting, CLASSIC, ending at the screen's edge.
    /// </summary>
    private const int ControlsValueX = 200;

    /// <summary>
    /// Where the Filter page's rows stand their names across, nearer the screen's left than other pages' for the presets'
    /// long names, and how many letters of a name, or of what is searched for, it shows (#4927): the screen's from there
    /// on, less the room for ON after it.
    /// </summary>
    private const int FilterNameX = 24, FilterNameLetters = (OptionsMenuLook.ScreenWidth - FilterNameX) / OptionsMenuLook.CellWidth - 3;

    /// <summary>Where the Filter page's search is typed: the screen's foot, and how tall its strip is.</summary>
    private const int SearchY = OptionsMenuLook.ScreenHeight - 24, SearchHeight = 16;

    /// <summary>How many minutes one step of the ending's time is, and the most it can be set to.</summary>
    private const int EndingStep = 60, EndingMost = 99 * 60;

    private readonly GameMode? _over;
    private readonly GraphicsPreview? _preview;
    private readonly string _room;
    private Dictionary<string, string> _writes = [];
    private OptionsPage[] _pages = [];
    private OptionsMenuData? _data;
    private IOptionsLook? _look;
    private ScreenFade? _fade;
    private Func<GameMode?>? _afterFade;

    /// <summary>The page shown, by its place among the pages; the first, at 0, is the one every other is opened under.</summary>
    private int _page;
    private int _row;

    /// <summary>The row whose change asked on the page shown (TAS SYNC's, #4828), which going back from it returns to; none for a page a row opens.</summary>
    private int? _askedFrom;

    /// <summary>The button mapping the Mapping page binds by, made as the menu is come to.</summary>
    private ButtonMapping? _mapping;


    /// <summary>The action of the Mapping row confirmed, whose button is the next pressed; null while no row waits for one.</summary>
    private GameAction? _binding;

    /// <summary>The layout being made for a controller from the Advanced page; null while none is.</summary>
    private ControllerSetup? _setup;

    /// <summary>The presets the mods give, read once as the Filter page first needs them; null until then.</summary>
    private IReadOnlyList<string>? _presets;

    /// <summary>What the Filter page's list is narrowed to: the presets whose place holds it, in any case (#4927); empty for all.</summary>
    private string _presetSearch = "";

    /// <summary>The layer the Filter page's search is typed on while it is asked for; null while it is not.</summary>
    private ScreenLayer? _searchLayer;
    private bool _grantedAtEntry;

    /// <summary>Whether a setting of the machine's (the window, the touch controls) was changed, which over play keeps the options as they are at home.</summary>
    private bool _machineChanged;

    /// <summary>A take a tap asked for, waiting out its flash (#4838).</summary>
    private readonly TapTake _tapTake = new();

    private OptionsMenuMode(GameMode? over, GraphicsPreview? preview, string room, bool debugOnly = false)
    {
        _debugOnly = debugOnly;
        _over = over;
        _preview = preview;
        _room = room;
    }

    /// <summary>
    /// The menu come to from the home screen, setting the home layer, and going back to the home screen; with the
    /// picture of the game its Graphics page shows kept beneath it.
    /// </summary>
    public static OptionsMenuMode AtHome() => new(over: null, new GraphicsPreview(), room: "");

    /// <summary>
    /// The menu laid over <paramref name="over"/>, a mode of the game being played, which it hands back to, setting that
    /// game's layer. The debug page names under its heading the room being played, by the scene it is made from
    /// (<paramref name="roomScene"/>), so that a tester can report where; a room made from no scene is not named.
    /// </summary>
    public static OptionsMenuMode Over(GameMode over, string roomScene)
    {
        ArgumentNullException.ThrowIfNull(over);
        ArgumentNullException.ThrowIfNull(roomScene);
        return new OptionsMenuMode(over, preview: null, RoomName(roomScene));
    }

    /// <summary>
    /// The tester's debug page alone, laid over the pause screen (<paramref name="over"/>), which item select opens and
    /// leaving hands back to; Start goes on to play, as from the options. The room being played is named under its
    /// heading, as <see cref="Over"/> names it (#4572).
    /// </summary>
    public static OptionsMenuMode DebugOver(GameMode over, string roomScene)
    {
        ArgumentNullException.ThrowIfNull(over);
        ArgumentNullException.ThrowIfNull(roomScene);
        return new OptionsMenuMode(over, preview: null, RoomName(roomScene), debugOnly: true);
    }

    /// <summary>The room a scene makes, named as the debug page names it.</summary>
    private static string RoomName(string roomScene) => System.IO.Path.GetFileNameWithoutExtension(roomScene).Replace('_', ' ');

    /// <summary>Whether it is the tester's debug page alone, opened by item select on the pause screen (#4572).</summary>
    private readonly bool _debugOnly;

    /// <summary>
    /// The screen it is a page of, whose bar it shows and whose buttons turn from it to that screen's other pages: the
    /// pause screen it is laid over, but not for the debug page, which is no page of it.
    /// </summary>
    private IPageRing? Ring => _debugOnly ? null : _over as IPageRing;

    /// <summary>What it is laid over: over play, the game; at home, the picture of the game.</summary>
    public override GameMode? Keeps => _over ?? _preview;

    private bool AtHomeScreen => _over is null;

    /// <summary>The game's words named <paramref name="name"/>, in the language set.</summary>
    private string Words(string name) => Session.Text.Get(name);

    /// <summary>What a Mapping row shows while it waits for its button.</summary>
    private string Waiting => Words("menu_waiting");

    /// <summary>A page of the menu, headed by the words named <paramref name="name"/>.</summary>
    private OptionsPage Page(
        string name, OptionsRow[] rows, string? within = null, int? values = null, bool previews = false, string? subheading = null,
        string? notice = null, string? leftBy = null, bool valuesFollowNames = false, Func<int>? opensAt = null) =>
        new(name, Words(name), rows, within, values, previews, subheading, Notice: notice, LeftBy: leftBy, ValuesFollowNames: valuesFollowNames, OpensAt: opensAt);

    /// <summary>The languages the game offers, by their files' names, each shown by its country's flag and its own name, as their words give them.</summary>
    private IReadOnlyList<(string Name, string Shown)> Languages() => _languages ??= [.. Session.Languages.Select(language =>
    {
        GameText words = GameText.Read(Session.Content, $"{Session.Definition.LanguagesFolder}/{language}.json");
        return (language, $"{words.Get("language_flag")} {words.Get("language")}");
    })];

    private IReadOnlyList<(string Name, string Shown)>? _languages;

    /// <summary>Sets the game's words in <paramref name="language"/>, and goes back to the page it was chosen from, in it.</summary>
    private void ChooseLanguage(string language)
    {
        PlayerSettings.Language.Set(_writes, language);
        ShownSettings.Apply(Session);
        ShowPage(PageNamed(TextPage), 0);
    }

    /// <summary>A row named by the words named <paramref name="name"/> that opens the page <paramref name="page"/>, that page's own words where none are given.</summary>
    private OptionsRow Opener(string page, string? name = null, bool sub = false) => new(Words(name ?? page), () => "", Opens: page, Sub: sub);

    /// <inheritdoc/>
    protected override void Enter()
    {
        OptionsMenuData data = _data = new OptionsMenuData();
        Session.Content.ReadData(OptionsMenuLook.DataFile, data.Deserialize);
        _writes = AtHomeScreen ? Session.Options.Settings : Session.GameLayer;
        _mapping = new ButtonMapping(Session, keepsMenuDirections: false);
        _grantedAtEntry = TesterAssists.Of(Session).Settings.GrantsAllEquipment;

        // Over the pause screen and its fade, and covering both; at home, a screen of its own.
        int depth = AtHomeScreen ? 10 : 30;
        _look = Ring is { } ring ? new PauseOptionsLook(this, Session, ring, depth) : new ListedOptionsLook(this, Session, data, depth, _preview);

        // The picture of the game is drawn as the looks are set from the first.
        ShownSettings.Apply(Session);
        ShowPage(0);

        // At home it fades in and out as the options do. As a page of a screen it is turned to and from as that
        // screen's pages are, brightening from the black of the turn, and fades out over itself as Start leaves
        // it for play (#4571). The tester's debug page shows at once.
        _fade = new ScreenFade { Name = "Fade", Layer = AtHomeScreen ? 20 : 31 };
        AddChild(_fade);
        if (AtHomeScreen)
            Fade(toBlack: false, data.FadeLevels, data.FadeLevels);
        else if (Ring is { } turned)
            Fade(toBlack: false, turned.PageFade.Levels, turned.PageFade.InUpdates);
    }

    /// <summary>Begins the fade of the menu's own screen, in <paramref name="levels"/> levels over <paramref name="updates"/> updates.</summary>
    private void Fade(bool toBlack, int levels, int updates)
    {
        ScreenFade fade = _fade ?? throw NotShown();
        fade.Levels = levels;
        if (toBlack)
            fade.FadeOut(updates);
        else
            fade.FadeIn(updates);
    }

    /// <summary>The options' own fade out, as Start leaves for play and as the menu goes home or to the title.</summary>
    private void FadeOutAsOptions()
    {
        int levels = (_data ?? throw NotShown()).FadeLevels;
        Fade(toBlack: true, levels, levels);
    }

    /// <summary>
    /// Turns from the menu as a page of <paramref name="ring"/>: it darkens as that screen's pages do, then hands over to
    /// the screen, turning on to the page <paramref name="forward"/> or back of it, or (null) to the one beneath.
    /// </summary>
    private OptionsMenuMode TurnAway(IPageRing ring, bool? forward)
    {
        Fade(toBlack: true, ring.PageFade.Levels, ring.PageFade.OutUpdates);
        _afterFade = () => ring.TurnedFromOptions(forward);
        return this;
    }

    /// <summary>
    /// The pages as the settings now stand, the first page first: the debug page alone; or as a page of the pause screen,
    /// every setting on the first page, a group for each kind, with the pages it opens; or the first page listing the
    /// others. A page with no rows is left out.
    /// </summary>
    private OptionsPage[] Pages()
    {
        OptionsPage[] made = [.. MakePages().Where(page => page.Rows.Length > 0)];
        if (_debugOnly)
            return [made.Single(page => page.Name == DebugPage)];

        OptionsPage[] kinds = [.. made.Where(page => page.Within is null && page.Name != DebugPage)];
        OptionsPage[] under = [.. made.Where(page => page.Within is not null)];
        OptionsRow[] quit = AtHomeScreen ? [] : [new OptionsRow(Words("menu_quit_to_title"), () => "", OnConfirm: LeaveForTitle)];
        if (Ring is not null)
        {
            OptionsRow[] grouped = [.. ConfigurationGroups.Select(group => kinds.Single(kind => kind.Name == group))
                .SelectMany(kind => kind.Rows.Select(row => row with { Group = kind.Heading }))];
            // A page a kind opens is opened from the CONFIG page that groups the kinds; one a page of those opens, as
            // TOUCH opens TOUCH MAPPING, is still opened from that page, and goes back to it (#4863).
            return [Page(ConfigurationPage, [.. grouped, .. quit]),
                .. under.Select(page => kinds.Any(kind => kind.Name == page.Within) ? page with { Within = ConfigurationPage } : page)];
        }

        // The warning at the foot of the first page at home (#4646): what is set there is the home layer, which every
        // new game starts from.
        OptionsRow[] listing = [.. kinds.Select(kind => new OptionsRow(kind.Heading, () => "", Opens: kind.Name))];
        return
        [
            Page(ListingPage, [.. listing, .. quit]) with { Footnote = AtHomeScreen ? Words("menu_home_warning") : null },
            .. kinds.Select(kind => kind with { Within = ListingPage }),
            .. under,
        ];
    }

    /// <summary>
    /// The pages of settings, each with its rows: graphics, controls, gameplay, audio, text and debug, and the Mapping
    /// page under controls and the Filter page under graphics.
    /// </summary>
    private OptionsPage[] MakePages()
    {
        LayeredSettings settings = Session.Settings;
        AssistSettings assists = TesterAssists.Of(Session).Settings;
        return
        [
            // The graphics' settings are kept on pages of their own, each opened from GRAPHICS: the lighting's, the
            // filter's, and on a computer the display's.
            Page(GraphicsPage,
            [
                new(Words(LightingPage), () => OnOff(!LightsOff()), Opens: LightingPage),
                new(Words(FilterPage), () => OnOff(PlayerSettings.Filter.In(settings) is not null), Opens: FilterPage),
                .. (OptionsRow[])(GameLoop.WindowIsSettable ? [Opener(DisplayPage)] : []),
            ]),
            Page(LightingPage,
            [
                Flag("menu_enable_lights", PlayerSettings.Lights),
                // The darkness, the visor's light and the effects in depth are the lighting's sub-items: with it off they
                // are held, the darkness at none and the effects off, the effects being lit by the lighting (#4517).
                new(Words("menu_darkness"), () => LightsOff() ? "0" : $"{PlayerSettings.Darkness.In(settings)}",
                    by => PlayerSettings.Darkness.Set(_writes, PlayerSettings.Darkness.In(settings) + by * PlayerSettings.Darkness.Step), LightsOff,
                    Sub: true, Level: () => LightsOff() ? 0 : PlayerSettings.Darkness.Share(settings)),
                Level("menu_visor_light", PlayerSettings.VisorLight) with { Locked = LightsOff, Sub = true },
                Toggle("menu_3d_effects", () => !LightsOff() && PlayerSettings.Effects3D.In(settings), on => PlayerSettings.Effects3D.Set(_writes, on)) with { Locked = LightsOff, Blasts = true, Sub = true },
            ], within: GraphicsPage, previews: true),
            Page(DisplayPage, [.. WindowRows(), .. RendererRows()], within: GraphicsPage,
                notice: RendererAwaitsStart() ? Words("menu_renderer_next_start") : null),
            Page(ControlsPage,
            [
                // The Mapping page's rows go by the style, so MAPPING is the style's sub-item (#4454).
                // Under TAS SYNC the style is the cartridge's, CLASSIC, whatever is set (#4825).
                new(Words("menu_style"), () => ChoiceWords(PlayerSettings.ControlStyle, HeldToCartridge() ? PlayerSettings.ControlStyle.Choices[0] : PlayerSettings.ControlStyle.In(settings)),
                    by => PlayerSettings.ControlStyle.Step(settings, _writes, by), Locked: HeldToCartridge),
                Opener(MappingPage, sub: true),
                PlayFlag("menu_auto_run", PlayerSettings.AutoRun),
                Flag("menu_haptics", PlayerSettings.Haptics),

                // The gamepad's own settings, and the touch screen's on Android, have pages of their own, so that every
                // page shows all its rows and its BACK (#4841).
                Opener(GamepadPage),
                .. (OptionsRow[])(Godot.OS.HasFeature("android") ? [Opener(TouchPage)] : []),
            ], values: ControlsValueX),
            Page(GameplayPage,
            [
                // The cartridge's special settings, which it keeps with each file (#4460).
                Flag("menu_icon_cancel", PlayerSettings.IconCancel),
                Flag("menu_moonwalk", PlayerSettings.Moonwalk),
                TasSyncRow(),
                Flag("menu_accurate_time", PlayerSettings.AccurateTime),
                PlayFlag("menu_fast_doors", PlayerSettings.FastDoors),
                PlayFlag("menu_fast_elevators", PlayerSettings.FastElevators),
                PlayFlag("menu_no_item_fanfare", PlayerSettings.NoItemFanfare),
                PlayFlag("menu_respin", PlayerSettings.Respin),
                PlayFlag("menu_speedkeep", PlayerSettings.Speedkeep),
                PlayFlag("menu_infinite_space_jump", PlayerSettings.InfiniteSpaceJump),
                PlayFlag("menu_charge_saw", PlayerSettings.ChargeSaw),
            ], values: WideValueX),

            // Switching TAS SYNC on first says what it does and why, and asks (#4828).
            Page(TasSyncPage,
            [
                new(Words("menu_turn_on"), () => "", OnConfirm: TurnTasSyncOn),
            ], within: GameplayPage, notice: Words("menu_tas_sync_notice"), leftBy: Words("menu_back")),
            Page(AudioPage,
            [
                // The music (BGM) and the sound effects (SFX), named short to leave a slider room (#4692).
                Level("menu_bgm", PlayerSettings.MusicVolume),
                Level("menu_sfx", PlayerSettings.SoundVolume),
                Flag("menu_stereo", PlayerSettings.Stereo),
            ]),
            Page(TextPage,
            [
                // The language of the game's words, the cartridge's ENGLISH TEXT and JAPANESE TEXT (#4460), shown by the
                // flag of its country (#4870): the row opens the list of the languages.
                new(Words("menu_language"), () => Words("language_flag"), Opens: LanguagePage),
                // The item messages' descriptions, or the cartridge's words (#4787).
                Flag("menu_item_descriptions", PlayerSettings.ItemDescriptions),
            ], values: WideValueX),
            // Each language the game offers, by the flag of its country and the name its own words give it (#4870), the
            // cursor on the one set; choosing one sets it and goes back.
            Page(LanguagePage, [.. Languages().Select(language => new OptionsRow(language.Shown, () => "", OnConfirm: () => ChooseLanguage(language.Name)))],
                within: TextPage, opensAt: () => Languages().ToList().FindIndex(language => language.Name == PlayerSettings.Language.In(Session.Settings))),
            Page(DebugPage,
            [
                Toggle("menu_invincibility", () => assists.Invincible, on => assists.Invincible = on),
                Toggle("menu_infinite_ammo", () => assists.AmmoNeverRunsOut, on => assists.AmmoNeverRunsOut = on),
                Toggle("menu_all_equipment", () => assists.GrantsAllEquipment, on => assists.GrantsAllEquipment = on),
                Toggle("menu_unlock_tourian", () => assists.TourianOpen, on => assists.TourianOpen = on),
                Toggle("menu_reset_bosses", () => assists.ResetsBossesOnLoad, on => assists.ResetsBossesOnLoad = on),
                Toggle("menu_hold_countdown", () => assists.CountdownHolds, on => assists.CountdownHolds = on),
                new(Words("menu_reveal_map"),
                    () => Words(assists.MapReveal switch { MapReveal.AsPlayed => "menu_off", MapReveal.Charted => "menu_reveal_public", _ => "menu_reveal_secret" }),
                    by => assists.MapReveal = (MapReveal)(((int)assists.MapReveal + by + 3) % 3)),

                // The clear time the ending takes, a tester's tool for reaching each of its endings (#4447).
                new(Words("menu_ending_time"), () => PlayerSettings.EndingTime.In(settings) is { } minutes ? $"{minutes / 60}.{minutes % 60:00}" : Words("menu_off"), StepEndingTime),

                // The glitch beams, each switched on here, no more than one at a time (#4585).
                .. GlitchBeams.All.Select(glitch => Toggle(glitch.Words, () => GlitchBeams.IsOn(Session.Player.Inventory, glitch.Beams),
                    on => GlitchBeams.Switch(Session.Player.Inventory, glitch.Beams, on))),
            ], subheading: _room.Length > 0 ? _room : null),
            Page(GamepadPage,
            [
                Level("menu_deadzone", PlayerSettings.Deadzone),
                Level("menu_diagonal", PlayerSettings.Diagonal),
                Flag("menu_background_input", PlayerSettings.BackgroundInput),

                // A layout of the player's own for a controller Godot reads wrongly, made on Windows alone (#4753).
                .. (OptionsRow[])(Godot.OS.GetName() == "Windows" ? [Opener(AdvancedPage)] : []),

                // What the face buttons of the controller held are labelled, which the glyphs show and the menus confirm
                // by; shown while a controller is connected, last, its glyphs in a line under it.
                .. (OptionsRow[])(HeldController() is { } held ? [FaceLabelsRow(held)] : []),
            ], within: ControlsPage, values: ControlsValueX),
            .. TouchPages(),
            Page(MappingPage,
            [
                .. ButtonMapping.Rows(PlayerSettings.ControlStyle.In(settings))
                    .Select(row => new OptionsRow(Words(row.Words), () => _binding == row.Action ? Waiting : Mapping().ButtonOf(row.Action), Binds: row.Action)),
                new(Words("menu_reset_to_default"), () => "", OnConfirm: () => Mapping().Reset()),
            ], within: ControlsPage, values: MappingValueX),

            // What the Advanced page says until CONTINUE is chosen is the owner's (#4753).
            Page(AdvancedPage,
            [
                new(Words("menu_continue"), () => "", OnConfirm: BeginSetup),
            ], within: GamepadPage, notice: _setup?.Saying(Session.Text) ?? Words("menu_advanced_notice"), leftBy: Words("menu_exit")),
            FilterPageOf(),
        ];
    }

    /// <summary>
    /// On a computer, the rows of the window (#4446): its RESOLUTION, held while it fills the screen, and FULL SCREEN.
    /// They are the machine's, as the buttons are: set in the home layer, over play too, and kept with the options.
    /// </summary>
    private OptionsRow[] WindowRows()
    {
        if (!GameLoop.WindowIsSettable)
            return [];
        LayeredSettings settings = Session.Settings;
        return
        [
            // The shape holds in full screen too (#4645); the size there is the screen's own.
            new(Words("menu_aspect_ratio"), () => PlayerSettings.AspectRatio.In(settings),
                by => SetMachine(() => PlayerSettings.AspectRatio.Step(settings, Session.Options.Settings, by))),
            new(Words("menu_resolution"), () => PlayerSettings.ResolutionOf(settings).In(settings),
                by => SetMachine(() => PlayerSettings.ResolutionOf(settings).Step(settings, Session.Options.Settings, by)),
                () => PlayerSettings.FullScreen.In(settings)),
            Toggle("menu_full_screen", () => PlayerSettings.FullScreen.In(settings),
                on => SetMachine(() => PlayerSettings.FullScreen.Set(Session.Options.Settings, on))),
        ];
    }

    /// <summary>
    /// In an exported game on a computer, the rows of its renderer: RENDERER, what the game is drawn with from its
    /// next start, and under it IN USE, what it is drawn with now, Godot's own fallbacks taken. The machine's, as the
    /// window's rows are.
    /// </summary>
    private OptionsRow[] RendererRows()
    {
        if (!Renderer.AreChosen)
            return [];
        LayeredSettings settings = Session.Settings;

        // A renderer chosen other than the one the game started with is drawn with from its next start: while one is,
        // the page says so, and RESTART starts the game again with it.
        OptionsRow[] restart = RendererAwaitsStart() ? [new(Words("menu_restart"), () => "", OnConfirm: StartAgain, Sub: true)] : [];
        return
        [
            new(Words("menu_renderer"), () => ChoiceWords(PlayerSettings.RendererChoice, PlayerSettings.RendererChoice.In(settings)),
                by =>
                {
                    SetMachine(() => PlayerSettings.StepRenderer(settings, Session.Options.Settings, by));
                    ShowPage(_page, _row);
                }),
            new(Words("menu_in_use"), () => ChoiceWords(PlayerSettings.RendererChoice, PlayerSettings.NameOf(Renderer.Running)
                ?? throw new InvalidOperationException($"The game is drawn with {Renderer.Running}, which RENDERER names none of.")), Sub: true),
            .. restart,
        ];
    }

    /// <summary>Whether the renderer chosen is other than the one the game started with, and so is drawn with from its next start.</summary>
    private bool RendererAwaitsStart() => Renderer.AreChosen && Renderer.AwaitsStart(PlayerSettings.ChosenRenderer(Session.Settings));

    /// <summary>Keeps what was set, the options saved, and starts the game again, with the renderer chosen.</summary>
    private void StartAgain()
    {
        Keep();
        Session.Options.Save();
        Renderer.StartAgain();
    }

    /// <summary>
    /// On Android, the Touch page (#4814, #4841): the controls laid over play on a touch screen, TOUCH CONTROLS, on or off
    /// as they are now, their SCHEME, and the MAPPING of CLASSIC's buttons, held while the scheme is MODERN, which has none
    /// to map (#4840); and the page that maps them. They are the machine's, as the window's rows are.
    /// </summary>
    private OptionsPage[] TouchPages()
    {
        if (!Godot.OS.HasFeature("android"))
            return [];
        LayeredSettings settings = Session.Settings;
        return
        [
            Page(TouchPage,
            [
                Toggle("menu_touch_controls", () => PlayerSettings.TouchControlsShown(settings),
                    on => SetMachine(() => PlayerSettings.TouchControls.Set(Session.Options.Settings, on))),
                new(Words("menu_scheme"), () => ChoiceWords(PlayerSettings.TouchScheme, PlayerSettings.TouchScheme.In(settings)),
                    by => SetMachine(() => PlayerSettings.TouchScheme.Step(settings, Session.Options.Settings, by))),
                Opener(TouchMappingPage, MappingPage) with { Locked = () => PlayerSettings.TouchScheme.In(settings) == TouchOverlay.Modern },
            ], within: ControlsPage, values: ControlsValueX),
            .. TouchMappingPages(),
        ];
    }

    /// <summary>CLASSIC's buttons laid over play that may be mapped, each by the name of its words and the cartridge's control it stands for.</summary>
    private static readonly (string Words, string Control)[] TouchButtons =
    [
        (TouchOverlay.ButtonWords(Controls.A), Controls.A), (TouchOverlay.ButtonWords(Controls.B), Controls.B),
        (TouchOverlay.ButtonWords(Controls.X), Controls.X), (TouchOverlay.ButtonWords(Controls.Y), Controls.Y),
        (TouchOverlay.ButtonWords(Controls.L), Controls.L), (TouchOverlay.ButtonWords(Controls.R), Controls.R),
        (TouchOverlay.ButtonWords(Controls.Select), Controls.Select),
    ];

    /// <summary>
    /// On Android, the page that maps CLASSIC's buttons laid over play (#4814): each button's row steps through the actions
    /// the Mapping page offers but the directions, and RESET TO DEFAULT puts each back on what the player has on its
    /// control. The machine's, as the buttons are.
    /// </summary>
    private OptionsPage[] TouchMappingPages()
    {
        if (!Godot.OS.HasFeature("android"))
            return [];
        LayeredSettings settings = Session.Settings;
        (string Words, GameAction Action)[] choices = [.. ButtonMapping.Rows(PlayerSettings.ControlStyle.Choices[0]).Where(row => !GameAction.Directions.Contains(row.Action))];
        int At(string control) => Array.FindIndex(choices, choice => choice.Action == PlayerSettings.TouchActionOf(settings, Session.Options, control));
        return
        [
            Page(TouchMappingPage,
            [
                .. TouchButtons.Select(button => new OptionsRow(Words(button.Words), () => Words(At(button.Control) is var at and >= 0 ? choices[at].Words : "menu_none"),
                    by => SetMachine(() => Session.Options.Settings[PlayerSettings.TouchMappingName(button.Control)] =
                        choices[(((Math.Max(0, At(button.Control)) + by) % choices.Length) + choices.Length) % choices.Length].Action.Name))),
                new(Words("menu_reset_to_default"), () => "", OnConfirm: () => SetMachine(() =>
                {
                    foreach ((_, string control) in TouchButtons)
                        Session.Options.Settings.Remove(PlayerSettings.TouchMappingName(control));
                })),
            ], within: TouchPage, values: TouchMappingValueX),
        ];
    }

    /// <summary>Where the Touch Mapping page's list stands its actions across: clear of SELECT, the longest of them, SELECT SUPER, ending within the screen.</summary>
    private const int TouchMappingValueX = 120;

    /// <summary>Sets a setting of the machine's, as the window's are, noting that the options are to be kept.</summary>
    private void SetMachine(Action set)
    {
        set();
        _machineChanged = true;
    }

    /// <summary>
    /// The Filter page (#4927): SEARCH, what the list is narrowed to, which confirm asks for; then a row for each preset
    /// the mods give whose place holds it, in the order they are listed, or NONE where there is none. Pressing a preset
    /// chooses it, and pressing the one chosen again turns the filter off; the one chosen shows ON after its name, or
    /// CAN'T USE where it cannot be drawn. The page opens on the one chosen.
    /// </summary>
    private OptionsPage FilterPageOf()
    {
        HashSet<string> shared = [.. Presets.GroupBy(FilterPresets.NameOf, StringComparer.OrdinalIgnoreCase).Where(alike => alike.Count() > 1).Select(alike => alike.Key)];
        OptionsRow[] presets = [.. Presets.Where(preset => preset.Contains(_presetSearch, StringComparison.OrdinalIgnoreCase))
            .Select(preset => PresetRow(preset, shared.Contains(FilterPresets.NameOf(preset))))];
        OptionsRow[] rows =
        [
            new(Words("menu_search"), () => Fitted(_presetSearch.ToUpperInvariant()), OnConfirm: AskPresetSearch),
            .. presets.Length > 0 ? presets : [new OptionsRow(Words("menu_none"), () => "")],
        ];
        return Page(FilterPage, rows, within: GraphicsPage, valuesFollowNames: true,
            opensAt: () => Math.Max(0, Array.FindIndex(rows, row => row.IsOn?.Invoke() == true))) with { Names = FilterNameX };
    }

    /// <summary>The presets the mods give, read once.</summary>
    private IReadOnlyList<string> Presets => _presets ??= FilterPresets.All(Session.Content);

    /// <summary>
    /// The Filter page's row of <paramref name="preset"/>: named by its own name, and where another preset has the same
    /// one (<paramref name="nameShared"/>), by its folder's own name before it (<c>crt/crt-royale</c>); any press chooses
    /// it, or turns the filter off where it is the one chosen.
    /// </summary>
    private OptionsRow PresetRow(string preset, bool nameShared)
    {
        bool Chosen() => PlayerSettings.Filter.In(Session.Settings) == preset;
        string folder = FilterPresets.FolderOf(preset);
        string name = !nameShared || folder.Length == 0 ? FilterPresets.NameOf(preset) : $"{folder[(folder.LastIndexOf('/') + 1)..]}/{FilterPresets.NameOf(preset)}";
        return new(Fitted(name), () => Chosen() ? FilterStatus() : "", _ => PlayerSettings.Filter.Set(_writes, Chosen() ? null : preset), IsOn: Chosen);
    }

    /// <summary>Whether the picture is drawn through the preset chosen: ON, or CAN'T USE when it cannot be.</summary>
    private string FilterStatus() => Words(Session.Service<ShownSettings>().Filter(Session) is not null ? "menu_on" : "menu_cant_use");

    /// <summary>As much of a name as fits on the Filter page.</summary>
    private static string Fitted(string name) => name.Length <= FilterNameLetters ? name : name[..FilterNameLetters];

    /// <summary>
    /// Asks for what the Filter page's list is narrowed to, typed in a strip at the screen's foot: the list narrows as it
    /// is typed; enter keeps it, cancel puts back what it was. While it is asked for, the menu takes no presses.
    /// </summary>
    private void AskPresetSearch()
    {
        string before = _presetSearch;
        var layer = _searchLayer = new ScreenLayer { Name = "Search", Layer = 40 };
        AddChild(layer);
        layer.AddChild(new Godot.ColorRect
        {
            Name = "Strip", Color = Godot.Colors.Black, Position = new Godot.Vector2(0, SearchY), Size = new Godot.Vector2(OptionsMenuLook.ScreenWidth, SearchHeight),
            MouseFilter = Godot.Control.MouseFilterEnum.Ignore,
        });
        Godot.LineEdit entry = OptionsMenuLook.Entry("Entry", OptionsMenuLook.NameX / 2, SearchY + 2, OptionsMenuLook.ScreenWidth - OptionsMenuLook.NameX);
        entry.Text = _presetSearch.ToUpperInvariant();
        entry.CaretColumn = entry.Text.Length;
        entry.TextChanged += typed => Narrow(typed);
        entry.TextSubmitted += typed =>
        {
            PutSearchAway();
            Narrow(typed);
        };
        entry.GuiInput += pressed =>
        {
            if (!pressed.IsActionPressed("ui_cancel"))
                return;
            PutSearchAway();
            Narrow(before);
        };
        layer.AddChild(entry);
        entry.GrabFocus();
    }

    /// <summary>Narrows the Filter page's list to the presets whose place holds <paramref name="typed"/>, the cursor on SEARCH.</summary>
    private void Narrow(string typed)
    {
        _presetSearch = typed.Trim();
        ShowPage(_page, 0);
    }

    private void PutSearchAway()
    {
        _searchLayer?.QueueFree();
        _searchLayer = null;
    }

    private ButtonMapping Mapping() => _mapping ?? throw NotShown();

    /// <summary>Where the page named <paramref name="name"/> lies among the pages.</summary>
    private int PageNamed(string name)
    {
        int at = Array.FindIndex(_pages, page => page.Name == name);
        return at >= 0 ? at : throw new InvalidOperationException($"The options menu has no page \"{name}\".");
    }

    /// <summary>
    /// Goes back from the page shown to the one it was opened from, the cursor on the row that opened it, or on the row
    /// whose change asked on it.
    /// </summary>
    private void Back()
    {
        OptionsPage shown = _pages[_page];
        int parent = PageNamed(shown.Within ?? throw new InvalidOperationException("The first page has no page to go back to."));
        int row = _askedFrom ?? Array.FindIndex(_pages[parent].Rows, row => row.Opens == shown.Name);
        _askedFrom = null;
        ShowPage(parent, row);
    }

    /// <summary>
    /// TAS SYNC, ON or OFF: switched off at once; switched on only once the player has read on its own page what it does
    /// and why, and confirmed there (#4828). A player once switched it on unknowing and found AUTO RUN doing nothing (#4825).
    /// </summary>
    private OptionsRow TasSyncRow() => Toggle("menu_tas_sync", () => PlayerSettings.TasSync.In(Session.Settings), on =>
    {
        if (!on)
        {
            PlayerSettings.TasSync.Set(_writes, false);
            return;
        }

        int asking = _row;
        ShowPage(PageNamed(TasSyncPage));
        _askedFrom = asking;
    });

    /// <summary>TAS SYNC confirmed: switched on, and back to its row.</summary>
    private void TurnTasSyncOn()
    {
        PlayerSettings.TasSync.Set(_writes, true);
        ShownSettings.Apply(Session);
        Back();
    }

    /// <summary>Whether the lights are off, which holds the darkness at none and the 3D effects off (#4517).</summary>
    private bool LightsOff() => !PlayerSettings.Lights.In(Session.Settings);

    /// <summary>
    /// A row, named by the words named <paramref name="name"/>, for one of the settings that is on or off: any step changes
    /// it to the other, in the layer this menu sets.
    /// </summary>
    private OptionsRow Flag(string name, FlagSetting setting) => Toggle(name, () => setting.In(Session.Settings), on => setting.Set(_writes, on));

    /// <summary>
    /// A row, named by the words named <paramref name="name"/>, for an option that changes play, which TAS SYNC sets aside (<see cref="CartridgePlay"/>): while play is held
    /// to the cartridge's it is held, and shows OFF, as it does nothing then whatever it is set to (#4825).
    /// </summary>
    private OptionsRow PlayFlag(string name, FlagSetting setting) =>
        Toggle(name, () => CartridgePlay.Allows(Session, setting), on => setting.Set(_writes, on)) with { Locked = HeldToCartridge };

    /// <summary>Whether play is held to the cartridge's now, TAS SYNC setting aside the options that change it.</summary>
    private bool HeldToCartridge() => CartridgePlay.Holds(Session);

    /// <summary>The controller the player holds (<see cref="Controllers.Held"/>); none with none connected.</summary>
    private static int? HeldController() => Controllers.Held;

    /// <summary>
    /// The row of what the face buttons of the kind of controller held are labelled, kept as it is stepped: the one held
    /// as it is shown or stepped, or <paramref name="controller"/>, held as the page was made, once none is.
    /// </summary>
    private OptionsRow FaceLabelsRow(int controller)
    {
        int Now() => Controllers.Held ?? controller;
        string Id() => ControllerInput.IdOf(Now());
        return new(Words("menu_face_buttons"), () => Words($"menu_face_buttons_{Session.Options.ChosenLabels(Id()).ToString().ToLowerInvariant()}"), by =>
        {
            Session.Options.Label(Id(), FaceButtons.Step(Session.Options.ChosenLabels(Id()), by));
            Session.Options.Save();
        }, Glyphs: () => FaceButtons.GlyphsOf(ControllerInput.LabelsOf(Session.Options, Now())));
    }

    /// <summary>Begins making a layout for a controller, the Advanced page saying what it asks for.</summary>
    private void BeginSetup()
    {
        // With no controller to ask there is nothing to lay out, and the page stays as it is.
        var setup = new ControllerSetup(Session.Options);
        _setup = setup.IsDone ? null : setup;
        ShowPage(_page, _row);
    }

    /// <summary>
    /// A row, named by the words named <paramref name="name"/>, for one of the settings that is a level: each step moves it a
    /// step up or down, in the layer this menu sets.
    /// </summary>
    private OptionsRow Level(string name, LevelSetting setting) =>
        new(Words(name), () => $"{setting.In(Session.Settings)}", by => setting.Set(_writes, setting.In(Session.Settings) + by * setting.Step),
            Level: () => setting.Share(Session.Settings));

    /// <summary>A row, named by the words named <paramref name="name"/>, that is on or off: any step changes it to the other.</summary>
    private OptionsRow Toggle(string name, Func<bool> isOn, Action<bool> set) =>
        new(Words(name), () => OnOff(isOn()), _ => set(!isOn()), IsOn: isOn);

    /// <summary>ON or OFF, in the game's words.</summary>
    private string OnOff(bool on) => Words(on ? "menu_on" : "menu_off");

    /// <summary>
    /// The words a choice of <paramref name="setting"/> is shown by: those named for the setting and the choice, as
    /// <c>menu_control_style_classic</c>. The choice is written in the settings by its own name, whatever the language.
    /// </summary>
    private string ChoiceWords(ChoiceSetting setting, string choice) => Words($"menu_{setting.Name}_{choice.ToLowerInvariant()}");

    /// <summary>The ending's time one step on or back: off, then from nothing up by the hour, and round again.</summary>
    private void StepEndingTime(int by)
    {
        int steps = EndingMost / EndingStep + 2;
        int at = PlayerSettings.EndingTime.In(Session.Settings) is { } minutes ? minutes / EndingStep + 1 : 0;
        at = (at + by + steps) % steps;
        PlayerSettings.EndingTime.Set(_writes, at == 0 ? null : (at - 1) * EndingStep);
    }

    /// <summary>
    /// The rows of the page shown, and under them the row it is left by where it has one: every page but the first over
    /// play, which leaves by the pause screen's bar or its own QUIT TO TITLE instead (#4464); EXIT on the first page at
    /// home, BACK on the others and on the debug page shown alone. It goes in the group of the row above it.
    /// </summary>
    private OptionsRow[] Rows
    {
        get
        {
            OptionsRow[] rows = _pages[_page].Rows;
            if (!AtHomeScreen && _page == 0 && !_debugOnly)
                return rows;
            string leave = _pages[_page].LeftBy ?? Words(_page == 0 && !_debugOnly ? "menu_exit" : "menu_back");
            return [.. rows, new OptionsRow(leave, () => "", Group: rows.Length > 0 ? rows[^1].Group : null, Leaves: true)];
        }
    }

    /// <summary>Shows <paramref name="page"/>, the cursor on <paramref name="row"/>.</summary>
    private void ShowPage(int page, int row = 0)
    {
        // The pages are made again as the settings now stand: the Mapping page's rows go by the control style.
        _pages = Pages();
        _page = page;
        if (_pages[page].Rows.Any(each => each.Binds is not null))
            Mapping().BeginTaking();
        _row = row;
        (_look ?? throw NotShown()).Show(_pages[page], Rows, row);
    }

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        // What is held is noted for Samus, who plays none of these updates, as on the pause screen.
        if (!AtHomeScreen)
            Session.Player.NoteHeld(input);
        IOptionsLook look = _look ?? throw NotShown();
        look.Step(_row);
        if (_fade is { } fade && !fade.IsDone)
        {
            fade.Step();
            if (!fade.IsDone || _afterFade is not { } then)
                return this;
            _afterFade = null;
            return then() ?? this;
        }

        // A layout being made for a controller takes every update until it is made, and every press is the controller's
        // (#4753); the page says what it asks for as it goes on.
        // While the Filter page's search is typed, every press is the typing's (#4927).
        if (_searchLayer is not null)
            return this;

        if (_setup is { } setup)
        {
            if (setup.Step())
            {
                if (setup.IsDone)
                    _setup = null;
                ShowPage(_page, _row);
            }

            return this;
        }

        // A Mapping row confirmed takes the next button pressed, the menus' directions too, which can be given to
        // actions of play (#4747); Start stops it waiting.
        ButtonMapping mapping = Mapping();
        mapping.NoteDevice(input);
        OptionsRow[] shown = Rows;
        if (_binding is { } binding)
        {
            if (input.WasPressed(GameAction.Pause))
                _binding = null;
            else if (mapping.Pressed(input) is { } pressed && mapping.Bind(binding, pressed))
            {
                _binding = null;
                Sound(menu => menu.SelectSound);
            }

            look.ShowValues();
            return this;
        }

        // Laid over a screen it is a page of, Start fades it out and goes on to play, not back to that screen (#4571).
        if (_over is IPageRing leaving && (input.WasPressed(GameAction.Pause) || leaving.LeavesFromOptions(input)))
        {
            Keep();
            FadeOutAsOptions();
            _afterFade = leaving.ResumesPlayFromOptions;
            return this;
        }
        // As a page of the pause screen, item select leaves nothing, as it turns no other page of the ring. It turned back
        // to the map, and with item select mapped to the confirm button, confirming a row did too.
        if (!AtHomeScreen && Ring is null && (input.WasPressed(GameAction.Pause) || Actions.AsksItemSelectInMenu(input)))
            return Leave();

        // Laid over a screen it is a page of, that screen's own buttons turn from it to its other pages.
        if (Ring is { } ring && ring.TurnsFromOptions(input) is { } forward)
        {
            Keep();
            return TurnAway(ring, forward);
        }
        // Cancel goes back a page; on the first, it leaves, but for a page of the pause screen, which cancel does not
        // leave while the game is paused (the owner's, 2026-12-08: "B doesn't leave menus when in the pause state", #4752).
        if (input.AsksBack && (_page != 0 || Ring is null))
        {
            Sound(menu => menu.SelectSound);
            if (_page != 0)
            {
                Back();
                return this;
            }

            return Leave();
        }

        // The pointer marks the row it moves onto, and the setting its wheel turns over; a press there confirms it too.
        int? over = look.RowAt(input.Pointer);
        bool wheelSteps = input.Pointer.Wheel != 0 && over is { } turned && shown[turned].Steps;
        (int? pointed, bool taken) = input.Pointer.Asks(over);
        if ((wheelSteps ? over : pointed) is { } marked && marked != _row)
        {
            MoveTo(marked);
            if (!taken && !wheelSteps)
                return this;
        }

        // A tap flashes what it takes, and takes it once the flash has played (#4838).
        taken = _tapTake.Taken(taken, input.Pointer.Tapped, () => look.Flash(_row));

        // Up wins when both are pressed, as in the options. The wheel off a setting moves through a page with more rows
        // than show, as they do.
        int move = input.WasAsked(GameAction.MenuUp) ? shown.Length - 1 : input.WasAsked(GameAction.MenuDown) ? 1 : 0;
        if (move == 0 && !wheelSteps && input.Pointer.Wheel != 0 && look.Scrolls)
            move = input.Pointer.Wheel < 0 ? shown.Length - 1 : 1;
        if (move != 0 && !taken && !wheelSteps)
        {
            MoveTo((_row + move) % shown.Length);
            return this;
        }

        // At home, pause confirms, as on the cartridge's menus. The wheel down steps a setting as right does, up as left.
        bool confirm = taken || input.WasPressed(GameAction.Confirm) || (AtHomeScreen && input.WasPressed(GameAction.Pause));
        int by = confirm || input.WasAsked(GameAction.MenuRight) ? 1 : input.WasAsked(GameAction.MenuLeft) ? -1
            : wheelSteps ? Math.Sign(input.Pointer.Wheel) : 0;
        if (by == 0)
            return this;
        OptionsRow row = shown[_row];

        // A row held as it is, for now, does nothing, whatever it would do (#4840).
        if (row.Locked?.Invoke() == true)
            return this;
        if (row.Binds is { } binds)
        {
            if (!confirm)
                return this;
            Sound(menu => menu.SelectSound);
            _binding = binds;
            mapping.BeginTaking();
            look.ShowValues();
            return this;
        }

        if (row.Leaves)
        {
            if (!confirm)
                return this;
            Sound(menu => menu.SelectSound);
            if (_page != 0)
            {
                Back();
                return this;
            }

            return Leave();
        }

        if (row.Opens is { } page)
        {
            if (!confirm)
                return this;
            Sound(menu => menu.SelectSound);
            int opened = PageNamed(page);
            ShowPage(opened, _pages[opened].OpensAt?.Invoke() ?? 0);
            return this;
        }

        if (row.OnConfirm is { } act)
        {
            if (!confirm)
                return this;
            Sound(menu => menu.SelectSound);
            act();
            look.ShowValues();
            return this;
        }

        if (row.Locked?.Invoke() == true || row.Changes is not { } changes)
            return this;
        changes(by);

        // A look changed shows changed at once, over the paused game too.
        ShownSettings.Apply(Session);
        Sound(menu => menu.SelectSound);
        look.ShowValues();
        return this;
    }

    /// <summary>
    /// Keeps what was set and leaves: over play, gives the full inventory if it was switched on here and hands back to
    /// what the menu was laid over, as a page of it turned back to the page beneath; at home, fades out to the home
    /// screen.
    /// </summary>
    private GameMode Leave()
    {
        Keep();
        if (AtHomeScreen)
        {
            Session.Options.Save();
            FadeOutAsOptions();
            _afterFade = static () => new TitleMode(TitleMode.Beginning.FromOptions);
            return this;
        }

        if (Ring is { } ring)
            return TurnAway(ring, forward: null);
        return _over ?? throw NotShown();
    }

    /// <summary>
    /// Keeps what was set, as leaving does, and fades out to the title, as a game over that is not continued goes to it.
    /// </summary>
    private void LeaveForTitle()
    {
        Keep();
        FadeOutAsOptions();
        _afterFade = static () => new TitleMode();
    }

    /// <summary>
    /// Keeps what was set: the tester's settings saved, and over play, the game's settings kept with its save and the
    /// full inventory given if it was switched on here.
    /// </summary>
    private void Keep()
    {
        TesterAssists assists = TesterAssists.Of(Session);
        assists.Save();

        // Buttons bound and the window set over play are kept as they are at home: they are the machine's, not the game's.
        if (!AtHomeScreen && (_mapping is { Changed: true } || _machineChanged))
            Session.Options.Save();

        // The game's settings set over play are kept with its save as the menu is left, and only then: going back to
        // the save, as a death does, keeps them (#4506). A game not saved yet has no save to keep them with; its first
        // save writes them with the rest of it (#4561).
        if (!AtHomeScreen && Session.Saves.Has(Session.Slot))
            Session.Saves.KeepSettings(Session.Slot, Session.GameLayer);
        if (!AtHomeScreen && assists.Settings.GrantsAllEquipment && !_grantedAtEntry)
            TesterAssists.GrantEquipment(Session);
    }

    /// <summary>Moves the cursor onto <paramref name="row"/>, with the sound of it moving.</summary>
    private void MoveTo(int row)
    {
        _row = row;
        Sound(menu => menu.MoveSound);
        (_look ?? throw NotShown()).Choose(row);
    }

    private void Sound(Func<OptionsMenuData, string> sound) => Session.Sounds.Request(sound(_data ?? throw NotShown()), channel: "menu");

    private static InvalidOperationException NotShown() => new("The options menu has not been shown.");
}
