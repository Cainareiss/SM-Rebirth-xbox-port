using Engine.Actors.Components;
using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Ui;
using Godot;

namespace Game.Menus;

/// <summary>
/// The choice of saved game. Its first page shows the three saved games, each with the energy and play time it holds
/// or that it holds nothing, a helmet beside each, and under them copying, clearing and leaving; a missile points at
/// the row chosen. Choosing a saved game turns its helmet to face out and goes on to the options, from where the game
/// starts. Copying asks which saved game, then over which, then whether; clearing asks which, then whether; each says
/// when it is done. Leaving goes back to the title. The pointer marks the row it moves onto, of those the cursor can be
/// on, and chooses the one it presses; it goes back as cancel does (#4627).
/// </summary>
/// <remarks>
/// Its data names its "backdrop" colour and "background" picture, with how many columns at each side of it show only
/// stars ("background_stars_width", shown again beyond the sides of a wide screen); under "pages" a whole picture for each page
/// ("main_with_data", "main_empty", "copy_source", "copy_destination", "copy_confirm", "copy_completed",
/// "clear_selection", "clear_confirm", "clear_completed"); under "borders" the heading of the main page, of copying
/// and of clearing ("main", "copy", "clear"), each a "picture" and the "x" and "y" of its corner; the pictures laid
/// over a page for a saved game: "energy", "no_data", "time_colon", "tank_filled", "tank_empty", the ten "digits"
/// and the names of the words of each saved game's letter ("slot_names"), which a question writes into its sentence's
/// placeholders {source} and {destination} (#4834); where a saved game's are laid on the main page ("main_slots") and
/// on the others ("data_slots"), each with "energy", "health", "no_data", "time" and the "cursor" beside it, and on
/// the main page its "helmet"; under "places" the cursor beside the other rows ("cursor_copy", "cursor_clear",
/// "cursor_exit", "cursor_data_exit", "cursor_yes", "cursor_no") and the arrow of each copy ("arrow_" and the two saved games' numbers, as
/// "arrow_1_2"); under "arrows" the timeline of each copy's arrow by the same numbers; how wide a digit is
/// ("glyph_width"), how many digits along the colon of a time stands ("colon_column"), the most a part of a time
/// shows ("largest_time_part"), the energy a tank holds ("energy_per_tank"), a tank's "tank_size", the column and
/// row of the first from the word energy ("tank_column", "tank_row") and how many make a row ("tanks_per_row");
/// the updates it stays black, nothing moving, as it is come to before it fades in ("entry_black_updates"); the
/// levels of brightness its fades go through ("fade_levels") and the updates each level lasts ("fade_updates_per_level");
/// the sounds of the cursor moving, of a saved game chosen and of an answer given ("move_sound", "select_sound",
/// "confirm_sound"); and the timelines "cursor", "helmet_away", "helmet_turn" (which ends by staying on its last
/// picture) and the arrows'.
/// </remarks>
public partial class FileSelectMode : GameMode
{
    /// <summary>The data file of what it shows.</summary>
    [Export(PropertyHint.File)]
    public string DataFile { get; set; } = "menus/file_select.json";

    /// <summary>How many saved games its pages are drawn for.</summary>
    private const int SavedGames = 3;

    /// <summary>The rows of the main page under the saved games, and the row under the saved games on the other pages.</summary>
    private const int CopyRow = SavedGames, ClearRow = SavedGames + 1, ExitRow = SavedGames + 2, DataExitRow = SavedGames;

    /// <summary>What the screen is asking.</summary>
    private enum Asking
    {
        /// <summary>Which saved game to play, or what else to do.</summary>
        Main,

        /// <summary>Nothing: the chosen saved game's helmet is turning.</summary>
        HelmetTurns,

        /// <summary>Which saved game to copy.</summary>
        CopyFrom,

        /// <summary>Which saved game to copy it over.</summary>
        CopyTo,

        /// <summary>Whether to copy.</summary>
        CopyConfirm,

        /// <summary>Nothing: the copy is done.</summary>
        CopyDone,

        /// <summary>Which saved game to clear.</summary>
        ClearWhich,

        /// <summary>Whether to clear it.</summary>
        ClearConfirm,

        /// <summary>Nothing: it is cleared.</summary>
        ClearDone,
    }

    private readonly List<CinematicSprite> _helmets = [];
    private FileSelectData? _data;
    private TimelineSet? _timelines;
    private Sprite2D? _page;
    private Sprite2D? _border;
    private Node2D? _fields;
    private CinematicSprite? _cursor;

    /// <summary>A take a tap asked for, waiting out its flash (#4838).</summary>
    private readonly TapTake _tapTake = new();
    private ActorVisual? _arrow;

    /// <summary>Where the copy arrow's colours stand in their timeline: kept from one copy asked to the next, and none before the first.</summary>
    private TimelinePlayer? _arrowColours;
    private ScreenFade? _fade;
    private Func<GameMode?>? _afterFade;
    private Asking _asking;
    private int _row;
    private int _dataRow;
    private int _from;
    private int _to;
    private bool _yes = true;
    private int _turnLeft;
    private int _blackLeft;
    private int _fadeLength;
    private ClosingSoundWork _closing = ClosingSoundWork.Usual;

    /// <inheritdoc/>
    protected override void Enter()
    {
        if (Session.Saves.Slots != SavedGames)
            throw new InvalidOperationException($"The choice of saved game is drawn for {SavedGames} saved games, and the game keeps {Session.Saves.Slots}.");
        _data = new FileSelectData();
        Session.Content.ReadData(DataFile, _data.Deserialize);
        FileSelectData read = _data;
        _timelines = ContentLibrary.Made(DataFile, () => TimelineSet.From(DataFile, read.Timelines));
        var layer = new ScreenLayer { Name = "Screen" };
        AddChild(layer);
        var backdrop = new ScreenCover { Name = "Backdrop", Color = new Color(_data.Backdrop) };
        layer.AddChild(backdrop);
        // Space reaches on across the wide screen, the stars beside the planet mirrored beyond the standard one's sides (#4435).
        layer.AddChild(new WidePicture
        {
            Name = "Background", Centered = false, Texture = Session.Content.LoadTexture(_data.Background),
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest, RepeatedBeyond = SidesBeyond.Left | SidesBeyond.Right, RepeatedWidth = _data.BackgroundStarsWidth,
        });
        _page = new Sprite2D { Name = "Page", Centered = false, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        layer.AddChild(_page);
        _fields = new Node2D { Name = "Fields" };
        layer.AddChild(_fields);
        _border = new Sprite2D { Name = "Border", Centered = false, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        layer.AddChild(_border);
        for (int game = 0; game < SavedGames; game++)
        {
            CinematicSprite helmet = CinematicSprite.Of(Session.Content, _timelines.Get("helmet_away"), At(Helmet(_data.MainSlots[game])));
            helmet.Name = $"Helmet{game + 1}";
            _helmets.Add(helmet);
            layer.AddChild(helmet);
        }

        _arrow = new ActorVisual { Name = "Arrow", Visible = false };
        layer.AddChild(_arrow);
        _arrow.Bind(Session.Content);
        _cursor = CinematicSprite.Of(Session.Content, _timelines.Get("cursor"), PixelPosition.Origin);
        _cursor.Name = "Cursor";
        layer.AddChild(_cursor);
        _fade = new ScreenFade { Name = "Fade", Layer = 20 };
        AddChild(_fade);
        _row = Math.Clamp(Session.Slot, 1, SavedGames) - 1;
        ShowMain();
        // Its fades go through so many levels of brightness, each lasting so many updates, by the engine's own
        // stepped fade.
        _fade.Levels = _data.FadeLevels;
        _fadeLength = _fade.Levels * _data.FadeUpdatesPerLevel;
        BeginFade(brightening: true);
        _blackLeft = _data.EntryBlackUpdates;
    }

    /// <inheritdoc/>
    public override bool GivesMusicItsTurn => !EntryWaitsOutDisplayFrame;

    /// <inheritdoc/>
    public override ClosingSoundWork SoundWorkAtClose => _closing;

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        // Every update of the old choice of saved game draws a random number first and gives the sounds their turns,
        // but for one that finishes a wait for a frame of the display.
        if (!EntryWaitsOutDisplayFrame)
            Session.OpenUpdate();
        _closing = EntryWaitsOutDisplayFrame ? ClosingSoundWork.None : ClosingSoundWork.Usual;

        // As the old game's screen is made, it stays black a few updates, nothing moving, before it fades in.
        if (_blackLeft > 0)
        {
            _blackLeft--;
            return this;
        }

        (_cursor ?? throw NotShown()).Step();
        foreach (CinematicSprite shown in _helmets)
            shown.Step();
        if (_afterFade is { } then)
        {
            StepFade();
            if (!FadeDone)
                return this;
            _afterFade = null;
            if (then() is { } next)
                return next;
            BeginFade(brightening: true);
            return this;
        }

        if (!FadeDone)
        {
            StepFade();
            return this;
        }

        switch (_asking)
        {
            case Asking.Main:
                StepMain(input);
                break;
            case Asking.HelmetTurns:
                // The turn ends once its last picture has shown its while; confirming again cuts it short. The helmet
                // keeps the picture it has through the fade.
                // The cartridge's options follow where play is held to the cartridge's; otherwise the game starts (#4460).
                if (--_turnLeft <= 0 || Confirms(input))
                    FadeOutTo(() => Settings.CartridgePlay.Holds(Session) ? new OptionsMode() : GameLoad.OfChosen(Session));
                break;
            case Asking.CopyFrom:
            case Asking.ClearWhich:
                StepWhich(input);
                break;
            case Asking.CopyTo:
                StepCopyTo(input);
                break;
            case Asking.CopyConfirm:
                StepArrow();
                StepConfirm(input);
                break;
            case Asking.ClearConfirm:
                StepConfirm(input);
                break;
            case Asking.CopyDone:
            case Asking.ClearDone:
                // Any button newly pressed leaves the page, and the pointer pressed or asking to go back.
                if (input.AnyPressed || input.Pointer.Pressed || input.Pointer.Back)
                {
                    MoveSound();
                    _row = Math.Clamp(Session.Slot, 1, SavedGames) - 1;
                    FadeOutTo(BackToMain);
                }

                break;
            default:
                throw new InvalidOperationException($"The choice of saved game has no question {_asking}.");
        }

        return this;
    }

    /// <summary>
    /// Whether the update finishes a wait for a frame of the display: in the old game the second of the black updates
    /// (after the screen is blanked) and the last (after it is set up).
    /// </summary>
    private bool EntryWaitsOutDisplayFrame => _blackLeft == 1 || _blackLeft == ScreenData().EntryBlackUpdates - 1;

    /// <summary>Moves on the first page: the cursor up and down its rows, and what confirming and cancelling do.</summary>
    private void StepMain(GameInput input)
    {
        // With nothing saved there is nothing to copy or clear, and the cursor passes those rows by.
        int[] rows = AnySaved ? [0, 1, 2, CopyRow, ClearRow, ExitRow] : [0, 1, 2, ExitRow];

        (int? pointed, bool taken) = Pointed(input, rows);
        if (pointed is { } row && row != _row)
            MoveTo(row);
        else if (!taken && (input.WasAsked(GameAction.MenuUp) || input.WasAsked(GameAction.MenuDown)))
        {
            int at = Array.IndexOf(rows, _row);
            int step = input.WasAsked(GameAction.MenuUp) ? rows.Length - 1 : 1;
            MoveTo(at < 0 ? ExitRow : rows[(at + step) % rows.Length]);
        }

        if (input.AsksBack)
        {
            // The old game asks for the cursor's sound twice as cancel leaves.
            MoveSound();
            MoveSound();
            FadeOutTo(static () => new TitleMode());
            return;
        }

        if (!taken && !Confirms(input))
            return;
        if (_row < SavedGames)
        {
            Session.Slot = _row + 1;
            TakeSlotSettings();
            TakeSlotMaps();
            Sound(screen => screen.SelectSound);
            FrameTimeline turn = Timelines().Get("helmet_turn");
            _helmets[_row].Play(turn);
            _turnLeft = turn.Steps.Sum(step => step.Updates);
            _asking = Asking.HelmetTurns;
            return;
        }

        MoveSound();
        switch (_row)
        {
            case CopyRow:
                FadeOutTo(() => BeginData(Asking.CopyFrom));
                break;
            case ClearRow:
                FadeOutTo(() => BeginData(Asking.ClearWhich));
                break;
            default:
                FadeOutTo(static () => new TitleMode());
                break;
        }
    }

    /// <summary>Moves on a page that asks which saved game: only ones that hold something can be pointed at, and the way out.</summary>
    private void StepWhich(GameInput input)
    {
        bool up = input.WasAsked(GameAction.MenuUp);
        (int? pointed, bool taken) = Pointed(input, [.. Enumerable.Range(0, DataExitRow + 1).Where(row => row == DataExitRow || Session.Saves.Has(row + 1))]);
        if (pointed is { } marked && marked != _dataRow)
        {
            MoveTo(marked);
        }
        else if (!taken && (up || input.WasAsked(GameAction.MenuDown)))
        {
            // Up wins when both are pressed.
            for (int row = _dataRow + (up ? -1 : 1); row >= 0 && row <= DataExitRow; row += up ? -1 : 1)
            {
                if (row != DataExitRow && !Session.Saves.Has(row + 1))
                    continue;
                MoveTo(row);
                break;
            }
        }

        bool confirmed = taken || Confirms(input);
        if (input.AsksBack || (confirmed && _dataRow == DataExitRow))
        {
            MoveSound();
            FadeOutTo(BackToMain);
            return;
        }

        if (!confirmed)
            return;
        MoveSound();
        _from = _dataRow;
        if (_asking == Asking.CopyFrom)
        {
            _dataRow = CopyTargets[0];
            Show(Asking.CopyTo);
        }
        else
        {
            _yes = true;
            Show(Asking.ClearConfirm);
        }
    }

    /// <summary>The rows the cursor can point at when it asks what to copy over: the other two saved games, and the way out.</summary>
    private int[] CopyTargets => [.. Enumerable.Range(0, SavedGames).Where(game => game != _from), DataExitRow];

    /// <summary>Moves on the page that asks which saved game to copy over.</summary>
    private void StepCopyTo(GameInput input)
    {
        int[] rows = CopyTargets;
        int at = Array.IndexOf(rows, _dataRow);
        (int? pointed, bool taken) = Pointed(input, rows);

        // The cursor stops at the first row and at the last.
        int next = input.WasAsked(GameAction.MenuUp) ? Math.Max(0, at - 1) : input.WasAsked(GameAction.MenuDown) ? Math.Min(rows.Length - 1, at + 1) : at;
        if (pointed is { } marked && marked != _dataRow)
            MoveTo(marked);
        else if (next != at && !taken)
            MoveTo(rows[next]);

        if (input.AsksBack)
        {
            MoveSound();
            _dataRow = _from;
            Show(Asking.CopyFrom);
            return;
        }

        if (!taken && !Confirms(input))
            return;
        MoveSound();
        if (_dataRow == DataExitRow)
        {
            FadeOutTo(BackToMain);
            return;
        }

        _to = _dataRow;
        _yes = true;
        Show(Asking.CopyConfirm);
    }

    /// <summary>Moves on a page that asks whether: up and down change the answer, cancelling is no.</summary>
    private void StepConfirm(GameInput input)
    {
        // The answers are rows of their own, yes above no.
        (int? pointed, bool taken) = Pointed(input, [0, 1]);
        if (pointed is { } answer && answer == 0 != _yes)
        {
            _yes = answer == 0;
            MoveSound();
            PlaceCursor();
            if (!taken)
                return;
        }
        else if (!taken && (input.WasAsked(GameAction.MenuUp) || input.WasAsked(GameAction.MenuDown)))
        {
            _yes = !_yes;
            MoveSound();
            PlaceCursor();
            return;
        }

        bool declined;
        if (input.AsksBack)
        {
            MoveSound();
            declined = true;
        }
        else if (taken || Confirms(input))
        {
            Sound(screen => screen.ConfirmSound);
            declined = !_yes;
        }
        else
        {
            return;
        }

        bool copying = _asking == Asking.CopyConfirm;
        if (declined)
        {
            _dataRow = copying ? _to : _from;
            Show(copying ? Asking.CopyTo : Asking.ClearWhich);
            return;
        }

        if (copying)
        {
            Session.Saves.Copy(_from + 1, _to + 1);
        }
        else
        {
            // Clearing a file starts a new one, as the cartridge has it: every copy of the explored map it keeps is
            // cleared, and the live map is loaded from one that is now empty.
            Session.Saves.Clear(_from + 1);
            Compatibility.KeptExploredMaps.Of(Session).ClearAll();
        }
        Show(copying ? Asking.CopyDone : Asking.ClearDone);
    }

    /// <summary>Whether a choice is confirmed: by confirm or by the pause button, the cartridge's A or Start.</summary>
    private static bool Confirms(GameInput input) => input.WasPressed(GameAction.Confirm) || input.WasPressed(GameAction.Pause);

    /// <summary>
    /// The row the pointer asks for on the page shown, of <paramref name="rows"/>, those the cursor can be on: the row it
    /// marks, as it moves onto it or presses it, and whether it takes it (<see cref="Pointer.Asks"/>).
    /// </summary>
    private (int? Marks, bool Takes) Pointed(GameInput input, IReadOnlyCollection<int> rows)
    {
        CinematicSprite cursor = _cursor ?? throw NotShown();
        int[] rowsDown = RowsDown();
        int? over = CursorRows.At(input.Pointer.Beside(cursor), rowsDown);
        (int? marks, bool takes) = input.Pointer.Asks(over is { } row && rows.Contains(row) ? row : null);

        // A tap flashes what it takes, and takes it once the flash has played (#4838).
        takes = _tapTake.Taken(takes, input.Pointer.Tapped, () => CursorRows.Flash(cursor.GetParent(), rowsDown, marks ?? throw new InvalidOperationException("A tap took no row.")));
        return (marks, takes);
    }

    /// <summary>
    /// Where the cursor stands down the page shown beside each of its rows, top to bottom: on the first page the saved
    /// games, copying, clearing and leaving; on a page that asks whether, yes and no; on the others the saved games and
    /// the way out.
    /// </summary>
    private int[] RowsDown()
    {
        FileSelectData data = ScreenData();
        return _asking switch
        {
            Asking.Main => [.. data.MainSlots.Take(SavedGames).Select(slot => slot.Cursor.Y), .. new[] { "cursor_copy", "cursor_clear", "cursor_exit" }.Select(Down)],
            Asking.CopyConfirm or Asking.ClearConfirm => [Down("cursor_yes"), Down("cursor_no")],
            _ => [.. data.DataSlots.Take(SavedGames).Select(slot => slot.Cursor.Y), Down("cursor_data_exit")],
        };

        int Down(string place) => data.Places[place].Y;
    }

    /// <summary>Moves the cursor onto <paramref name="row"/> of the page shown, with the sound of it moving.</summary>
    private void MoveTo(int row)
    {
        if (_asking == Asking.Main)
            _row = row;
        else
            _dataRow = row;
        MoveSound();
        PlaceCursor();
    }

    /// <summary>Whether any saved game holds anything.</summary>
    private bool AnySaved => Enumerable.Range(1, SavedGames).Any(Session.Saves.Has);

    /// <summary>Fades the screen out, and then does <paramref name="then"/>: the mode to go to, or none to stay and fade back in.</summary>
    private void FadeOutTo(Func<GameMode?> then)
    {
        _afterFade = then;
        BeginFade(brightening: false);
    }

    /// <summary>Starts the screen brightening from black to full, or darkening from full to black.</summary>
    private void BeginFade(bool brightening)
    {
        ScreenFade fade = _fade ?? throw NotShown();
        if (brightening)
            fade.FadeIn(_fadeLength);
        else
            fade.FadeOut(_fadeLength);
    }

    /// <summary>Whether the fade begun last has reached full brightness, or black.</summary>
    private bool FadeDone => (_fade ?? throw NotShown()).IsDone;

    /// <summary>Plays one update of the fade: it moves a level every so many updates, the first on the last of them.</summary>
    private void StepFade() => (_fade ?? throw NotShown()).Step();

    /// <summary>Shows the first page, and stays.</summary>
    private GameMode? BackToMain()
    {
        ShowMain();
        return null;
    }

    /// <summary>Shows the first page, with every helmet looking away.</summary>
    private void ShowMain()
    {
        foreach (CinematicSprite helmet in _helmets)
            helmet.Play(Timelines().Get("helmet_away"));
        if (!AnySaved && _row is CopyRow or ClearRow)
            _row = ExitRow;
        Show(Asking.Main);
    }

    /// <summary>Shows the first page of copying or of clearing, pointing at the first saved game that holds something, and stays.</summary>
    private GameMode? BeginData(Asking asking)
    {
        _dataRow = Enumerable.Range(0, SavedGames).Cast<int?>().FirstOrDefault(game => Session.Saves.Has(game!.Value + 1)) ?? DataExitRow;
        _from = 0;
        _yes = true;
        Show(asking);
        return null;
    }

    /// <summary>Shows the page of <paramref name="asking"/>: its picture, its heading, what each saved game holds, and the letters it names saved games with.</summary>
    private void Show(Asking asking)
    {
        _asking = asking;
        FileSelectData data = ScreenData();
        bool main = asking is Asking.Main or Asking.HelmetTurns;
        (string page, string border) = asking switch
        {
            Asking.Main or Asking.HelmetTurns => (AnySaved ? "main_with_data" : "main_empty", "main"),
            Asking.CopyFrom => ("copy_source", "copy"),
            Asking.CopyTo => ("copy_destination", "copy"),
            Asking.CopyConfirm => ("copy_confirm", "copy"),
            Asking.CopyDone => ("copy_completed", "copy"),
            Asking.ClearWhich => ("clear_selection", "clear"),
            Asking.ClearConfirm => ("clear_confirm", "clear"),
            Asking.ClearDone => ("clear_completed", "clear"),
            _ => throw new InvalidOperationException($"The choice of saved game has no question {asking}."),
        };
        // A question names the saved games it asks about by their letters, written in its sentence's placeholders (#4834).
        var named = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["source"] = Session.Text.Get(data.SlotNames[_from]),
            ["destination"] = Session.Text.Get(data.SlotNames[_to]),
        };
        PlacedWords.Show(_page ?? throw NotShown(), data.Pages[page], Session.Content, Session.Text, named);
        PlacedPictureData heading = data.Borders[border];
        Sprite2D shown = _border ?? throw NotShown();
        shown.Texture = Session.Content.LoadTexture(heading.Picture);
        shown.Position = new Vector2(heading.X, heading.Y);

        Node2D fields = _fields ?? throw NotShown();
        foreach (Node old in fields.GetChildren())
        {
            fields.RemoveChild(old);
            old.QueueFree();
        }

        List<FileSlotData> slots = main ? data.MainSlots : data.DataSlots;
        for (int game = 0; game < SavedGames; game++)
            ShowSavedGame(fields, slots[game], game + 1);
        foreach (CinematicSprite helmet in _helmets)
            helmet.Visible = main;
        ActorVisual arrow = _arrow ?? throw NotShown();
        arrow.Visible = asking == Asking.CopyConfirm;
        if (arrow.Visible)
        {
            // Each copy asked has its own arrow, whose colours carry on from where the last one's stopped.
            string route = $"{_from + 1}_{_to + 1}";
            FrameTimeline timeline = Timelines().Get(data.Arrows[route]);
            _arrowColours = _arrowColours is { } kept ? TimelinePlayer.Resuming(timeline, kept.StepIndex, 0) : new TimelinePlayer(timeline);
            arrow.Position = Place("arrow_" + route).ToDisplay();
            StepArrow();
        }

        (_cursor ?? throw NotShown()).Visible = asking is not (Asking.CopyDone or Asking.ClearDone);
        PlaceCursor();
    }

    /// <summary>
    /// Makes the game's own layer of settings that of the slot just chosen, as the cartridge's settings after a file's
    /// choosing are that file's: a saved game's as it was saved; a new game's empty, so that it starts from the home
    /// layer, but where play is held to the cartridge's, as the cartridge's new file has its special settings and
    /// language (ICON CANCEL and MOONWALK off, English). The cartridge's options, where they follow, change them from
    /// there. Which control each action of play is on is then taken for the slot (<see cref="TakeSlotControls"/>).
    /// </summary>
    private void TakeSlotSettings()
    {
        Session.GameLayer.Clear();
        SaveData? save = Session.Saves.Has(Session.Slot) ? Session.Saves.Read(Session.Slot) : null;
        if (save is not null)
        {
            foreach ((string name, string value) in save.Settings)
                Session.GameLayer[name] = value;
        }
        else if (Settings.CartridgePlay.Holds(Session))
        {
            Settings.PlayerSettings.IconCancel.Set(Session.GameLayer, false);
            Settings.PlayerSettings.Moonwalk.Set(Session.GameLayer, false);
            Settings.PlayerSettings.Language.Set(Session.GameLayer, Settings.LanguageSetting.Default);
        }

        TakeSlotControls(Session, save);
    }

    /// <summary>
    /// Puts each action of play on the control the slot just chosen has it on, where play is held to the cartridge's,
    /// as the cartridge keeps its controller setting with each file and its options, which follow the choosing, change it
    /// from there: a saved game's as <paramref name="save"/> kept them (one saved before they were kept leaves them as
    /// they are), a new game's (<paramref name="save"/> null) the cartridge's own layout. Otherwise the controls are left
    /// as the player set them on the options menu: they are the machine's, as the buttons bound to them are, and hold
    /// whichever game is played (#4908).
    /// </summary>
    public static void TakeSlotControls(GameSession session, SaveData? save)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!Settings.CartridgePlay.Holds(session))
            return;
        if (save is null)
            session.Options.Controls = new Dictionary<string, string>(session.Definition.StandardControls);
        else if (save.Controls.Count > 0)
            session.Options.Controls = new Dictionary<string, string>(save.Controls);
        else
            return;
        session.Options.ApplyBindings(session.Definition.AllActions);
    }

    /// <summary>
    /// Gives the explored maps the cartridge keeps what choosing the saved game does to them: a saved game sets the
    /// copies from what it saved and loads the live map from the copy of the area it is taken up in; a new one clears
    /// the copies and leaves the live map as it was.
    /// </summary>
    private void TakeSlotMaps()
    {
        Compatibility.KeptExploredMaps maps = Compatibility.KeptExploredMaps.Of(Session);
        if (!Session.Saves.Has(Session.Slot))
        {
            maps.ClearCopies();
            return;
        }

        maps.LoadFile(Session, Session.Saves.Read(Session.Slot));
        maps.LoadLive(GameLoad.SavedArea(Session));
    }

    /// <summary>
    /// Lays over the page what the saved game numbered <paramref name="slot"/> holds: its energy, its tanks, its play time
    /// and whether it is on Hard, or that it holds nothing.
    /// </summary>
    private void ShowSavedGame(Node2D fields, FileSlotData layout, int slot)
    {
        FileSelectData data = ScreenData();
        PixelText Words(string name, string field, PixelPosition at)
        {
            PixelText words = PlacedWords.Of(data.FieldWords[field], at.ToDisplay(), Session.Content, Session.Text);
            words.Name = name;
            return words;
        }

        if (!Session.Saves.Has(slot))
        {
            fields.AddChild(Words($"NoData{slot}", "no_data", At(layout.NoData)));
            return;
        }

        SaveData save = Session.Saves.Read(slot);
        PixelFont lettering = Lettering();
        int glyph = data.GlyphWidth;
        void Written(string name, string written, PixelPosition at) =>
            fields.AddChild(new PixelText { Name = name, Font = lettering, Text = written, Position = at.ToDisplay() });
        void Digits(string name, int number, PixelPosition at)
        {
            Written($"{name}Tens{slot}", (number / 10).ToString(System.Globalization.CultureInfo.InvariantCulture), at);
            Written($"{name}Ones{slot}", (number % 10).ToString(System.Globalization.CultureInfo.InvariantCulture), at + PixelOffset.FromWhole(glyph, 0));
        }

        PixelPosition energyAt = At(layout.Energy);
        fields.AddChild(Words($"Energy{slot}", "energy", energyAt));
        int perTank = data.EnergyPerTank;
        int energy = save.Amounts.GetValueOrDefault(Data.Amounts.Energy);
        Digits("Energy", energy % perTank, At(layout.Health));

        // Tanks fill rows from the left: the first row under the word, each later row a tank above the last.
        int tanks = save.Capacities.GetValueOrDefault(Data.Amounts.Energy) / perTank;
        int size = data.TankSize, perRow = data.TanksPerRow;
        for (int tank = 0; tank < tanks; tank++)
        {
            int column = data.TankColumn + tank % perRow, row = data.TankRow - tank / perRow;
            fields.AddChild(Picture(
                $"Tank{slot}_{tank}", tank < energy / perTank ? data.TankFilled : data.TankEmpty, energyAt + PixelOffset.FromWhole(column * size, row * size)));
        }

        long minutes = save.PlayUpdates / 3600;
        int most = data.LargestTimePart, colon = data.ColonColumn;
        PixelPosition timeAt = At(layout.Time);
        Digits("Hours", (int)Math.Min(minutes / 60, most), timeAt);
        Written($"Colon{slot}", ":", timeAt + PixelOffset.FromWhole(colon * glyph, 0));
        Digits("Minutes", (int)(minutes % 60), timeAt + PixelOffset.FromWhole((colon + 1) * glyph, 0));

        // A game on Hard is marked so, a row below its time, in the menus' lettering (#3038).
        if (Game.Settings.HardModeRules.IsOn(save))
            fields.AddChild(Words($"Hard{slot}", "hard", timeAt + PixelOffset.FromWhole(0, HardBelowTime)));
    }

    private PixelFont? _lettering;

    /// <summary>The lettering a saved game's figures and the stop of its time are written in.</summary>
    private PixelFont Lettering() => _lettering ??= PixelFont.Read(Session.Content, ScreenData().Lettering);

    /// <summary>How far below a saved game's time the mark of a game on Hard stands: a row of the lettering.</summary>
    private const int HardBelowTime = 8;

    /// <summary>Puts the cursor beside the row it points at.</summary>
    private void PlaceCursor()
    {
        FileSelectData data = ScreenData();
        CinematicSprite cursor = _cursor ?? throw NotShown();
        cursor.Place = _asking switch
        {
            Asking.Main or Asking.HelmetTurns => _row switch
            {
                < SavedGames => At(data.MainSlots[_row].Cursor),
                CopyRow => Place("cursor_copy"),
                ClearRow => Place("cursor_clear"),
                _ => Place("cursor_exit"),
            },
            Asking.CopyConfirm or Asking.ClearConfirm => Place(_yes ? "cursor_yes" : "cursor_no"),
            _ => _dataRow < SavedGames ? At(data.DataSlots[_dataRow].Cursor) : Place("cursor_data_exit"),
        };
        cursor.ShowPlace();
    }

    /// <summary>Plays one update of the copy arrow's colours and shows it; the update it is shown on is its first.</summary>
    private void StepArrow()
    {
        TimelinePlayer colours = _arrowColours ?? throw NotShown();
        colours.Step();
        (_arrow ?? throw NotShown()).Show(colours.Shown);
    }

    /// <summary>A picture drawn from its corner at <paramref name="at"/>.</summary>
    private Sprite2D Picture(string name, string file, PixelPosition at) => new()
    {
        Name = name,
        Centered = false,
        Texture = Session.Content.LoadTexture(file),
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        Position = new Vector2(at.X.Whole, at.Y.Whole),
    };

    private void MoveSound() => Sound(screen => screen.MoveSound);

    private void Sound(Func<FileSelectData, string> sound) => Session.Sounds.Request(sound(ScreenData()), channel: "menu");

    private PixelPosition Place(string name) => At(ScreenData().Places[name]);

    private static PixelPosition At(PlaceData at) => PixelPosition.FromWhole(at.X, at.Y);

    /// <summary>Where a saved game's helmet stands on the main page.</summary>
    /// <exception cref="ContentException">The data places no helmet for it.</exception>
    private PlaceData Helmet(FileSlotData slot) => slot.Helmet ?? throw new ContentException(DataFile, "places no helmet for a saved game of the main page.");

    private FileSelectData ScreenData() => _data ?? throw NotShown();

    private TimelineSet Timelines() => _timelines ?? throw NotShown();

    private static InvalidOperationException NotShown() => new("The choice of saved game has not been shown.");
}
