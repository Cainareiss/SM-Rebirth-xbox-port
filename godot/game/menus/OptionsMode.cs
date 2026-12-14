using Engine.Actors.Components;
using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Ui;
using Godot;

namespace Game.Menus;

/// <summary>
/// The cartridge's options (OPTION MODE), come to from the choice of saved game where play is held to the cartridge's
/// (<see cref="Game.Settings.CartridgePlay.Holds"/>); otherwise the game starts with no stop here, and these settings are
/// on the options menu (#4460). Its first page starts the game, changes the language of the game's words, and leads to
/// the page of buttons and the page of special settings; a missile points at the row chosen. The page of buttons lists
/// each action of play with what it is bound to: with the mark on an action's row, the next button pressed becomes that
/// action's, by the <see cref="ButtonMapping"/>; its last two rows leave the page and put the standard buttons back.
/// The page of special settings shows ICON CANCEL and MOONWALK, and confirming one changes it. The language and the
/// special settings are the player's settings, one set shared by every game (#4647), kept as they change. Cancelling
/// on the first page goes back to the choice of saved game. Leaving saves the buttons. The pointer marks the row it moves
/// onto and confirms the one it presses, but for an action's row, whose button it cannot be; its wheel changes a special
/// setting it is over; and it goes back as cancel does (#4627).
/// </summary>
/// <remarks>
/// Its data names its "backdrop" colour and "background" picture, with how many columns at each side of it show only
/// stars ("background_stars_width", shown again beyond the sides of a wide screen); under "headings" the heading of each page
/// ("primary", "controller", "special"), each a "picture" and the "x" and "y" of its corner; the picture of its
/// first page ("primary"); under "special", the picture of the page
/// of special settings in each of the cartridge's two languages, which a language's file says it is built on; under
/// "languages", for each of those, what is laid over the first page while it is the one chosen; under "toggles",
/// for each of those and each special setting, what is laid over the special page while it is "on" and while it is
/// "off"; the special settings in the order of the page's rows, by the names of their settings ("special_rows"); under "places" the cursor beside
/// each row ("cursor_start_game", "cursor_english_text", "cursor_japanese_text", "cursor_controller_settings",
/// "cursor_special_settings", "cursor_special_" and a toggle's name, "cursor_special_exit"); the picture of its
/// page of buttons in each of those ("controller"), which has that page's heading and the words of its rows, with
/// the cursor's place beside each of its rows from the top ("button_rows": an action a row, then the way out, then
/// the row that puts the standard buttons back) and where on each action's row the button bound to it is named
/// ("button_names"); how far that page scrolls up to show its last two rows and how far an update ("buttons_scroll",
/// "buttons_scroll_step"); the sounds of the cursor moving and of a row confirmed ("move_sound", "select_sound"); the
/// updates it holds black as it is come to before it fades in ("entry_black_updates"); the levels of brightness its
/// fades go through, a level an update ("fade_levels"); and the timeline "cursor". A bound button is named in the
/// game's font: the cartridge has pictures only of its own controller's buttons. An action has one button on that
/// page: the one pressed for it, or, of its standard key and controller's button, the one of the device the player
/// is on.
/// </remarks>
public partial class OptionsMode : GameMode
{
    /// <summary>The rows of the cartridge's first page, from the top.</summary>
    private static readonly string[] PrimaryRows = ["start_game", "english_text", "japanese_text", "controller_settings", "special_settings"];

    /// <summary>The pages of the options.</summary>
    private enum Page
    {
        /// <summary>The first page.</summary>
        Primary,

        /// <summary>The list of each action's button.</summary>
        Buttons,

        /// <summary>The special settings.</summary>
        Special,
    }

    private readonly List<string> _specialRows = [];
    private OptionsMenuData? _data;
    private Sprite2D? _pagePicture;

    /// <summary>A take a tap asked for, waiting out its flash (#4838).</summary>
    private readonly TapTake _tapTake = new();
    private Sprite2D? _heading;
    private Node2D? _laidOver;
    private CinematicSprite? _cursor;
    private ScreenFade? _fade;
    private Func<GameMode?>? _afterFade;
    private Page _page;
    private int _row;
    private ButtonMapping? _mapping;

    /// <summary>
    /// How far the page of buttons is scrolled up, in pixels, and how far it is on its way to being: all the way while
    /// the cursor is on its last two rows, which lie below the screen otherwise. The cursor is not shown while it moves.
    /// </summary>
    private int _buttonsScroll, _buttonsScrollTo;

    /// <summary>Where the heading's top lies while the page is not scrolled.</summary>
    private int _headingY;
    private int _blackUpdates;
    private int _levels;
    private bool _starting;
    private bool _cursorHidden;

    /// <summary>The data file of what it shows.</summary>
    [Export(PropertyHint.File)]
    public string DataFile { get; set; } = "menus/options.json";

    /// <summary>
    /// The actions of play, in the order of the page's rows (<see cref="Data.Actions.Play"/>). No two of them are on one
    /// control: putting one on a control another is on swaps the two, as the cartridge's page does with its seven.
    /// </summary>
    private static IReadOnlyList<string> PlayActions => [.. Data.Actions.Play.Select(action => action.Name)];

    /// <inheritdoc/>
    protected override void Enter()
    {
        _data = new OptionsMenuData();
        Session.Content.ReadData(DataFile, _data.Deserialize);
        _specialRows.AddRange(_data.SpecialRows);
        var layer = new ScreenLayer { Name = "Screen", Layer = 10 };
        AddChild(layer);
        var backdrop = new ScreenCover { Name = "Backdrop", Color = new Color(_data.Backdrop) };
        layer.AddChild(backdrop);
        // Space reaches on across the wide screen, the stars beside the planet mirrored beyond the standard one's sides (#4435).
        layer.AddChild(new WidePicture
        {
            Name = "Background", Centered = false, Texture = Session.Content.LoadTexture(_data.Background),
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest, RepeatedBeyond = SidesBeyond.Left | SidesBeyond.Right, RepeatedWidth = _data.BackgroundStarsWidth,
        });
        _pagePicture = new Sprite2D { Name = "Page", Centered = false, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        layer.AddChild(_pagePicture);
        _laidOver = new Node2D { Name = "LaidOver" };
        layer.AddChild(_laidOver);
        _heading = new Sprite2D { Name = "Heading", Centered = false, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        layer.AddChild(_heading);
        _cursor = CinematicSprite.Of(Session.Content, ContentLibrary.Made(DataFile, () => TimelineSet.From(DataFile, _data.Timelines)).Get("cursor"), PixelPosition.Origin);
        _cursor.Name = "Cursor";
        _cursor.Visible = false;
        layer.AddChild(_cursor);
        _fade = new ScreenFade { Name = "Fade", Layer = 20 };
        AddChild(_fade);
        _mapping = new ButtonMapping(Session, keepsMenuDirections: true);
        Show(Page.Primary);
        // Its fades go a level of brightness an update, by the engine's own stepped fade.
        _levels = _data.FadeLevels;
        _fade.Levels = _levels;
        _fade.FadeIn(_levels);
    }

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        // Every update of the old options draws a random number before anything else of it.
        Session.OpenUpdate();
        GameMode next = Play(input);
        (_cursor ?? throw NotShown()).Visible = CursorShows;
        return next;
    }

    /// <summary>
    /// Whether the cursor shows as the update ends: as in the old game, not while the screen holds black as it is come
    /// to, while a page turns, or as a game starts.
    /// </summary>
    private bool CursorShows => (_page != Page.Buttons || _buttonsScroll == _buttonsScrollTo) && _blackUpdates >= ScreenData().EntryBlackUpdates && !_starting && !_cursorHidden;

    /// <summary>Plays one update of the options, and says the mode to go to.</summary>
    private GameMode Play(GameInput input)
    {
        CinematicSprite cursor = _cursor ?? throw NotShown();

        // Which device the player is on is whichever they last pressed a key or a button of.
        Mapping().NoteDevice(input);

        // As the old game's options are come to, they hold black a few updates before fading in, the cursor still on
        // the first of them.
        if (_blackUpdates < ScreenData().EntryBlackUpdates)
        {
            if (_blackUpdates++ > 0)
                cursor.Step();
            return this;
        }

        cursor.Step();
        if (_starting)
        {
            Session.Options.Save();
            // A game saved where the map marks nothing (at Ceres) is loaded with no map shown; with no game saved a
            // new one begins, its first update the next, as the cartridge's opening plays from the update after.
            return GameLoad.OfChosen(Session);
        }

        if (_afterFade is { } then)
        {
            StepFade();
            if (!FadeDone)
                return this;
            _afterFade = null;
            if (then() is { } next)
                return next;
            (_fade ?? throw NotShown()).FadeIn(_levels);
            return this;
        }

        if (!FadeDone)
        {
            StepFade();

            // A page turned shows its cursor again once it has faded in.
            _cursorHidden &= !FadeDone;
            return this;
        }

        switch (_page)
        {
            case Page.Primary:
                StepPrimary(input);
                break;
            case Page.Buttons:
                StepButtons(input);
                break;
            case Page.Special:
                StepSpecial(input);
                break;
            default:
                throw new InvalidOperationException($"The options have no page {_page}.");
        }

        return this;
    }

    /// <summary>Moves on the first page.</summary>
    private void StepPrimary(GameInput input)
    {
        (int? pointed, bool taken) = Pointed(input);
        if (pointed is { } row && row != _row)
            MoveTo(row);
        else if (!taken && MovesRow(input, PrimaryRows.Length))
            PlaceCursor();
        if (input.AsksBack)
        {
            // The cursor stays on going back to the choice of saved game, as in the old game.
            FadeOutTo(Leave, cursorShows: true);
            return;
        }

        if (!taken && !Confirms(input))
            return;
        Sound(menu => menu.SelectSound);
        switch (PrimaryRows[_row])
        {
            case "start_game":
                // As in the old game, a saved game the map shows starts on the next update with no fade, and shows
                // where it was saved before it starts. A new game, and a game the cartridge saved by itself on
                // arriving at Ceres or on leaving it, fades out first and starts on the update after the screen is
                // black.
                if (SaveMapMode.Shows(Session))
                    _starting = true;
                else
                    FadeOutTo(Start);
                break;
            case "english_text" or "japanese_text":
                // Either row changes the language to the next of the game's, and the cursor goes back to the top: with
                // the cartridge's two, to the other one (#4834).
                Settings.PlayerSettings.Language.Step(Session, Session.Options.Settings, 1);
                Session.Options.Save();
                Show(Page.Primary);
                break;
            case "controller_settings":
                FadeOutTo(() => Turn(Page.Buttons));
                break;
            default:
                FadeOutTo(() => Turn(Page.Special));
                break;
        }
    }

    /// <summary>
    /// Plays the page of buttons as the cartridge's: up and down move the mark; any other button newly pressed is
    /// heard; on an action's row it becomes that action's button, and on the last two rows the confirm button or
    /// Start leaves the page or puts the standard buttons back.
    /// </summary>
    private void StepButtons(GameInput input)
    {
        string? pressed = Mapping().Pressed(input);

        // On its way from one end to the other the page moves a step an update and takes nothing asked of it.
        if (_buttonsScroll != _buttonsScrollTo)
        {
            int step = ScreenData().ButtonsScrollStep;
            _buttonsScroll += _buttonsScrollTo > _buttonsScroll ? step : -step;
            ShowButtonsScroll();
            return;
        }

        // The pointer marks a row, and pressed on the last two leaves or puts the standard buttons back; an action's
        // row takes a button, which the pointer is not.
        (int? pointed, bool taken) = Pointed(input);
        if (pointed is { } row && row != _row)
        {
            MoveTo(row);
            if (!taken)
                return;
        }
        else if (!taken && MovesRow(input, PlayActions.Count + 2))
        {
            ScrollToRow();
            PlaceCursor();
            return;
        }

        if (taken)
        {
            if (_row < PlayActions.Count)
                return;
            Sound(menu => menu.SelectSound);
            LeaveOrReset();
            return;
        }

        if (pressed is null)
            return;
        Sound(menu => menu.SelectSound);
        if (_row < PlayActions.Count)
        {
            if (Mapping().Bind(Data.Actions.Play[_row], pressed))
                ShowButtons();
            return;
        }

        if (!input.WasPressed(GameAction.Confirm) && !input.WasPressed(GameAction.Pause))
            return;
        LeaveOrReset();
    }

    /// <summary>The page of buttons scrolls to show the row the cursor is on: the last two lie below the screen until it is scrolled up to them.</summary>
    private void ScrollToRow() => _buttonsScrollTo = _row >= PlayActions.Count ? ScreenData().ButtonsScroll : 0;

    /// <summary>Confirmed on the last two rows of the page of buttons: the first leaves the page, the second puts the standard buttons back.</summary>
    private void LeaveOrReset()
    {
        if (_row == PlayActions.Count)
        {
            FadeOutTo(() => Turn(Page.Primary));
            return;
        }

        // Each action goes back on the control a new file has it on, and the controls' standard buttons are put
        // back for the device the row was confirmed on.
        Mapping().Reset();
        ShowButtons();
    }

    /// <summary>Moves on the page of special settings.</summary>
    private void StepSpecial(GameInput input)
    {
        // The wheel over a special setting changes it, as left and right do, whether the pointer moved or not.
        int? over = RowOver(input.Pointer);
        bool wheelChanges = input.Pointer.Wheel != 0 && over is { } turned && turned < _specialRows.Count;
        (int? pointed, bool taken) = input.Pointer.Asks(over);
        if ((wheelChanges ? over : pointed) is { } marked && marked != _row)
            MoveTo(marked);
        else if (!taken && !wheelChanges && MovesRow(input, _specialRows.Count + 1))
            PlaceCursor();
        if (input.AsksBack)
        {
            Sound(menu => menu.SelectSound);
            FadeOutTo(() => Turn(Page.Primary));
            return;
        }

        if (!taken && !wheelChanges && !Confirms(input) && !input.WasAsked(GameAction.MenuLeft) && !input.WasAsked(GameAction.MenuRight))
            return;
        Sound(menu => menu.SelectSound);
        if (_row >= _specialRows.Count)
        {
            FadeOutTo(() => Turn(Page.Primary));
            return;
        }

        Settings.FlagSetting setting = SpecialSetting(_specialRows[_row]);
        setting.Set(Session.Options.Settings, !setting.In(Session.Settings));
        Session.Options.Save();
        int row = _row;
        Show(Page.Special);
        _row = row;
        PlaceCursor();
    }

    /// <summary>The special setting of a row of the special page, by its name.</summary>
    private static Settings.FlagSetting SpecialSetting(string name) =>
        new[] { Settings.PlayerSettings.IconCancel, Settings.PlayerSettings.Moonwalk }.SingleOrDefault(setting => setting.Name == name)
        ?? throw new InvalidDataException($"The options' special page has a row \"{name}\", which is no special setting.");

    /// <summary>Whether a choice is confirmed: by confirm or by the pause button, the cartridge's A or Start.</summary>
    private static bool Confirms(GameInput input) => input.WasPressed(GameAction.Confirm) || input.WasPressed(GameAction.Pause);

    /// <summary>
    /// The row the pointer asks for on the page shown: the row it marks, as it moves onto it or presses it, and whether
    /// it takes it (<see cref="Pointer.Asks"/>). Rows are found where the cursor stands beside them; the page of buttons's
    /// in its own picture, which moves up as it scrolls, its last two rows below the rest by as far as it scrolls.
    /// </summary>
    private (int? Marks, bool Takes) Pointed(GameInput input)
    {
        (int? marks, bool takes) = input.Pointer.Asks(RowOver(input.Pointer));

        // A tap flashes what it takes, and takes it once the flash has played (#4838).
        takes = _tapTake.Taken(takes, input.Pointer.Tapped, () =>
        {
            (CanvasItem layout, int[] rowsDown) = Rows();
            CursorRows.Flash(layout == _pagePicture ? layout : layout.GetParent(), rowsDown, marks ?? throw new InvalidOperationException("A tap took no row."));
        });
        return (marks, takes);
    }

    /// <summary>The row of the page shown that <paramref name="pointer"/> stands on, if any.</summary>
    private int? RowOver(Pointer pointer)
    {
        (CanvasItem layout, int[] rowsDown) = Rows();
        return CursorRows.At(layout == _pagePicture ? pointer.On(layout) : pointer.Beside(layout), rowsDown);
    }

    /// <summary>
    /// The page shown's rows: the item they are found by, and where they stand down it, top to bottom. The page of
    /// buttons's rows stand in its own picture, which moves up as it scrolls; the others' where the cursor stands beside
    /// them, in what it is placed in.
    /// </summary>
    private (CanvasItem Layout, int[] RowsDown) Rows()
    {
        var data = ScreenData();
        CinematicSprite cursor = _cursor ?? throw NotShown();
        return _page switch
        {
            Page.Buttons => (_pagePicture ?? throw NotShown(),
                [.. data.ButtonRows.Select((at, row) => at.Y + (row >= PlayActions.Count ? data.ButtonsScroll : 0))]),
            Page.Primary => (cursor, [.. PrimaryRows.Select(row => data.Places["cursor_" + row].Y)]),
            _ => (cursor, [.. _specialRows.Select(row => data.Places["cursor_special_" + row].Y), data.Places["cursor_special_exit"].Y]),
        };
    }

    /// <summary>Moves the cursor onto <paramref name="row"/> of the page shown, with the sound of it moving; the page of buttons scrolls to show it.</summary>
    private void MoveTo(int row)
    {
        _row = row;
        Sound(menu => menu.MoveSound);
        if (_page == Page.Buttons)
            ScrollToRow();
        PlaceCursor();
    }

    /// <summary>Moves the cursor up or down a page of <paramref name="rows"/> rows, round from one end to the other, and says whether it moved.</summary>
    private bool MovesRow(GameInput input, int rows)
    {
        // Up wins when both are pressed.
        int step = input.WasAsked(GameAction.MenuUp) ? rows - 1 : input.WasAsked(GameAction.MenuDown) ? 1 : 0;
        if (step == 0)
            return false;
        _row = (_row + step) % rows;
        Sound(menu => menu.MoveSound);
        return true;
    }

    /// <summary>
    /// Fades the screen out, and then does <paramref name="then"/>: the mode to go to (itself to stay black), or none to
    /// stay and fade back in. The cursor is hidden from now until the screen has faded back in, unless
    /// <paramref name="cursorShows"/>.
    /// </summary>
    private void FadeOutTo(Func<GameMode?> then, bool cursorShows = false)
    {
        _afterFade = then;
        (_fade ?? throw NotShown()).FadeOut(_levels);
        _cursorHidden = !cursorShows;
    }

    /// <summary>Whether the fade begun last has reached full brightness, or black.</summary>
    private bool FadeDone => (_fade ?? throw NotShown()).IsDone;

    /// <summary>Plays one update of the fade: a level of brightness an update.</summary>
    private void StepFade() => (_fade ?? throw NotShown()).Step();

    /// <summary>Starts the game on the next update, staying black until then.</summary>
    private GameMode Start()
    {
        _starting = true;
        return this;
    }

    /// <summary>Shows <paramref name="page"/> from its top, and stays.</summary>
    private GameMode? Turn(Page page)
    {
        Show(page);
        return null;
    }

    private GameMode Leave()
    {
        Session.Options.Save();

        // The old game makes the choice of saved game anew, its cursor's roll begun again on the saved game chosen.
        return new FileSelectMode();
    }

    /// <summary>Shows <paramref name="page"/> with its cursor at the top: its picture, its heading, and what is laid over it for how things are set.</summary>
    private void Show(Page page)
    {
        _page = page;
        _row = 0;
        OptionsMenuData data = ScreenData();
        // The pages are those of the cartridge's language the language set is built on, in its words, with that one's
        // row marked (#4834).
        string language = Settings.LanguageSetting.CartridgeLanguageOf(Session);
        Node2D laid = _laidOver ?? throw NotShown();
        foreach (Node old in laid.GetChildren())
        {
            laid.RemoveChild(old);
            old.QueueFree();
        }

        Sprite2D picture = _pagePicture ?? throw NotShown();
        (_buttonsScroll, _buttonsScrollTo) = (0, 0);
        picture.Position = Vector2.Zero;
        string heading;
        switch (page)
        {
            case Page.Primary:
                heading = "primary";
                PlacedWords.Show(picture, data.Primary, Session.Content, Session.Text);
                PlacedWords.Lay(laid, data.Languages[language], Session.Content, Session.Text);
                break;
            case Page.Special:
                heading = "special";
                PlacedWords.Show(picture, data.Special[language], Session.Content, Session.Text);
                foreach (string row in _specialRows)
                {
                    PlacedWords.Lay(
                        laid, SpecialSetting(row).In(Session.Settings) ? data.Toggles[language][row].On : data.Toggles[language][row].Off, Session.Content, Session.Text);
                }
                break;
            case Page.Buttons:
                heading = "controller";
                PlacedWords.Show(picture, data.Controller[language], Session.Content, Session.Text);

                // A control set here has one button. One that still has its standard two, a key and a controller's,
                // keeps the one of the device the player came to the page on.
                Mapping().KeepOneButton();
                Mapping().BeginTaking();
                ShowButtons();
                break;
            default:
                throw new InvalidOperationException($"The options have no page {page}.");
        }

        PlacedPictureData shown = data.Headings[heading];
        Sprite2D top = _heading ?? throw NotShown();
        top.Texture = Session.Content.LoadTexture(shown.Picture);
        _headingY = shown.Y;
        top.Position = new Vector2(shown.X, _headingY);
        PlaceCursor();
    }

    /// <summary>Puts the page of buttons, its heading and the names on it where its scroll has them.</summary>
    private void ShowButtonsScroll()
    {
        (_pagePicture ?? throw NotShown()).Position = new Vector2(0, -_buttonsScroll);
        Sprite2D top = _heading ?? throw NotShown();
        top.Position = new Vector2(top.Position.X, _headingY - _buttonsScroll);
        if ((_laidOver ?? throw NotShown()).GetNodeOrNull<Node2D>(ButtonNamesNode) is { } names)
            names.Position = new Vector2(0, -_buttonsScroll);
    }

    /// <summary>The name of the node the names of the bound buttons are under.</summary>
    private const string ButtonNamesNode = "ButtonNames";

    /// <summary>Names, on each action's row of the page of buttons, the button bound to it, in place of whatever was named there.</summary>
    private void ShowButtons()
    {
        Node2D laid = _laidOver ?? throw NotShown();
        if (laid.GetNodeOrNull(ButtonNamesNode) is { } old)
        {
            laid.RemoveChild(old);
            old.QueueFree();
        }

        List<PlaceData> places = ScreenData().ButtonNames;
        if (places.Count != PlayActions.Count)
            throw new InvalidOperationException($"The options' data places the names of {places.Count} buttons, and play has {PlayActions.Count} actions to bind.");
        var names = new Node2D { Name = ButtonNamesNode, Position = new Vector2(0, -_buttonsScroll) };
        laid.AddChild(names);
        Options options = Session.Options;
        for (int row = 0; row < PlayActions.Count; row++)
        {
            // One line in the game's font, where the cartridge's page names its own controller's button.
            var name = new ChoiceList { Name = $"Button{row + 1}", Font = Session.Font, Mark = "", Position = new Vector2(places[row].X, places[row].Y) };
            names.AddChild(name);
            // A binding is named by its kind and its button apart ("KEY Z", "PAD 3"), as the page has always shown it:
            // the font once lacked the colon between them, and has every stop its style draws since #4834.
            name.Present([InFont(string.Join(", ", options.ButtonsOf(PlayActions[row]).Select(button => button.Replace(':', ' '))))]);
        }
    }

    /// <summary>A name as the game's font can show it: in capitals, with a space for each character the font has not.</summary>
    private string InFont(string name)
    {
        PixelFont font = Session.Font ?? throw new InvalidOperationException("The game has no font to show its options in.");
        return string.Concat(name.ToUpperInvariant().Select(character => font.Has(character) ? character : ' '));
    }

    /// <summary>Puts the cursor beside the row it points at.</summary>
    private void PlaceCursor()
    {
        PlaceData at;
        if (_page == Page.Buttons)
        {
            at = ScreenData().ButtonRows[_row];
        }
        else
        {
            string place = _page == Page.Primary
                ? "cursor_" + PrimaryRows[_row]
                : _row < _specialRows.Count ? "cursor_special_" + _specialRows[_row] : "cursor_special_exit";
            at = ScreenData().Places[place];
        }

        CinematicSprite cursor = _cursor ?? throw NotShown();
        cursor.Place = PixelPosition.FromWhole(at.X, at.Y);
        cursor.ShowPlace();
    }

    /// <summary>A picture the data places by its corner.</summary>
    private Sprite2D Picture(string name, string file, int x, int y) => new()
    {
        Name = name,
        Centered = false,
        Texture = Session.Content.LoadTexture(file),
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        Position = new Vector2(x, y),
    };

    private void Sound(Func<OptionsMenuData, string> sound) => Session.Sounds.Request(sound(ScreenData()), channel: "menu");

    private ButtonMapping Mapping() => _mapping ?? throw NotShown();

    private OptionsMenuData ScreenData() => _data ?? throw NotShown();

    private static InvalidOperationException NotShown() => new("The options have not been shown.");
}
