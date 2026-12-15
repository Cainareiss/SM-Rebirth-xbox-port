using System.Threading.Tasks;
using Engine.Actors.Components;
using Engine.Core;
using Engine.Input;
using Engine.Ui;
using Engine.World.Objects;
using Game.Cinematics;
using Game.Randomizer;
using Godot;

namespace Game.Menus;

/// <summary>
/// The page a new game opens on after its difficulty while the Randomizer mod gives the randomizer
/// (<see cref="RandomizerSettings.AreIn"/>): RANDOMIZER, ITEMS, a toggle, ROOM RANDOMIZE, a choice of NONE, MAP and
/// AREAS (#4930), and DIFFICULTY, a choice of EASY, MEDIUM and HARD (#5011), each beginning as the settings have it, then
/// START and BACK, in the look of the page of difficulties.
/// Confirm flips the toggle and steps a choice on, left and right step a choice back and on; START with nothing
/// randomized begins the game in the world as its scenes give it, with its opening, and with anything makes a
/// world of those features first (<see cref="WorldRandomizer"/>), on a worker of its own while the page says it is
/// making it, and begins the game in it at Samus's gunship, with no opening and no Ceres (#4925). A world that cannot be
/// made is said so, and the page stays for the toggles to be changed or
/// BACK, which goes to the difficulties. Beneath the rows, a few lines in the small lettering say what the feature the
/// cursor is on does: on ROOM RANDOMIZE and DIFFICULTY, what the choice made does.
/// </summary>
public partial class RandomizerMode : GameMode
{
    /// <summary>The rows, top to bottom, each by the name of its words; a feature's description is named for it with "_description".</summary>
    private static readonly string[] Choices = ["randomizer_items", "randomizer_rooms", "randomizer_difficulty", "randomizer_start", "menu_back"];

    private const int ItemsRow = 0, RoomsRow = 1, DifficultyRow = 2, StartRow = 3, BackRow = 4;

    /// <summary>ROOM RANDOMIZE's choices in the order it steps through them, each by the words that name it and those that say what it does.</summary>
    private static readonly (RoomRandomizing Rooms, string Words, string Description)[] RoomChoices =
    [
        (RoomRandomizing.None, "menu_none", "randomizer_rooms_none_description"),
        (RoomRandomizing.Map, "randomizer_map", "randomizer_map_description"),
        (RoomRandomizing.Areas, "randomizer_areas", "randomizer_areas_description"),
    ];

    /// <summary>DIFFICULTY's choices, as <see cref="RoomChoices"/> are ROOM RANDOMIZE's.</summary>
    private static readonly (RandomizerDifficulty Difficulty, string Words, string Description)[] DifficultyChoices =
    [
        (RandomizerDifficulty.Easy, "randomizer_easy", "randomizer_easy_description"),
        (RandomizerDifficulty.Medium, "randomizer_medium", "randomizer_medium_description"),
        (RandomizerDifficulty.Hard, "randomizer_hard", "randomizer_hard_description"),
    ];

    /// <summary>Where the description's first line stands, and how far apart its lines are.</summary>
    private const int DescriptionY = 124, DescriptionStep = 12;

    /// <summary>Where what the rows are set to stands: the longest, of seven letters in some languages, a letter short of the screen's edge.</summary>
    private const int ValueX = OptionsMenuLook.ScreenWidth - 8 * OptionsMenuLook.CellWidth;

    private readonly List<string> _newGameFacts;
    private readonly List<Label> _description = [];
    private readonly TapTake _tapTake = new();
    private ScreenLayer? _layer;
    private OptionsMenuData? _data;
    private CinematicSprite? _cursor;
    private MenuRows? _rows;
    private ScreenFade? _fade;
    private Func<GameMode>? _afterFade;
    private int _row;
    private bool _items;
    private RoomRandomizing _rooms;
    private RandomizerDifficulty _difficulty;
    private Task<Generation>? _making;
    private string? _said;

    /// <summary>The page for a new game that begins with <paramref name="newGameFacts"/> recorded: its difficulty.</summary>
    public RandomizerMode(IReadOnlyList<string> newGameFacts)
    {
        ArgumentNullException.ThrowIfNull(newGameFacts);
        _newGameFacts = [.. newGameFacts];
    }

    /// <inheritdoc/>
    protected override void Enter()
    {
        RandomizerSettings settings = RandomizerFiles.Settings(Session.Content);
        (_items, _rooms, _difficulty) = (settings.Items, settings.RoomsAtFirst(), settings.Difficulty);
        OptionsMenuData data = _data = new OptionsMenuData();
        Session.Content.ReadData(OptionsMenuLook.DataFile, data.Deserialize);
        (ScreenLayer layer, CinematicSprite cursor, _) = OptionsMenuLook.Lay(this, Session, data, depth: 10);
        (_cursor, _layer) = (cursor, layer);
        layer.AddChild(OptionsMenuLook.Heading(Session, data, Session.Text.Get("randomizer_heading"), 0, OptionsMenuLook.ScreenWidth));
        _rows = new MenuRows([.. Choices.Select((choice, row) => new MenuRows.Row(Session.Text.Get(choice), AtFoot: row == BackRow))],
            OptionsMenuLook.NameX, new MenuRows.Column(ValueX));
        layer.AddChild(_rows);
        ShowToggles();
        PlaceCursor();
        _fade = new ScreenFade { Name = "Fade", Layer = 20, Levels = data.FadeLevels };
        AddChild(_fade);
        _fade.FadeIn(_fade.Levels);
    }

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        (_cursor ?? throw NotShown()).Step();
        ScreenFade fade = _fade ?? throw NotShown();
        if (!fade.IsDone)
        {
            fade.Step();
            if (!fade.IsDone || _afterFade is not { } then)
                return this;
            _afterFade = null;
            return then();
        }

        if (_making is { } making)
        {
            if (!making.IsCompleted)
                return this;
            _making = null;
            Generation made = making.GetAwaiter().GetResult();
            if (made.Layout is { } layout)
            {
                // A world of MAP records the time of its own escape, which goes with the game.
                if (made.EscapeTime is { } escapeTime)
                    _newGameFacts.Add(Escape.ZebesTimeFact(escapeTime));
                if (layout.Heads.Count > 0)
                    _newGameFacts.AddRange(DoorHeads.EyesBeaten);
                FadeOutTo(() => GameLoad.OfNewGameAtGunship(_newGameFacts, layout));
                return this;
            }

            Say("randomizer_failed");
            return this;
        }

        if (input.AsksBack)
            return GoBack();

        (int? pointed, bool taken) = input.Pointer.Asks((_rows ?? throw NotShown()).RowAt(input.Pointer));
        if (pointed is { } row && row != _row)
        {
            MoveTo(row);
            if (!taken)
                return this;
        }

        taken = _tapTake.Taken(taken, input.Pointer.Tapped, () => (_rows ?? throw NotShown()).Flash(_row));
        int move = input.WasAsked(GameAction.MenuUp) ? Choices.Length - 1 : input.WasAsked(GameAction.MenuDown) ? 1 : 0;
        if (move != 0 && !taken)
        {
            MoveTo((_row + move) % Choices.Length);
            return this;
        }

        // Left and right step ROOM RANDOMIZE's and DIFFICULTY's choices back and on.
        int step = input.WasAsked(GameAction.MenuRight) ? 1 : input.WasAsked(GameAction.MenuLeft) ? -1 : 0;
        if (step != 0 && !taken && _row is (RoomsRow or DifficultyRow))
        {
            Sound(menu => menu.SelectSound);
            StepChoice(step);
            return this;
        }

        if (!taken && !input.WasPressed(GameAction.Confirm) && !input.WasPressed(GameAction.Pause))
            return this;
        Sound(menu => menu.SelectSound);
        switch (_row)
        {
            case ItemsRow:
                _items = !_items;
                ShowToggles();
                return this;
            case RoomsRow:
            case DifficultyRow:
                StepChoice(1);
                return this;
            case StartRow:
                Begin();
                return this;
            default:
                return GoBack();
        }
    }

    /// <summary>Begins the game: as authored, with its opening, with every feature off; or once a world of those on is made, at the gunship.</summary>
    private void Begin()
    {
        var chosen = new Features(_items, _rooms);
        if (!chosen.Any)
        {
            FadeOutTo(() => new Intro(_newGameFacts));
            return;
        }

        // Everything the worker reads is read here, on the game's own thread; the worker only reckons.
        RandomizerSettings settings = RandomizerFiles.Settings(Session.Content);
        settings.Difficulty = _difficulty;
        Logic logic = RandomizerFiles.Logic(Session.Content);
        Engine.World.WorldIndex index = Session.WorldIndex;
        MapPool maps = chosen.Rooms == RoomRandomizing.Map ? RandomizerFiles.Maps(Session.Content) : new MapPool();
        EscapeTimes escape = RandomizerFiles.Escape(Session.Content);
        Dictionary<string, ItemGrant> types = RandomizerFiles.Grants(Session.Content, index);
        int seed = System.Random.Shared.Next();
        _making = Task.Run(() => WorldRandomizer.Generate(chosen, settings, logic, index, maps, escape, file => types[file], seed));
        Say("randomizer_making");
    }

    /// <summary>Goes back to the page of difficulties.</summary>
    private RandomizerMode GoBack()
    {
        Sound(menu => menu.SelectSound);
        FadeOutTo(static () => new DifficultyMode());
        return this;
    }

    private void FadeOutTo(Func<GameMode> then)
    {
        ScreenFade fade = _fade ?? throw NotShown();
        fade.FadeOut(fade.Levels);
        _afterFade = then;
    }

    private void ShowToggles()
    {
        MenuRows rows = _rows ?? throw NotShown();
        rows.Show(ItemsRow, Session.Text.Get(_items ? "menu_on" : "menu_off"));
        rows.Show(RoomsRow, Session.Text.Get(RoomChoice().Words));
        rows.Show(DifficultyRow, Session.Text.Get(DifficultyChoice().Words));
    }

    /// <summary>Steps the choice of the row the cursor is on <paramref name="by"/> on, round again past either end, and says what the choice made does.</summary>
    private void StepChoice(int by)
    {
        if (_row == RoomsRow)
            _rooms = Stepped(RoomChoices, RoomChoice(), by).Rooms;
        else
            _difficulty = Stepped(DifficultyChoices, DifficultyChoice(), by).Difficulty;
        _said = null;
        ShowToggles();
        Describe();

        static T Stepped<T>(T[] choices, T from, int by) => choices[(Array.IndexOf(choices, from) + by + choices.Length) % choices.Length];
    }

    /// <summary>ROOM RANDOMIZE's choice as it stands.</summary>
    private (RoomRandomizing Rooms, string Words, string Description) RoomChoice() => RoomChoices.Single(choice => choice.Rooms == _rooms);

    /// <summary>DIFFICULTY's choice as it stands.</summary>
    private (RandomizerDifficulty Difficulty, string Words, string Description) DifficultyChoice() => DifficultyChoices.Single(choice => choice.Difficulty == _difficulty);

    private void MoveTo(int row)
    {
        _row = row;
        _said = null;
        Sound(menu => menu.MoveSound);
        PlaceCursor();
    }

    private void PlaceCursor()
    {
        CinematicSprite cursor = _cursor ?? throw NotShown();
        cursor.Place = (_rows ?? throw NotShown()).Choose(_row);
        cursor.ShowPlace();
        Describe();
    }

    /// <summary>Has the lines beneath the rows say the words named <paramref name="words"/> in place of the row's description.</summary>
    private void Say(string words)
    {
        _said = words;
        Describe();
    }

    /// <summary>Writes beneath the rows what is said, or what the feature the cursor is on does; on START and BACK, nothing.</summary>
    private void Describe()
    {
        ScreenLayer layer = _layer ?? throw NotShown();
        foreach (Label line in _description)
            line.QueueFree();
        _description.Clear();
        string? words = _said ?? _row switch
        {
            ItemsRow => "randomizer_items_description",
            RoomsRow => RoomChoice().Description,
            DifficultyRow => DifficultyChoice().Description,
            _ => null,
        };
        if (words is null)
            return;
        string[] lines = Session.Text.Get(words).Split('\n');
        for (int at = 0; at < lines.Length; at++)
        {
            int x = (OptionsMenuLook.ScreenWidth - lines[at].Length * OptionsMenuLook.CellWidth) / 2;
            Label line = OptionsMenuLook.Words($"Description{at}", lines[at], OptionsMenuLook.Lettering.Small, x, DescriptionY + at * DescriptionStep);
            layer.AddChild(line);
            _description.Add(line);
        }
    }

    private void Sound(Func<OptionsMenuData, string> sound) => Session.Sounds.Request(sound(_data ?? throw NotShown()), channel: "menu");

    private static InvalidOperationException NotShown() => new("The page of the randomizer has not been shown.");
}
