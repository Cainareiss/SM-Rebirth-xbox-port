namespace Game.Randomizer;

/// <summary>
/// A world as the logic is walked in it: where its exits lead, and what opening each of its doors requires. With its
/// rooms' own caps a door requires what the logic gives as its lock; with caps dealt (<see cref="DoorRules"/>) it
/// requires what its colour does, but where it keeps its own.
/// </summary>
/// <param name="logic">The logic.</param>
/// <param name="leadsTo">Where each exit leads; null for nowhere.</param>
/// <param name="doors">The caps dealt to its doors; null where each room's are its own.</param>
public sealed class LogicWorld(Logic logic, Func<ExitRef, ExitRef?> leadsTo, DealtDoors? doors = null)
{
    /// <summary>The logic.</summary>
    public Logic Logic { get; } = logic ?? throw new ArgumentNullException(nameof(logic));

    private readonly Func<ExitRef, ExitRef?> _leadsTo = leadsTo ?? throw new ArgumentNullException(nameof(leadsTo));

    /// <summary>The exit <paramref name="exit"/> leads to; null when it leads nowhere.</summary>
    public ExitRef? LeadsTo(ExitRef exit) => _leadsTo(exit);

    /// <summary>
    /// Whether a player <paramref name="here"/> opens what is locked at <paramref name="node"/> of
    /// <paramref name="room"/>: a door to leave by, or an item to take (#4931). What has no lock is open.
    /// </summary>
    public bool Opens(LogicRoom room, int node, in Situation here)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (doors is not null && room.Doors.TryGetValue(node, out string? name) && new ExitRef(room.Scene, name) is var door && !DoorRules.Keeps(door))
            return !doors.Caps.TryGetValue(door, out DealtCap? cap) || Logic.Opening(cap.Colour).Holds(here);
        return !room.Locks.TryGetValue(node, out Requirement? locked) || locked.Holds(here);
    }

    /// <summary>Whether a player <paramref name="here"/> can have the door at <paramref name="node"/> of <paramref name="room"/> stand open: it is there, and they open it.</summary>
    public bool StandsOpen(LogicRoom room, int node, in Situation here)
    {
        ArgumentNullException.ThrowIfNull(room);
        return (!room.Doors.TryGetValue(node, out string? door) || LeadsTo(new ExitRef(room.Scene, door)) is not null) && Opens(room, node, here);
    }
}
