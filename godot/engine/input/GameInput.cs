using System.Collections.Immutable;

namespace Engine.Input;

/// <summary>
/// What the player is asking for in one update: the actions held, the actions newly pressed since the update before,
/// the devices' buttons that went down since then, the pointer (<see cref="Pointer"/>) and the fingers on a touch screen
/// (<see cref="Touches"/>). Made once per update by the
/// <see cref="InputSampler"/> and the same for everything that reads it.
/// </summary>
public sealed class GameInput
{
    /// <summary>The actions held during this update.</summary>
    private readonly ImmutableHashSet<GameAction> _held;

    /// <summary>The actions pressed since the update before.</summary>
    private readonly ImmutableHashSet<GameAction> _pressed;

    /// <summary>Input with the given actions held and newly pressed, the devices' buttons that went down, and the pointer.</summary>
    /// <param name="held">The actions held.</param>
    /// <param name="pressed">The actions newly pressed.</param>
    /// <param name="buttonsPressed">The devices' buttons that went down, in the order they went down (<see cref="ButtonsPressed"/>); none when not given.</param>
    /// <param name="pointer">The pointer (<see cref="Pointer"/>); one never seen when not given.</param>
    /// <param name="touches">The fingers on a touch screen (<see cref="Touches"/>); none when not given.</param>
    public GameInput(
        IEnumerable<GameAction> held, IEnumerable<GameAction> pressed, IEnumerable<string>? buttonsPressed = null, Pointer? pointer = null,
        IEnumerable<Touch>? touches = null)
    {
        _held = [.. held];
        _pressed = [.. pressed];
        ButtonsPressed = [.. buttonsPressed ?? []];
        Pointer = pointer ?? Pointer.None;
        Touches = [.. touches ?? []];
    }

    /// <summary>
    /// The fingers on a touch screen in this update (#4814, #4846): each by its number, which it keeps while it stays down,
    /// and the pixel of the display it stands in, with each that touched since the update before and has let go, where it
    /// let go. Controls on the screen are held by them (<see cref="Ui.ScreenControl"/>).
    /// </summary>
    public IReadOnlyList<Touch> Touches { get; }

    /// <summary>The pointer in this update: where it stands and what was asked of it since the update before.</summary>
    public Pointer Pointer { get; }

    /// <summary>
    /// The devices' buttons that went down since the update before, in the order they went down, each as a binding
    /// writes it (<see cref="Core.Options.ButtonOf"/>): what a page that takes buttons as they come reads, whatever
    /// action they are bound to.
    /// </summary>
    public IReadOnlyList<string> ButtonsPressed { get; }

    /// <summary>The actions held during this update, as a recording of it writes them (<see cref="InputRecording"/>).</summary>
    public IReadOnlySet<GameAction> Held => _held;

    /// <summary>Nothing held and nothing pressed.</summary>
    public static GameInput None { get; } = new([], []);

    /// <summary>Whether the action is held during this update.</summary>
    public bool IsHeld(GameAction action) => _held.Contains(action);

    /// <summary>Whether anything at all is held during this update.</summary>
    public bool AnyHeld => _held.Count > 0;

    /// <summary>Whether anything at all was pressed this update.</summary>
    public bool AnyPressed => _pressed.Count > 0;

    /// <summary>Whether the action was pressed since the update before, even if it has been let go again.</summary>
    public bool WasPressed(GameAction action) => _pressed.Contains(action);

    /// <summary>
    /// Whether <paramref name="action"/> was asked for since the update before: pressed, or, for a direction of the menus,
    /// a finger swiped that way on a touch screen (<see cref="Pointer.Swiped"/>).
    /// </summary>
    public bool WasAsked(GameAction action) => WasPressed(action) || Pointer.SwipedDirection == action;

    /// <summary>
    /// Whether the player asks to go back, in a menu or a message: cancel was pressed, or the pointer asked to go back
    /// (<see cref="Pointer.Back"/>), wherever it stands.
    /// </summary>
    public bool AsksBack => WasPressed(GameAction.Cancel) || Pointer.Back;

    /// <summary>This input with <paramref name="action"/> neither held nor pressed, as for something that must not see it.</summary>
    public GameInput Without(GameAction action) => new(_held.Remove(action), _pressed.Remove(action), ButtonsPressed, Pointer, Touches);

    /// <summary>This input with <paramref name="held"/> held as well, and <paramref name="pressed"/> pressed as well.</summary>
    public GameInput With(IEnumerable<GameAction> held, IEnumerable<GameAction> pressed) =>
        new(_held.Union(held), _pressed.Union(pressed), ButtonsPressed, Pointer, Touches);

    /// <summary>
    /// Whether exactly the same actions of play are held in this input as in <paramref name="other"/>. The menus' own
    /// (<see cref="GameAction.Menus"/>) are left out: a button that gives one gives play's action beside it.
    /// </summary>
    public bool HoldsSameAs(GameInput other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _held.Except(GameAction.Menus).SetEquals(other._held.Except(GameAction.Menus));
    }
}
