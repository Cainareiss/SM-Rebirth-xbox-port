namespace Game.Randomizer;

/// <summary>
/// The logic laid out for one difficulty: every place a player can be at, a node of a room with what of the room is cleared and
/// which of its flags they have just raised, and the ways from each to others, with what is settled already taken out of what
/// they ask. A door opened is a place of its own, beside the door's, from which the player goes on through it or stays.
/// </summary>
internal sealed class LogicGraph
{
    /// <summary>A way from one place to another, or going backwards to the one it comes from.</summary>
    /// <param name="To">The place it goes to.</param>
    /// <param name="Requires">What it asks and takes.</param>
    /// <param name="ChargedAtStart">Whether a shinecharge may be held as it begins.</param>
    /// <param name="ChargedAtEnd">Whether one may be held as it ends.</param>
    internal readonly record struct Path(int To, Requirement Requires, bool ChargedAtStart, bool ChargedAtEnd);

    private readonly record struct Spot(int Room, int Node, long Cleared);

    private readonly Logic _logic;
    private readonly RandomizerSkill _skill;
    private readonly Dictionary<Spot, int> _places = [];
    private readonly List<int> _rooms = [];
    private readonly List<List<Path>> _onward = [], _back = [];
    private readonly List<IReadOnlyList<string>> _flags = [], _items = [];
    private readonly List<int> _doors = [];
    private readonly Queue<(Spot Spot, int Place)> _toLay = new();
    private readonly Dictionary<ExitRef, int> _doorOf = [];
    private readonly List<List<int>> _opened = [];

    public LogicGraph(Logic logic, RandomizerSkill skill)
    {
        (_logic, _skill) = (logic, skill);
        Start = PlaceOf(new Spot(logic.Start.Room, logic.Start.Node, 0));
        for (int room = 0; room < logic.Rooms.Count; room++)
        {
            foreach ((int node, string exit) in logic.Rooms[room].Doors)
            {
                _doorOf.Add(new ExitRef(logic.Rooms[room].Scene, exit), Doors.Count);
                Doors.Add(new ExitRef(logic.Rooms[room].Scene, exit));
                Arrivals.Add(PlaceOf(new Spot(room, logic.Rooms[room].Spawn.GetValueOrDefault(node, node), logic.Rooms[room].OpenBehind(node))));
                _opened.Add([]);
            }
        }

        while (_toLay.TryDequeue(out (Spot Spot, int Place) next))
            Lay(next.Spot, next.Place);
        Onward = [.. _onward.Select(paths => paths.ToArray())];
        Back = [.. _back.Select(paths => paths.ToArray())];
    }

    /// <summary>How many places there are.</summary>
    public int Count => _rooms.Count;

    /// <summary>Where play begins.</summary>
    public int Start { get; }

    /// <summary>The ways on from each place.</summary>
    public Path[][] Onward { get; }

    /// <summary>The ways to each place, gone backwards.</summary>
    public Path[][] Back { get; }

    /// <summary>Every door of the logic, and the place someone who comes in by it is at.</summary>
    public List<ExitRef> Doors { get; } = [];

    /// <inheritdoc cref="Doors"/>
    public List<int> Arrivals { get; } = [];

    /// <summary>The number of a door of <see cref="Doors"/>; -1 for one the logic does not know.</summary>
    public int NumberOf(ExitRef door) => _doorOf.GetValueOrDefault(door, -1);

    /// <summary>The places where the door numbered <paramref name="door"/> has been opened.</summary>
    public IReadOnlyList<int> OpenedPlaces(int door) => _opened[door];

    /// <summary>The door that has been opened at <paramref name="place"/>, by its number; -1 for none.</summary>
    public int DoorOpenedAt(int place) => _doors[place];

    /// <summary>The room <paramref name="place"/> is in, by its number in the logic.</summary>
    public int RoomOf(int place) => _rooms[place];

    /// <summary>The flags raised on the way through the room to <paramref name="place"/>, and the items taken there.</summary>
    public IReadOnlyList<string> FlagsAt(int place) => _flags[place];

    /// <inheritdoc cref="FlagsAt"/>
    public IReadOnlyList<string> ItemsAt(int place) => _items[place];

    private int PlaceOf(Spot spot)
    {
        if (_places.TryGetValue(spot, out int place))
            return place;
        LogicRoom room = _logic.Rooms[spot.Room];
        place = NewPlace(spot, room.Items.TryGetValue(spot.Node, out string? item) ? [item] : []);
        _places.Add(spot, place);
        _toLay.Enqueue((spot, place));
        return place;
    }

    private int NewPlace(Spot spot, IReadOnlyList<string> items)
    {
        _rooms.Add(spot.Room);
        _onward.Add([]);
        _back.Add([]);
        _flags.Add(_logic.Rooms[spot.Room].FlagsIn(spot.Cleared));
        _items.Add(items);
        _doors.Add(-1);
        return _rooms.Count - 1;
    }

    /// <summary>Lays the ways from a place, and the places they come to.</summary>
    private void Lay(Spot spot, int place)
    {
        LogicRoom room = _logic.Rooms[spot.Room];
        var known = new Known(_skill, room, spot.Cleared);
        foreach (LogicLink link in room.From(spot.Node))
        {
            Requirement requires = link.Requires.Knowing(known);
            var reached = new Spot(spot.Room, link.To, (spot.Cleared | link.Clears) & ~link.Resets);
            if (requires is Never || (reached == spot && link.Takes.Count == 0 && requires is Free))
                continue;
            int to = PlaceOf(reached);
            if (link.Takes.Count > 0)
            {
                int taking = NewPlace(reached, link.Takes);
                Join(taking, to, Free.Instance, link.ChargedAtEnd, link.ChargedAtEnd);
                to = taking;
            }

            Join(place, to, requires, link.ChargedAtStart, link.ChargedAtEnd);
        }

        if (!room.Doors.TryGetValue(spot.Node, out string? exit))
            return;
        Requirement opens = new DoorOpened(spot.Node, Reset: false, null).Knowing(known);
        int opened = NewPlace(spot, []);
        int door = NumberOf(new ExitRef(room.Scene, exit));
        _doors[opened] = door;
        _opened[door].Add(opened);
        Join(place, opened, opens, false, false);
        Join(opened, place, Free.Instance, false, false);
    }

    private void Join(int from, int to, Requirement requires, bool chargedAtStart, bool chargedAtEnd)
    {
        _onward[from].Add(new Path(to, requires, chargedAtStart, chargedAtEnd));
        _back[to].Add(new Path(from, requires, chargedAtStart, chargedAtEnd));
    }
}
