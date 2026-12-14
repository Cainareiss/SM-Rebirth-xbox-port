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
/// (<see cref="RandomizerSettings.AreIn"/>): RANDOMIZER, ITEMS, a toggle, and ROOM RANDOMIZE, a choice of NONE, MAP and
/// AREAS (#4930), each beginning as the settings have it, then START and BACK, in the look of the page of difficulties.
/// Confirm flips the toggle and steps the choice on, left and right step the choice back and on; START with nothing
/// randomized begins the game in the world as its scenes give it, with its opening, and with anything makes a
/// world of those features first (<see cref="WorldRandomizer"/>), on a worker of its own while the page says it is
/// making it, and begins the game in it at Samus's gunship, with no opening and no Ceres (#4925). A world that cannot be
/// made is said so, and the page stays for the toggles to be changed or
/// BACK, which goes to the difficulties. Beneath the rows, a few lines in the small lettering say what the feature the
/// cursor is on does: on ROOM RANDOMIZE, what the choice made does.
/// </summary>
public partial class RandomizerMode : GameMode
{
    /// <summary>The rows, top to bottom, each by the name of its words; a feature's description is named for it with "_description".</summary>
    private static readonly string[] Choices = ["randomizer_items", "randomizer_rooms", "randomizer_start", "menu_back"];

    private const int ItemsRow = 0, RoomsRow = 1, StartRow = 2, BackRow = 3;

    /// <summary>ROOM RANDOMIZE's choices in the order it steps through them, each by the words that name it and those that say what it does.</summary>
    private static readonly (RoomRandomizing Rooms, string Words, string Description)[] RoomChoices =
    [
        (RoomRandomizing.None, "menu_none", "randomizer_rooms_none_description"),
        (RoomRandomizing.Map, "randomizer_map", "randomizer_map_description"),
        (RoomRandomizing.Areas, "randomizer_areas", "randomizer_areas_description"),
    ];

    /// <summary>Where the description's first line stands, and how far apart its lines are.</summary>
    private const int DescriptionY = 124, DescriptionStep = 12;

    /// <summary>Where the toggles' ON and OFF stand.</summary>
    private const int ValueX = OptionsMenuLook.ScreenWidth - 7 * OptionsMenuLook.CellWidth;

    private readonly Dictionary<string, string> _newGameLayer;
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
    private Task<Generation>? _making;
    private string? _said;

    /// <summary>The page for a new game whose own layer of settings begins as <paramref name="newGameLayer"/> has it.</summary>
    public RandomizerMode(IReadOnlyDictionary<string, string> newGameLayer)
    {
        ArgumentNullException.ThrowIfNull(newGameLayer);
        _newGameLayer = new Dictionary<string, string>(newGameLayer);
    }

    /// <inheritdoc/>
    protected override void Enter()
    {
        RandomizerSettings settings = RandomizerSettings.In(Session.Content);
        (_items, _rooms) = (settings.Items, settings.RoomsAtFirst());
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
                // A world of MAP keeps the time of its own escape in the game's layer, which goes with the game.
                if (made.EscapeTime is { } escapeTime)
                    Escape.WorldsZebesTime.Set(_newGameLayer, escapeTime);
                FadeOutTo(() => GameLoad.OfNewGameAtGunship(_newGameLayer, layout));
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

        // Left and right step ROOM RANDOMIZE's choice back and on.
        int step = input.WasAsked(GameAction.MenuRight) ? 1 : input.WasAsked(GameAction.MenuLeft) ? -1 : 0;
        if (step != 0 && !taken && _row == RoomsRow)
        {
            Sound(menu => menu.SelectSound);
            StepRooms(step);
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
                StepRooms(1);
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
            FadeOutTo(() => new Intro(_newGameLayer));
            return;
        }

        // Everything the worker reads is read here, on the game's own thread; the worker only reckons.
        RandomizerSettings settings = RandomizerSettings.In(Session.Content);
        Logic logic = Logic.In(Session.Content);
        Engine.World.WorldIndex index = Session.WorldIndex;
        IReadOnlyList<PoolMap> maps = chosen.Rooms == RoomRandomizing.Map ? MapPool.In(Session.Content).Maps : [];
        EscapeTimes escape = EscapeTimes.In(Session.Content);
        Dictionary<string, ItemType> types = index.ItemTypes.Values.Distinct(StringComparer.Ordinal)
            .ToDictionary(file => file, file => ItemType.Read(Session.Content, file), StringComparer.Ordinal);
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
    }

    /// <summary>Steps ROOM RANDOMIZE's choice <paramref name="by"/> on, round again past either end, and says what the choice made does.</summary>
    private void StepRooms(int by)
    {
        int at = Array.FindIndex(RoomChoices, choice => choice.Rooms == _rooms);
        _rooms = RoomChoices[(((at + by) % RoomChoices.Length) + RoomChoices.Length) % RoomChoices.Length].Rooms;
        _said = null;
        ShowToggles();
        Describe();
    }

    /// <summary>ROOM RANDOMIZE's choice as it stands.</summary>
    private (RoomRandomizing Rooms, string Words, string Description) RoomChoice() => RoomChoices.Single(choice => choice.Rooms == _rooms);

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
