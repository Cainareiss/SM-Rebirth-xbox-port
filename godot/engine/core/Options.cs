using Engine.Input;
using Godot;
using Rebirth.Json;

namespace Engine.Core;

/// <summary>
/// The player's settings: which buttons stand for which control, which control each action is on, and the home layer
/// of the game's own settings. They are kept in one plain text file outside any save slot, and do not change during an
/// update. A control is a button of the game's own controller, by name. An action is on one control: its own, of the
/// action's name, unless the game puts it on another (<see cref="Controls"/>); the player's keys and controller's
/// buttons are bound to controls (<see cref="Bindings"/>). So what a game keeps of its controls with a save, which
/// control each of its actions is on, is apart from what belongs to the machine it is played on. A save carries the
/// controls as they stood when it was made (<see cref="SaveData.Controls"/>), for a game that gives a chosen save's
/// back to the options.
/// </summary>
/// <remarks>
/// The file is written as it was before the game wrote its own JSON (#4793), with names as the code declares them, so
/// that the options players hold read as they did. A value an older file lacks is read as missing, and a value an older
/// file holds that the game no longer has is passed over.
/// </remarks>
[JsonSerializable]
[JsonNaming(JsonCase.Pascal)]
[JsonTolerant]
public sealed partial class Options
{
    /// <summary>The file the options were loaded from; empty when they were not loaded from one.</summary>
    private string _file = "";

    /// <summary>
    /// The home layer of the game's own settings (<see cref="LayeredSettings"/>): values by name as text, set before a
    /// game is begun, which every new game starts from.
    /// </summary>
    public Dictionary<string, string> Settings => KeptSettings ??= [];

    /// <summary>The home layer as the file keeps it: missing from a file older than v1.2.0.</summary>
    [JsonName("Settings")]
    private Dictionary<string, string>? KeptSettings { get; set; }

    /// <summary>
    /// The control each action is on, by the action's name, for the actions a game puts on a control other than
    /// their own.
    /// </summary>
    [JsonIgnore]
    public Dictionary<string, string> Controls
    {
        get => KeptControls ??= [];
        set => KeptControls = value;
    }

    /// <summary>The controls as the file keeps them: missing from a file RecompLauncher wrote, which holds its settings alone (#4876).</summary>
    [JsonName("Controls")]
    private Dictionary<string, string>? KeptControls { get; set; }

    /// <summary>
    /// The buttons bound to each control, by the control's name. A keyboard key is written "key:" and its name, such
    /// as "key:Space"; a controller's face button "face:" and where it lies, Godot's numbers for the places, 0 at the
    /// bottom, 1 to the right, 2 to the left and 3 at the top (<see cref="FaceButton"/>); any other controller button
    /// "pad:" and its number; a controller's axis pushed one way "axis:", its
    /// number and "+" or "-", such as "axis:5+", which is how a trigger, a stick or a pad that reports itself as axes
    /// is bound. A controller's binding holds for whichever controller is used. A control's standard buttons are a
    /// key and a controller's button, so that either works, and for the player's directions the left stick as well;
    /// one the player has set has the one button they pressed. A face button bound before #4896 is written "pad:" and
    /// the number Godot gave it (<see cref="IsOldFaceButton"/>): it is read as it was, never written again, and shown
    /// as nothing until the player binds that control again.
    /// </summary>
    public Dictionary<string, List<string>> Bindings => KeptBindings ??= [];

    /// <summary>The bindings as the file keeps them: missing from a file RecompLauncher wrote, which holds its settings alone (#4876).</summary>
    [JsonName("Bindings")]
    private Dictionary<string, List<string>>? KeptBindings { get; set; }

    /// <summary>
    /// The layouts the player made for controllers that report their controls wrongly (#4753), each by the id of the
    /// controller's kind (<see cref="ControllerInput.IdOf"/>): each control of the standard controller, by its binding, and what
    /// of the controller as Godot gives it gives that control. A controller with a layout is read through it
    /// (<see cref="ControllerInput"/>).
    /// </summary>
    public Dictionary<string, Dictionary<string, PadSource>> Layouts => KeptLayouts ??= [];

    /// <summary>The layouts as the file keeps them: missing from a file older than v1.3.0.</summary>
    [JsonName("Layouts")]
    private Dictionary<string, Dictionary<string, PadSource>>? KeptLayouts { get; set; }

    /// <summary>
    /// What the player said the face buttons of each kind of controller are labelled (<see cref="FaceLabels"/>), by
    /// the id of the controller's kind (<see cref="ControllerInput.IdOf"/>) and the labels' name; a kind not in it takes
    /// the default (<see cref="FaceLabels.Default"/>). The labels decide which button the menus confirm on and which
    /// glyphs show (<see cref="FaceButtons"/>).
    /// </summary>
    public Dictionary<string, string> LabelsByKind => KeptFaceLabels ??= [];

    /// <summary>The face buttons' labels as the file keeps them: missing from a file older than this.</summary>
    [JsonName("FaceLabels")]
    private Dictionary<string, string>? KeptFaceLabels { get; set; }

    /// <summary>What the player has said the face buttons of the kind of controller <paramref name="id"/> are labelled, the default among them.</summary>
    public FaceLabels ChosenLabels(string id) => FaceButtons.Parse(LabelsByKind.GetValueOrDefault(id));

    /// <summary>Says the face buttons of the kind of controller <paramref name="id"/> are labelled <paramref name="labels"/>; the default is kept as nothing.</summary>
    public void Label(string id, FaceLabels labels)
    {
        if (labels == FaceLabels.Default)
            LabelsByKind.Remove(id);
        else
            LabelsByKind[id] = labels.ToString();
    }

    /// <summary>
    /// The engine's bindings for the controls of its own actions, which a game or a player may replace: a game by
    /// naming other standard buttons for a control (<see cref="Load"/>), a player by choosing.
    /// </summary>
    public static Dictionary<string, List<string>> StandardBindings => new()
    {
        // The player's directions are on the arrow keys, the D-pad and the left stick (#4747).
        [GameAction.Left.Name] = ["key:Left", "pad:13", "axis:0-"],
        [GameAction.Right.Name] = ["key:Right", "pad:14", "axis:0+"],
        [GameAction.Up.Name] = ["key:Up", "pad:11", "axis:1-"],
        [GameAction.Down.Name] = ["key:Down", "pad:12", "axis:1+"],
        [GameAction.Jump.Name] = ["key:X", "face:0"],
        [GameAction.Attack.Name] = ["key:Z", "face:2"],
        [GameAction.Pause.Name] = ["key:Enter", "pad:6"],
        [GameAction.Confirm.Name] = ["key:X"],
        [GameAction.Cancel.Name] = ["key:Z"],
    };

    /// <summary>
    /// The menus' directions, each with the player's direction of the same way, whose buttons it has as well, and the
    /// buttons it always has: its arrow key and its D-pad button. They are no control, so nothing the player binds
    /// takes those from the menus, and the menus can always be moved about (#4747).
    /// </summary>
    private static readonly Dictionary<string, (string Player, string[] Always)> MenuDirections = new()
    {
        [GameAction.MenuLeft.Name] = (GameAction.Left.Name, ["key:Left", "pad:13"]),
        [GameAction.MenuRight.Name] = (GameAction.Right.Name, ["key:Right", "pad:14"]),
        [GameAction.MenuUp.Name] = (GameAction.Up.Name, ["key:Up", "pad:11"]),
        [GameAction.MenuDown.Name] = (GameAction.Down.Name, ["key:Down", "pad:12"]),
    };

    /// <summary>
    /// The version of the file's layout. 1 from #4747, when the player's directions became controls the player binds:
    /// a file before it holds the directions' standard buttons of then, which no player chose, and they are read as
    /// unbound, to be given the standard buttons of now.
    /// </summary>
    [JsonName("Version")]
    private int? KeptVersion { get; set; }

    /// <summary>The version of the file's layout this game writes (<see cref="Version"/>).</summary>
    private const int CurrentVersion = 1;

    /// <summary>
    /// How the controllers' sticks are read as directions, as the game's settings put it while it is played (#4747);
    /// not kept in the file. A binding of a stick's axis is held as the stick reads, not by the axis alone.
    /// </summary>
    [JsonIgnore]
    public StickReading Stick { get; set; } = StickReading.Standard;

    /// <summary>The control an action is on: the one the game put it on, or its own, of the action's name.</summary>
    public string ControlOf(string action) => Controls.GetValueOrDefault(action, action);

    /// <summary>
    /// The buttons that give an action now: those bound to the control it is on; for one of the menus' directions, its
    /// own buttons and those of the player's direction of the same way.
    /// </summary>
    public IReadOnlyList<string> ButtonsOf(string action) =>
        MenuDirections.TryGetValue(action, out (string Player, string[] Always) menu)
            ? [.. menu.Always.Union(ButtonsOf(menu.Player))]
            : Bindings.GetValueOrDefault(ControlOf(action)) ?? [];

    /// <summary>
    /// Reads the options kept in <paramref name="file"/>, or new ones when there is no such file yet. A control with no
    /// binding yet is bound to its standard buttons: those <paramref name="gameStandard"/> gives it, the game's own
    /// controls and any of the engine's the game puts elsewhere, or else the engine's (<see cref="StandardBindings"/>).
    /// A control the file binds keeps its binding.
    /// </summary>
    /// <exception cref="InvalidDataException">The file cannot be read as options.</exception>
    public static Options Load(string file, IReadOnlyDictionary<string, List<string>> gameStandard)
    {
        ArgumentNullException.ThrowIfNull(gameStandard);
        try
        {
            var options = new Options();
            if (File.Exists(file))
                options.Deserialize(File.ReadAllText(file));
            else
                options.KeptVersion = CurrentVersion;

            // A file older than the version's own has none, and is of version 0.
            if ((options.KeptVersion ?? 0) < CurrentVersion)
            {
                foreach (GameAction direction in GameAction.Directions)
                    options.Bindings.Remove(direction.Name);
                options.KeptVersion = CurrentVersion;
            }

            foreach ((string control, List<string> buttons) in gameStandard)
                options.Bindings.TryAdd(control, [.. buttons]);
            foreach ((string control, List<string> buttons) in StandardBindings)
                options.Bindings.TryAdd(control, buttons);
            options._file = file;
            return options;
        }
        catch (JsonReadException exception)
        {
            throw new InvalidDataException($"The options file {file} cannot be read: {exception.Message}", exception);
        }
    }

    /// <summary>Puts each action in <paramref name="controls"/> that is on no control of the game's yet on the one given for it.</summary>
    public void AddMissingControls(IReadOnlyDictionary<string, string> controls)
    {
        ArgumentNullException.ThrowIfNull(controls);
        foreach ((string action, string control) in controls)
            Controls.TryAdd(action, control);
    }

    /// <summary>Writes the options to the file they were loaded from.</summary>
    /// <exception cref="InvalidOperationException">They were not loaded from a file.</exception>
    public void Save()
    {
        if (_file.Length == 0)
            throw new InvalidOperationException("These options were not loaded from a file, so there is nowhere to save them.");
        Save(_file);
    }

    /// <summary>Writes the options to <paramref name="file"/>.</summary>
    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)) ?? ".");
        File.WriteAllText(file, Serialize());
    }

    /// <summary>
    /// Puts into Godot's input map, for each action in <paramref name="actions"/>, the keys bound to the control it is
    /// on, in place of what the map held for it. A controller's bindings are not put in the map: the devices read the
    /// controllers themselves, each through its layout where the player made one (<see cref="ControllerInput"/>,
    /// <see cref="DeviceInputSource"/>). An action whose control has no key is in the map with nothing bound.
    /// </summary>
    /// <exception cref="InvalidDataException">A binding is not written in a way that can be read.</exception>
    public void ApplyBindings(IEnumerable<GameAction> actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        foreach (GameAction action in actions)
        {
            if (!InputMap.HasAction(action.Name))
                InputMap.AddAction(action.Name);
            InputMap.ActionEraseEvents(action.Name);
            foreach (string button in ButtonsOf(action.Name))
            {
                if (ReadKey(action.Name, button) is { } key)
                    InputMap.ActionAddEvent(action.Name, key);
            }
        }
    }

    /// <summary>How far an axis must be pushed, of its whole reach, to count as pressed.</summary>
    public const float AxisPressed = 0.5f;

    /// <summary>The key a press is, as a binding writes it, where it is a key going down; null for anything else.</summary>
    public static string? KeyOf(InputEvent @event) =>
        @event is InputEventKey { Pressed: true, Echo: false } key ? $"key:{OS.GetKeycodeString(key.Keycode)}" : null;

    /// <summary>The binding of an axis pushed one way.</summary>
    public static string AxisButton(int axis, bool positive) => $"axis:{axis}{(positive ? "+" : "-")}";

    private static bool IsKey(string button) => button.StartsWith("key:", StringComparison.Ordinal);

    /// <summary>The binding of a controller's face button by where it lies, Godot's 0 at the bottom, 1 to the right, 2 to the left and 3 at the top.</summary>
    public static string FaceButton(int place) => $"face:{place}";

    /// <summary>
    /// The place a binding of a face button (<see cref="FaceButton"/>) names; none for any other binding, and none for
    /// a face button bound before #4896 (<see cref="IsOldFaceButton"/>).
    /// </summary>
    public static int? FacePlaceOf(string button) =>
        button.StartsWith("face:", StringComparison.Ordinal) && int.TryParse(button["face:".Length..], System.Globalization.CultureInfo.InvariantCulture, out int place) ? place : null;

    /// <summary>
    /// Whether <paramref name="button"/> is a face button as the options bound it before #4896, by the number Godot
    /// gives it, "pad:0" to "pad:3": read as Godot gives that number, whatever is printed on it or where it lies; never
    /// written now, so a binding the player makes takes the face button by where it lies (<see cref="FaceButton"/>).
    /// </summary>
    public static bool IsOldFaceButton(string button) =>
        button.StartsWith("pad:", StringComparison.Ordinal)
        && int.TryParse(button["pad:".Length..], System.Globalization.CultureInfo.InvariantCulture, out int number) && number is >= 0 and <= 3;

    /// <summary>
    /// Puts an action on a control. Among the actions of <paramref name="keptApart"/>, when the action is one of
    /// them, no two are on one control: the one that was on this control takes the one this action leaves, so the two
    /// swap.
    /// </summary>
    public void PutOn(string action, string control, IReadOnlyCollection<string> keptApart)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(control);
        ArgumentNullException.ThrowIfNull(keptApart);
        string left = ControlOf(action);
        if (left == control)
            return;
        Controls[action] = control;
        if (!keptApart.Contains(action))
            return;
        foreach (string other in keptApart)
        {
            if (other != action && ControlOf(other) == control)
                Controls[other] = left;
        }
    }

    /// <summary>
    /// Leaves each of <paramref name="controls"/> one button: a controller's, when the player is on one and the
    /// control has one, a key otherwise, and failing that the first it has. A control's standard buttons name one
    /// for the keyboard and one for a controller, so that either works before anything is chosen; a control the
    /// player sets has one, and this settles which, by the device they are using.
    /// </summary>
    public void KeepOneButton(IEnumerable<string> controls, bool onController)
    {
        ArgumentNullException.ThrowIfNull(controls);
        foreach (string control in controls)
        {
            if (!Bindings.TryGetValue(control, out List<string>? held) || held.Count <= 1)
                continue;
            Bindings[control] = [held.FirstOrDefault(button => IsKey(button) != onController) ?? held[0]];
        }
    }

    /// <summary>
    /// Puts back the buttons each of <paramref name="controls"/> has until the player chooses otherwise: the engine's
    /// own for the controls of its actions and <paramref name="gameStandard"/> for the game's.
    /// </summary>
    /// <exception cref="InvalidOperationException">A control has no standard buttons.</exception>
    public void RestoreBindings(IEnumerable<string> controls, IReadOnlyDictionary<string, List<string>> gameStandard)
    {
        ArgumentNullException.ThrowIfNull(controls);
        ArgumentNullException.ThrowIfNull(gameStandard);
        Dictionary<string, List<string>> engineStandard = StandardBindings;
        foreach (string control in controls)
        {
            List<string> standard = gameStandard.GetValueOrDefault(control) ?? engineStandard.GetValueOrDefault(control)
                ?? throw new InvalidOperationException($"The control \"{control}\" has no standard buttons to be put back.");
            Bindings[control] = [.. standard];
        }
    }

    /// <summary>A binding's text as the key it stands for; null for a controller's button or axis, which is read by the devices.</summary>
    /// <exception cref="InvalidDataException">The binding is not written in a way that can be read.</exception>
    private static InputEventKey? ReadKey(string action, string button)
    {
        string[] parts = button.Split(':', 2);
        if (parts.Length == 2 && parts[0] == "key")
        {
            Key key = OS.FindKeycodeFromString(parts[1]);
            if (key == Key.None)
                throw new InvalidDataException($"The binding \"{button}\" for \"{action}\" names no key.");
            return new InputEventKey { Keycode = key };
        }

        if (parts.Length == 2 && parts[0] == "pad" && int.TryParse(parts[1], out int number) && number >= 0)
            return null;
        if (FacePlaceOf(button) is >= 0 and < FaceButtons.Count)
            return null;
        if (parts.Length == 2 && parts[0] == "axis" && parts[1].Length >= 2 && parts[1][^1] is '+' or '-'
            && int.TryParse(parts[1][..^1], out int axis) && axis >= 0)
        {
            return null;
        }

        throw new InvalidDataException(
            $"The binding \"{button}\" for \"{action}\" is not \"key:\" and a key's name, \"face:\" and a face button's place, \"pad:\" and a button's number, or \"axis:\", an axis's number and \"+\" or \"-\".");
    }
}
