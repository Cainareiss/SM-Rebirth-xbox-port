using Engine.Actors.Components;
using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Ui;
using Game.Cinematics;
using Game.Settings;
using Godot;

namespace Game.Menus;

/// <summary>
/// The page a new game opens on, before its opening (#3038): DIFFICULTY, with NORMAL and HARD, in the look of the Godot
/// game's own menus (<see cref="OptionsMenuLook"/>). Up and down move between the two; confirm, or Start, chooses one,
/// and the opening follows, the game it begins kept on that difficulty with its file for the whole of it
/// (<see cref="HardModeRules"/>). Beneath the choices, a few lines in the small lettering say what the difficulty the cursor
/// is on is, and change as it moves (#4649). Cancel, or BACK (#4845), goes back to the options the game was started from. The pointer
/// marks the row it moves onto and chooses the one it presses (#4627). It fades in and out as the
/// options do. Under TAS SYNC no new game opens on it, as none does on the cartridge
/// (<see cref="SuperMetroid.CreateModeForNewGame"/>).
/// </summary>
public partial class DifficultyMode : GameMode
{
    /// <summary>
    /// The rows, top to bottom, each by the name of its words: the difficulties, what each is, a line at a time, named for it
    /// with "_description"; and BACK, which leaves the page as cancel does, so that it can be left by touch (#4845).
    /// </summary>
    private static readonly string[] Choices = ["difficulty_normal", "difficulty_hard", "menu_back"];

    private const int HardRow = 1, BackRow = 2;

    /// <summary>Where the description's first line stands, and how far apart its lines are.</summary>
    private const int DescriptionY = 104, DescriptionStep = 12;

    private readonly List<Label> _description = [];
    private ScreenLayer? _layer;

    private OptionsMenuData? _data;
    private CinematicSprite? _cursor;
    private MenuRows? _rows;
    private ScreenFade? _fade;
    private Func<GameMode>? _afterFade;
    private int _row;
    private readonly TapTake _tapTake = new();

    /// <inheritdoc/>
    protected override void Enter()
    {
        OptionsMenuData data = _data = new OptionsMenuData();
        Session.Content.ReadData(OptionsMenuLook.DataFile, data.Deserialize);
        (ScreenLayer layer, CinematicSprite cursor, _) = OptionsMenuLook.Lay(this, Session, data, depth: 10);
        _cursor = cursor;
        _layer = layer;
        // Its heading wrapped in the cartridge's frame over its choices in the large white lettering, as the options' (#4458).
        layer.AddChild(OptionsMenuLook.Heading(Session, data, Session.Text.Get("difficulty_heading"), 0, OptionsMenuLook.ScreenWidth));
        // BACK stands at the page's foot, below the description, as the file select's EXIT does (#4849).
        _rows = new MenuRows([.. Choices.Select((choice, row) => new MenuRows.Row(Session.Text.Get(choice), AtFoot: row == BackRow))], OptionsMenuLook.NameX, values: null);
        layer.AddChild(_rows);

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

        if (input.AsksBack)
            return GoBack();

        // The pointer marks the row it is on as it moves onto it, and a press there chooses it too.
        (int? pointed, bool taken) = input.Pointer.Asks((_rows ?? throw NotShown()).RowAt(input.Pointer));
        if (pointed is { } row && row != _row)
        {
            MoveTo(row);
            if (!taken)
                return this;
        }

        // A tap flashes what it takes, and takes it once the flash has played (#4838).
        taken = _tapTake.Taken(taken, input.Pointer.Tapped, () => (_rows ?? throw NotShown()).Flash(_row));

        // Up wins when both are pressed, as in the options.
        int move = input.WasAsked(GameAction.MenuUp) ? Choices.Length - 1 : input.WasAsked(GameAction.MenuDown) ? 1 : 0;
        if (move != 0 && !taken)
        {
            MoveTo((_row + move) % Choices.Length);
            return this;
        }

        if (!taken && !input.WasPressed(GameAction.Confirm) && !input.WasPressed(GameAction.Pause))
            return this;
        if (_row == BackRow)
            return GoBack();
        Sound(menu => menu.SelectSound);
        // The new game's layer begins as chosen for it on the file select, with the difficulty.
        var layer = new Dictionary<string, string>(Session.GameLayer);
        PlayerSettings.HardMode.Set(layer, _row == HardRow);
        // While a mod gives the randomizer, the page of its features comes between the difficulty and the opening.
        FadeOutTo(Randomizer.RandomizerSettings.AreIn(Session.Content) ? () => new RandomizerMode(layer) : () => new Intro(layer));
        return this;
    }

    /// <summary>Goes back to the choice of saved game, the cartridge's options not stopped at on the way (#4460).</summary>
    private DifficultyMode GoBack()
    {
        Sound(menu => menu.SelectSound);
        FadeOutTo(static () => new FileSelectMode());
        return this;
    }

    private void FadeOutTo(Func<GameMode> then)
    {
        ScreenFade fade = _fade ?? throw NotShown();
        fade.FadeOut(fade.Levels);
        _afterFade = then;
    }

    /// <summary>Moves the cursor onto <paramref name="row"/>, with the sound of it moving.</summary>
    private void MoveTo(int row)
    {
        _row = row;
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

    /// <summary>Writes beneath the choices what the difficulty the cursor is on is, each line in the middle of the screen; on BACK, nothing.</summary>
    private void Describe()
    {
        ScreenLayer layer = _layer ?? throw NotShown();
        foreach (Label line in _description)
            line.QueueFree();
        _description.Clear();
        if (_row == BackRow)
            return;
        string[] lines = Session.Text.Get(Choices[_row] + "_description").Split('\n');
        for (int at = 0; at < lines.Length; at++)
        {
            int x = (OptionsMenuLook.ScreenWidth - lines[at].Length * OptionsMenuLook.CellWidth) / 2;
            Label line = OptionsMenuLook.Words($"Description{at}", lines[at], OptionsMenuLook.Lettering.Small, x, DescriptionY + at * DescriptionStep);
            layer.AddChild(line);
            _description.Add(line);
        }
    }

    private void Sound(Func<OptionsMenuData, string> sound) => Session.Sounds.Request(sound(_data ?? throw NotShown()), channel: "menu");

    private static InvalidOperationException NotShown() => new("The page of difficulties has not been shown.");
}
