namespace Engine.Input;

/// <summary>
/// Something the player can ask for, such as jumping, by name. Gameplay reads actions, never buttons; the player's
/// bindings say which button gives which action. The engine names the actions its own states and menus need, and a
/// game adds its own.
/// </summary>
/// <param name="Name">The action's name, which is also its name in the player's bindings.</param>
public readonly record struct GameAction(string Name)
{
    /// <summary>Move or aim left.</summary>
    public static GameAction Left { get; } = new("left");

    /// <summary>Move or aim right.</summary>
    public static GameAction Right { get; } = new("right");

    /// <summary>Aim up, or move up where that means something, in play.</summary>
    public static GameAction Up { get; } = new("up");

    /// <summary>Crouch or aim down, or move down where that means something.</summary>
    public static GameAction Down { get; } = new("down");

    /// <summary>Jump.</summary>
    public static GameAction Jump { get; } = new("jump");

    /// <summary>Use the selected weapon.</summary>
    public static GameAction Attack { get; } = new("attack");

    /// <summary>Pause the game.</summary>
    public static GameAction Pause { get; } = new("pause");

    /// <summary>Accept, in a menu or a message.</summary>
    public static GameAction Confirm { get; } = new("confirm");

    /// <summary>Go back, in a menu or a message.</summary>
    public static GameAction Cancel { get; } = new("cancel");

    /// <summary>
    /// Move up in a menu. The menus read their own directions, never the player's (#4747): a player may put the
    /// player's directions on other buttons, and the menus are still moved about (<see cref="Core.Options.ButtonsOf"/>).
    /// </summary>
    public static GameAction MenuUp { get; } = new("menu_up");

    /// <summary>Move down in a menu.</summary>
    public static GameAction MenuDown { get; } = new("menu_down");

    /// <summary>Move left in a menu.</summary>
    public static GameAction MenuLeft { get; } = new("menu_left");

    /// <summary>Move right in a menu.</summary>
    public static GameAction MenuRight { get; } = new("menu_right");

    /// <summary>
    /// Turn to face left without moving: the on-screen stick's inner zone (#4814). No button gives it; it is pressed by a
    /// control on the screen, and so is not among <see cref="Standard"/>.
    /// </summary>
    public static GameAction FaceLeft { get; } = new("face_left");

    /// <summary>Turn to face right without moving (<see cref="FaceLeft"/>).</summary>
    public static GameAction FaceRight { get; } = new("face_right");

    /// <summary>The actions the engine itself names that buttons give.</summary>
    public static IReadOnlyList<GameAction> Standard { get; } =
        [Left, Right, Up, Down, Jump, Attack, Pause, Confirm, Cancel, MenuUp, MenuDown, MenuLeft, MenuRight];

    /// <summary>
    /// The actions only menus and messages read. Each is on buttons that give play an action of its own as well, so what
    /// play is asked for is what is held besides them (<see cref="GameInput.HoldsSameAs"/>).
    /// </summary>
    public static IReadOnlyList<GameAction> Menus { get; } = [Confirm, Cancel, MenuUp, MenuDown, MenuLeft, MenuRight];

    /// <summary>The player's directions, each a control the player may put on any button.</summary>
    public static IReadOnlyList<GameAction> Directions { get; } = [Up, Down, Left, Right];

    /// <summary>The action's name.</summary>
    public override string ToString() => Name;
}
