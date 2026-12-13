using Engine.Core;
using Engine.Input;

namespace Engine.Tests.Core;

/// <summary>
/// A mode for the engine's own checks. It records what happened to it, and after a set number of updates hands over to
/// another stand-in mode that never hands over. It may be laid over another mode, which it keeps.
/// </summary>
public partial class StandInMode : GameMode
{
    /// <summary>How many updates this mode runs before handing over; zero or less means it never does.</summary>
    public int UpdatesBeforeHandOver { get; set; }

    /// <summary>How many times this mode has been entered.</summary>
    public int TimesEntered { get; private set; }

    /// <summary>Where this mode came, as it was entered, among every stand-in mode entered: from one.</summary>
    public int EnteredAs { get; private set; }

    /// <summary>The mode it is laid over and keeps, if any.</summary>
    public GameMode? LaidOver { get; init; }

    /// <inheritdoc/>
    public override GameMode? Keeps => LaidOver;

    /// <summary>How many stand-in modes have been entered, in all sessions.</summary>
    private static int s_entered;

    /// <summary>How many updates this mode has run.</summary>
    public int UpdatesRun { get; private set; }

    /// <summary>What the session's clock read at each of this mode's updates.</summary>
    public List<long> ClockAtEachUpdate { get; } = [];

    /// <summary>How many of this mode's updates saw the jump action newly pressed.</summary>
    public int JumpPresses { get; private set; }

    /// <summary>The rumbles it asks for, by the number of its update that asks, from one.</summary>
    public IReadOnlyDictionary<int, Rumble> RumblesAsked { get; init; } = new Dictionary<int, Rumble>();

    /// <inheritdoc/>
    protected override void Enter()
    {
        TimesEntered++;
        EnteredAs = ++s_entered;
    }

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        UpdatesRun++;
        ClockAtEachUpdate.Add(Session.Clock.Updates);
        if (input.WasPressed(GameAction.Jump))
            JumpPresses++;
        if (RumblesAsked.TryGetValue(UpdatesRun, out Rumble? rumble))
            Session.Sounds.RequestRumble(rumble);
        return UpdatesBeforeHandOver > 0 && UpdatesRun == UpdatesBeforeHandOver
            ? new StandInMode { Name = "Second" }
            : this;
    }
}
