using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Game.Data;
using Godot;

namespace Game.Menus;

/// <summary>
/// How buttons are bound to actions (#4294), by the cartridge's controller settings: used by the options menu's Mapping
/// page and, where play is held to the cartridge's, by the cartridge's own page of buttons. With the mark on an
/// action's row the next button pressed becomes that row's: a button of one of the cartridge's controls puts the row's
/// action of play on that control, the action that was there taking the one it leaves, and any other button becomes the
/// button of the control the row's action is on. An item button of the control style (#4295), the GBA style's ARM, and
/// each of the player's directions (#4747) has a control of its own, which takes any button: one of a cartridge's
/// control's the control gives up (#4457), and one another control of its own has that one gives up. Start keeps its
/// button; so do the menus' directions, on the cartridge's own page, which the cartridge's are. Putting the standard
/// buttons back puts every control back as a new player has it.
/// </summary>
public sealed class ButtonMapping
{
    private readonly GameSession _session;

    /// <summary>Whether the menus' directions keep their buttons, as on the cartridge's own page of buttons.</summary>
    private readonly bool _keepsMenuDirections;

    /// <summary>The axes that read as pushed as the page of buttons was come to, each as a binding writes it: they rest there, and are no press.</summary>
    private readonly HashSet<string> _restingAxes = [];

    /// <summary>Whether the last key or button pressed was a controller's.</summary>
    private bool _onController;

    /// <summary>
    /// The mapping of <paramref name="session"/>'s options; one that gives no row a button of the menus' directions
    /// where <paramref name="keepsMenuDirections"/>, as the cartridge's own page of buttons, whose rows take a press at once.
    /// </summary>
    public ButtonMapping(GameSession session, bool keepsMenuDirections)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _keepsMenuDirections = keepsMenuDirections;
    }

    /// <summary>Whether a button has been bound, or the standard ones put back, which the options keep.</summary>
    public bool Changed { get; private set; }

    /// <summary>The cartridge's controls, which the actions of play share out between them.</summary>
    private static IReadOnlyList<string> PlayControls => Controls.All;

    private static IReadOnlyList<string> PlayActions => [.. Actions.Play.Select(action => action.Name)];

    /// <summary>The controls of their own that the item buttons, ARM and the player's directions are on.</summary>
    private static IReadOnlyList<string> OwnControls =>
        [.. Actions.ItemButtons.Select(button => button.Action.Name), Actions.Arm.Name, .. DirectionControls];

    /// <summary>The controls the player's directions are on, each its own.</summary>
    private static IReadOnlyList<string> DirectionControls => [.. GameAction.Directions.Select(direction => direction.Name)];

    /// <summary>
    /// The Mapping page's rows, each the name of its words and its action, for the control style set: the player's four directions
    /// (#4747); the cartridge's seven, but item select and item cancel in the Modern, where each item has its button and
    /// there is nothing to cycle through (#4455, #4456); then the five item buttons (SELECT and the item in the Classic
    /// and GBA styles, the item alone in the Modern), then ARM in the GBA.
    /// </summary>
    public static IReadOnlyList<(string Words, GameAction Action)> Rows(string style)
    {
        var rows = new List<(string, GameAction)>
        {
            ("mapping_up", GameAction.Up), ("mapping_down", GameAction.Down), ("mapping_left", GameAction.Left), ("mapping_right", GameAction.Right),
            ("mapping_shot", GameAction.Attack), ("mapping_jump", GameAction.Jump), ("mapping_dash", Actions.Run),
        };
        if (style != "MODERN")
            rows.AddRange([("mapping_item_select", Actions.ItemSelect), ("mapping_item_cancel", Actions.ItemCancel)]);
        rows.AddRange([("mapping_angle_up", Actions.AngleUp), ("mapping_angle_down", Actions.AngleDown)]);

        // In the Classic and GBA styles each item's row is SELECT and the item, the Super Missile the cartridge's SUPER
        // alone, so that every row fits beside its button.
        string[] items = ["missile", "super_missile", "power_bomb", "xray", "grapple"];
        for (int index = 0; index < items.Length; index++)
            rows.Add((style == "MODERN" ? $"mapping_{items[index]}" : $"mapping_select_{items[index]}", Actions.ItemButtons[index].Action));
        if (style == "GBA")
            rows.Add(("mapping_arm", Actions.Arm));
        return rows;
    }

    /// <summary>Takes note of which device the player is on: whichever they last pressed a key or a button of.</summary>
    public void NoteDevice(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.ButtonsPressed.LastOrDefault(button => !button.StartsWith("axis:", StringComparison.Ordinal)) is { } last)
            _onController = !last.StartsWith("key:", StringComparison.Ordinal);
    }

    /// <summary>Takes note, as a page of buttons is come to, of the axes that rest past their mark there.</summary>
    public void BeginTaking()
    {
        _restingAxes.Clear();
        var read = new ControllerInput(_session.Options);
        foreach (int controller in Controllers.Read())
        {
            for (int axis = 0; axis < ControllerInput.Axes; axis++)
            {
                float pushed = read.GetJoyAxis(controller, axis);
                if (Math.Abs(pushed) >= Options.AxisPressed)
                    _restingAxes.Add(Options.AxisButton(axis, pushed > 0));
            }
        }
    }

    /// <summary>
    /// The button pressed this update, as it comes from the device: a key, a controller's button, or a controller's
    /// axis pushed, which is how a trigger and some pads' shoulder buttons reach the game; the last of the update's, as
    /// each takes the place of the one before; an axis that rests pushed is no press. None if there is none.
    /// </summary>
    public string? Pressed(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input.ButtonsPressed.LastOrDefault(button => !_restingAxes.Contains(button));
    }

    /// <summary>The button that gives <paramref name="action"/>, as a row names it: of the device the player is on where it has one of each.</summary>
    public string ButtonOf(GameAction action) => NameOf(_session.Options, _session.Text, action.Name, _onController);

    /// <summary>
    /// The button that gives the action named <paramref name="action"/>, as the Mapping page names it: a controller's
    /// where <paramref name="onController"/> and it has one, a key's where not and it has one, else whichever it has; NONE
    /// where it has none. Words are in <paramref name="text"/>.
    /// </summary>
    public static string NameOf(Options options, GameText text, string action, bool onController)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(text);
        IReadOnlyList<string> buttons = options.ButtonsOf(action);
        if (buttons.Count == 0)
            return text.Get("mapping_none");
        FaceLabels labels = Controllers.Held is int controller ? ControllerInput.LabelsOf(options, controller) : FaceLabels.Xbox;
        return Named(text, buttons.FirstOrDefault(button => button.StartsWith("key:", StringComparison.Ordinal) != onController) ?? buttons[0], labels);
    }

    /// <summary>
    /// Makes <paramref name="pressed"/> the button of <paramref name="action"/>'s row, and says whether the row took it: a
    /// button of Start it does not, nor one of the menus' directions where they keep theirs.
    /// </summary>
    public bool Bind(GameAction action, string pressed)
    {
        ArgumentException.ThrowIfNullOrEmpty(pressed);
        Options options = _session.Options;
        if (KeptButtons().Contains(pressed))
            return false;
        string? playControl = PlayControls.FirstOrDefault(control => (options.Bindings.GetValueOrDefault(control) ?? []).Contains(pressed));
        if (PlayActions.Contains(action.Name))
        {
            if (playControl is not null)
            {
                options.PutOn(action.Name, playControl, PlayActions);
            }
            else
            {
                LetGo(pressed);
                options.Bindings[options.ControlOf(action.Name)] = [pressed];
            }
        }
        else
        {
            // An item button or a direction takes the button pressed from whichever control has it, a cartridge's
            // control too: on a controller each of its buttons is one of theirs (#4457).
            if (playControl is not null)
                options.Bindings[playControl] = [.. options.Bindings[playControl].Where(button => button != pressed)];
            LetGo(pressed);
            options.Bindings[action.Name] = [pressed];
        }

        options.ApplyBindings(_session.Definition.AllActions);
        Changed = true;
        return true;
    }

    /// <summary>
    /// Puts back every control as a new player has it: each action of play on the control a new file has it on, with
    /// the standard button of the device the player is on, the item buttons with none, ARM with its own and the
    /// directions with all of theirs, the keys', the D-pad's and the stick's.
    /// </summary>
    public void Reset()
    {
        Options options = _session.Options;
        foreach ((string action, string control) in _session.Definition.StandardControls)
            options.Controls[action] = control;
        options.RestoreBindings(PlayControls, _session.Definition.StandardBindings);
        options.KeepOneButton(PlayControls, _onController);
        foreach (string control in OwnControls)
            options.Bindings.Remove(control);
        options.RestoreBindings([Actions.Arm.Name, .. DirectionControls], _session.Definition.StandardBindings);
        options.ApplyBindings(_session.Definition.AllActions);
        Changed = true;
    }

    /// <summary>
    /// Leaves each of the cartridge's controls one button, as its page of buttons shows them: a control that still has
    /// its standard two, a key and a controller's, keeps the one of the device the player is on.
    /// </summary>
    public void KeepOneButton()
    {
        _session.Options.KeepOneButton(PlayControls, _onController);
        _session.Options.ApplyBindings(_session.Definition.AllActions);
    }

    /// <summary>
    /// A button as a row names it: a key by its name; a controller's face button by what is printed on it, as a controller
    /// labelled <paramref name="labels"/> prints it (<see cref="FaceButtons.GlyphOf"/>), Xbox's coloured letters by their letters; any other as PAD and its number;
    /// an axis as AXIS, its number and its way. A face button bound before #4896 (<see cref="Options.IsOldFaceButton"/>)
    /// is named nothing: the row is blank until the player binds it again, though the button still gives the control.
    /// </summary>
    private static string Named(GameText text, string button, FaceLabels labels)
    {
        string[] parts = button.Split(':', 2);
        return parts[0] switch
        {
            "key" => parts[1].ToUpperInvariant(),
            "face" when Options.FacePlaceOf(button) is int place
                && FaceButtons.GlyphOf(labels == FaceLabels.XboxColoured ? FaceLabels.Xbox : labels, place) is { } face => face.Length == 1 ? face.ToUpperInvariant() : text.Get($"mapping_{face}"),
            "pad" when Options.IsOldFaceButton(button) => "",
            "pad" => text.Get("mapping_pad", ("number", parts[1])),
            "axis" => text.Get("mapping_axis", ("number", parts[1])),
            _ => throw new InvalidDataException($"The binding \"{button}\" is not a key's, a controller button's or an axis's."),
        };
    }

    /// <summary>
    /// The buttons no row can be given: Start's, and where they keep theirs, those that move about the menus, which the
    /// cartridge's page keeps as they are.
    /// </summary>
    private HashSet<string> KeptButtons()
    {
        IEnumerable<GameAction> kept = _keepsMenuDirections
            ? [GameAction.Pause, GameAction.MenuUp, GameAction.MenuDown, GameAction.MenuLeft, GameAction.MenuRight]
            : [GameAction.Pause];
        return [.. kept.SelectMany(action => _session.Options.ButtonsOf(action.Name))];
    }

    /// <summary>Takes <paramref name="pressed"/> off every control of its own that has it, so that no two give one button.</summary>
    private void LetGo(string pressed)
    {
        foreach (string control in OwnControls)
        {
            if (_session.Options.Bindings.TryGetValue(control, out List<string>? bound))
                bound.Remove(pressed);
        }
    }
}
