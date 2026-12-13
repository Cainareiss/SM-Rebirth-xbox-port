namespace Engine.Input;

/// <summary>
/// Input from no one: nothing is ever pressed. A game played unattended takes it in place of the player's devices, as a
/// diagnostic run does (<see cref="Core.FrameTimes"/>), so that nothing the player presses reaches it.
/// </summary>
public sealed class NothingPressed : IInputSource
{
    /// <inheritdoc/>
    public IReadOnlySet<GameAction> TakeActionsDown() => new HashSet<GameAction>();

    /// <inheritdoc/>
    public IReadOnlyList<string> TakeButtonsPressed() => [];
}
