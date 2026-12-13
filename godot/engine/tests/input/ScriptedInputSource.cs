using Engine.Input;

namespace Engine.Tests.Input;

/// <summary>An input source for checks: each update takes the next set of actions it was given, then nothing.</summary>
public sealed class ScriptedInputSource : IInputSource
{
    /// <summary>The actions down in each update still to come.</summary>
    private readonly Queue<GameAction[]> _updates;

    /// <summary>A source giving <paramref name="updates"/>, one set of actions per update, in order.</summary>
    public ScriptedInputSource(params GameAction[][] updates) => _updates = new Queue<GameAction[]>(updates);

    /// <inheritdoc/>
    public IReadOnlySet<GameAction> TakeActionsDown() =>
        new HashSet<GameAction>(_updates.Count > 0 ? _updates.Dequeue() : []);

    /// <inheritdoc/>
    public IReadOnlyList<string> TakeButtonsPressed() => [];

    /// <summary>The rumbles the player was given to feel, in order, each with the number of the update that gave it.</summary>
    public List<(long Update, Rumble Rumble)> Felt { get; } = [];

    /// <summary>The session whose updates the rumbles felt are counted by; none until set.</summary>
    public Engine.Core.GameSession? Session { get; set; }

    /// <inheritdoc/>
    public void Feel(Rumble rumble) => Felt.Add((Session?.UpdateNumber ?? throw new InvalidOperationException("The source was given no session."), rumble));
}
