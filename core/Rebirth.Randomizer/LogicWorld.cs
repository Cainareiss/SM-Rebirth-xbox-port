namespace Game.Randomizer;

/// <summary>
/// A world as the logic is walked in it: where its exits lead, and what opening each of its doors takes. With its
/// rooms' own caps a door takes what the logic gives as its lock; with caps dealt (<see cref="DoorRules"/>) it
/// takes what its colour does, but where it keeps its own.
/// </summary>
/// <param name="logic">The logic.</param>
/// <param name="leadsTo">Where each exit leads; null for nowhere.</param>
/// <param name="doors">The caps dealt to its doors; null where each room's are its own.</param>
public sealed class LogicWorld(Logic logic, Func<ExitRef, ExitRef?> leadsTo, DealtDoors? doors = null)
{
    /// <summary>The room that carries Samus through it, in by one of its doors and out by the other.</summary>
    internal const string Toilet = "res://game/rooms/maridia/toilet.tscn";

    private readonly Func<ExitRef, ExitRef?> _leadsTo = leadsTo ?? throw new ArgumentNullException(nameof(leadsTo));

    private (RandomizerSkill Skill, WorldGraph Graph)? _laid;

    /// <summary>The logic.</summary>
    public Logic Logic { get; } = logic ?? throw new ArgumentNullException(nameof(logic));

    /// <summary>The exit <paramref name="exit"/> leads to; null when it leads nowhere.</summary>
    public ExitRef? LeadsTo(ExitRef exit) => _leadsTo(exit);

    /// <summary>The world laid out for <paramref name="skill"/>.</summary>
    internal WorldGraph GraphFor(RandomizerSkill skill)
    {
        if (_laid is not { } laid || laid.Skill != skill)
            _laid = laid = (skill, new WorldGraph(Logic.GraphFor(skill), this));
        return laid.Graph;
    }

    /// <summary>What opening <paramref name="door"/> once for good is remembered by: both doors of a dealt pair by one thing. Null for a door nothing shuts.</summary>
    internal string? RememberedAs(ExitRef door, bool locked)
    {
        if (doors is null || DoorRules.Keeps(door))
            return locked ? $"door opened: {door.Written}" : null;
        return doors.Caps.TryGetValue(door, out DealtCap? cap) && cap.Colour != DoorColour.Blue ? cap.RememberedAs : null;
    }

    /// <summary>What opening <paramref name="door"/> takes of a player who has opened <paramref name="opened"/> for good, its own lock being <paramref name="ownLock"/>.</summary>
    internal Requirement ToOpen(ExitRef door, Requirement? ownLock, IReadOnlySet<string> opened)
    {
        if (RememberedAs(door, ownLock is not null) is not { } remembered || opened.Contains(remembered))
            return Free.Instance;
        if (doors is null || DoorRules.Keeps(door))
            return ownLock!;
        return Logic.Opening(doors.Caps[door].Colour, Logic.IsHeatedAt(door));
    }

    /// <summary>The door on the far side of the Toilet from <paramref name="end"/>, one of its ends; null where that leads nowhere.</summary>
    internal ExitRef? AcrossToilet(ExitRef end) =>
        Logic.Rooms.Single(room => room.Scene == Toilet).Doors.Values.Where(exit => exit != end.Exit).Select(exit => LeadsTo(new ExitRef(Toilet, exit))).Single();

    /// <summary>Whether it is hot where one who comes in by <paramref name="door"/> can go straight back out by it; null where they cannot.</summary>
    internal bool? ComesStraightBack(ExitRef door) => Logic.ComesStraightBack(door) ? Logic.IsHeatedAt(door) : null;
}

/// <summary>The logic laid out for a difficulty (<see cref="LogicGraph"/>) with the doors of one world joined in it.</summary>
internal sealed class WorldGraph
{
    private readonly IReadOnlyList<LogicRoom> _rooms;
    private readonly int[] _through;
    private readonly Dictionary<int, List<int>> _into = [];

    public WorldGraph(LogicGraph graph, LogicWorld world)
    {
        (Graph, _rooms) = (graph, world.Logic.Rooms);
        _through = new int[graph.Doors.Count];
        Remembered = new string?[graph.Doors.Count];
        for (int door = 0; door < _through.Length; door++)
        {
            int to = world.LeadsTo(graph.Doors[door]) is { } exit ? graph.NumberOf(exit) : -1;
            _through[door] = to < 0 ? -1 : graph.Arrivals[to];
            Remembered[door] = world.RememberedAs(graph.Doors[door], world.Logic.IsLocked(graph.Doors[door]));
            if (to < 0)
                continue;
            if (!_into.TryGetValue(graph.Arrivals[to], out List<int>? doors))
                _into.Add(graph.Arrivals[to], doors = []);
            doors.Add(door);
        }
    }

    public LogicGraph Graph { get; }

    /// <summary>The room <paramref name="place"/> is in.</summary>
    public LogicRoom RoomAt(int place) => _rooms[Graph.RoomOf(place)];

    /// <summary>What opening each door is remembered by; null for one nothing shuts.</summary>
    public string?[] Remembered { get; }

    /// <summary>The place someone who goes through the door numbered <paramref name="door"/> comes to; -1 where it leads nowhere.</summary>
    public int Through(int door) => _through[door];

    /// <summary>The doors that lead to <paramref name="place"/>, by their numbers.</summary>
    public IReadOnlyList<int> Into(int place) => _into.TryGetValue(place, out List<int>? doors) ? doors : [];
}
