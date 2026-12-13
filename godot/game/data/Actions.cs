using Engine.Input;

namespace Game.Data;

/// <summary>The actions this game adds to the engine's own. Samus's states read these, never buttons.</summary>
public static class Actions
{
    /// <summary>Run.</summary>
    public static GameAction Run { get; } = new("run");

    /// <summary>Move on to the next item.</summary>
    public static GameAction ItemSelect { get; } = new("item_select");

    /// <summary>
    /// Whether <paramref name="input"/> asks a menu for item select's own doing (the pause screen's debug page, game over's
    /// YES/NO, the save map's wait): item select pressed, but not with confirm, as one button the player mapped both to
    /// gives them; that press is confirm's, which the menus keep.
    /// </summary>
    public static bool AsksItemSelectInMenu(GameInput input) => input.WasPressed(ItemSelect) && !input.WasPressed(GameAction.Confirm);

    /// <summary>Put the selected item away.</summary>
    public static GameAction ItemCancel { get; } = new("item_cancel");

    /// <summary>Aim diagonally up.</summary>
    public static GameAction AngleUp { get; } = new("angle_up");

    /// <summary>Aim diagonally down.</summary>
    public static GameAction AngleDown { get; } = new("angle_down");

    /// <summary>The Missile's item button (#4295): its SELECT in the Classic and GBA control styles, its use in the Modern.</summary>
    public static GameAction Missile { get; } = new("missile");

    /// <summary>The Super Missile's item button.</summary>
    public static GameAction SuperMissile { get; } = new("super_missile");

    /// <summary>The Power Bomb's item button.</summary>
    public static GameAction PowerBomb { get; } = new("power_bomb");

    /// <summary>The X-ray scope's item button.</summary>
    public static GameAction Xray { get; } = new("xray");

    /// <summary>The grapple beam's item button.</summary>
    public static GameAction Grapple { get; } = new("grapple");

    /// <summary>The GBA control style's ARM: held, the item chosen is in her hand.</summary>
    public static GameAction Arm { get; } = new("arm");

    /// <summary>The item buttons, each with the thing it selects, in the order the Mapping page lists them.</summary>
    public static IReadOnlyList<(GameAction Action, string Item)> ItemButtons { get; } =
    [
        (Missile, Amounts.Missiles), (SuperMissile, Amounts.SuperMissiles), (PowerBomb, Amounts.PowerBombs),
        (Xray, Equipment.XrayScope), (Grapple, Equipment.GrappleBeam),
    ];

    /// <summary>Every one of them that a button gives.</summary>
    public static IReadOnlyList<GameAction> All { get; } =
        [Run, ItemSelect, ItemCancel, AngleUp, AngleDown, Missile, SuperMissile, PowerBomb, Xray, Grapple, Arm];

    /// <summary>
    /// Pausing on the equipment page, not the map: what the pointer presses on the HUD's energy (#4627), with the pause.
    /// No button gives it.
    /// </summary>
    public static GameAction PauseOnEquipment { get; } = new("pause_on_equipment");

    /// <summary>
    /// Choosing an item, each with the thing it chooses: what the pointer presses on the item's icon on the HUD (#4627).
    /// The item goes into her hand, or, in her hand already, is put away for the beam. No button gives them.
    /// </summary>
    public static IReadOnlyList<(GameAction Action, string Item)> HudChoices { get; } =
    [
        .. new[] { Amounts.Missiles, Amounts.SuperMissiles, Amounts.PowerBombs, Equipment.GrappleBeam, Equipment.XrayScope }
            .Select(item => (new GameAction("choose_" + item), item)),
    ];

    /// <summary>
    /// The seven actions of play, which the player puts on the controller's buttons, one on each, in the order the options
    /// page lists them: the shot, the jump, and this game's own.
    /// </summary>
    public static IReadOnlyList<GameAction> Play { get; } = [GameAction.Attack, GameAction.Jump, Run, ItemSelect, ItemCancel, AngleUp, AngleDown];

    /// <summary>
    /// The control each action of play is on in a new game: the cartridge's own layout of its controller's seven
    /// buttons that can be given an action. The cartridge keeps which is on which with each saved game, and so does
    /// this game where play is held to the cartridge's (<see cref="Engine.Core.SaveData.Controls"/>,
    /// <see cref="Menus.FileSelectMode.TakeSlotControls"/>).
    /// </summary>
    public static Dictionary<string, string> StandardControls => new()
    {
        [GameAction.Attack.Name] = Controls.X,
        [GameAction.Jump.Name] = Controls.A,
        [Run.Name] = Controls.B,
        [ItemSelect.Name] = Controls.Select,
        [ItemCancel.Name] = Controls.Y,
        [AngleUp.Name] = Controls.R,
        [AngleDown.Name] = Controls.L,
    };

    /// <summary>
    /// The buttons each of the cartridge's controls is bound to until the player chooses otherwise: a key, and the
    /// button of a controller that lies where the control lies on the cartridge's own (its A to the right, its B at
    /// the bottom, its X at the top, its Y to the left). The menus' confirming and cancelling are the engine's actions,
    /// on the cartridge's keys for A and B; on a controller they follow the letters printed on it, confirming on its A
    /// and cancelling on its B wherever those lie (<see cref="FaceButtons.MenuButton"/>). (Start, the engine's pause,
    /// confirms too, as the menus themselves say.)
    /// </summary>
    public static Dictionary<string, List<string>> StandardBindings => new()
    {
        [GameAction.Confirm.Name] = ["key:X"],
        [GameAction.Cancel.Name] = ["key:Z"],
        [Controls.A] = ["key:X", "face:1"],
        [Controls.B] = ["key:C", "face:0"],
        [Controls.X] = ["key:Z", "face:3"],
        [Controls.Y] = ["key:S", "face:2"],
        [Controls.Select] = ["key:A", "pad:4"],
        [Controls.R] = ["key:D", "pad:10"],
        [Controls.L] = ["key:F", "pad:9"],
        // The GBA style's ARM is on a control of its own: the right trigger, and a key beside the cartridge's.
        [Arm.Name] = ["key:E", "axis:5+"],
    };
}

/// <summary>
/// The buttons of the cartridge's controller that an action of play can be on, by the names the options keep them
/// under. The directions and Start are not among them: the cartridge keeps those as they are.
/// </summary>
public static class Controls
{
    /// <summary>The A button.</summary>
    public const string A = "a";

    /// <summary>The B button.</summary>
    public const string B = "b";

    /// <summary>The X button.</summary>
    public const string X = "x";

    /// <summary>The Y button.</summary>
    public const string Y = "y";

    /// <summary>The Select button.</summary>
    public const string Select = "select";

    /// <summary>The left shoulder button.</summary>
    public const string L = "l";

    /// <summary>The right shoulder button.</summary>
    public const string R = "r";

    /// <summary>Every one of them.</summary>
    public static IReadOnlyList<string> All { get; } = [A, B, X, Y, Select, L, R];
}
