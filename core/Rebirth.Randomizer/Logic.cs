using Rebirth.Json;

namespace Game.Randomizer;

/// <summary>
/// The randomizer's logic: every room of the world as nodes (its doors, its items, places between) and the ways from
/// one to another, each with what it requires; what leaving by each door requires with its room's own cap, and what opens
/// a cap of each colour; the flags reaching a node gives;
/// where play begins and what finishes the game. It is read from <see cref="RandomizerSettings.LogicFile"/>, made from
/// sm-json-data, and names only this game's rooms, exits and items.
/// </summary>
public sealed class Logic
{
    private readonly Dictionary<ExitRef, (int Room, int Node)> _doors = [];

    private readonly Dictionary<DoorColour, Requirement> _openings, _heatedOpenings;
    private readonly Dictionary<RandomizerSkill, LogicGraph> _laid = [];

    private Logic(
        List<LogicRoom> rooms, (int Room, int Node) start, Requirement goal, Dictionary<DoorColour, Requirement> openings,
        Dictionary<DoorColour, Requirement> heatedOpenings)
    {
        (Rooms, Start, Goal, _openings, _heatedOpenings) = (rooms, start, goal, openings, heatedOpenings);
        for (int room = 0; room < rooms.Count; room++)
        {
            foreach ((int node, string exit) in rooms[room].Doors)
                _doors.Add(new ExitRef(rooms[room].Scene, exit), (room, node));
        }
    }

    /// <summary>Every room of the logic.</summary>
    public IReadOnlyList<LogicRoom> Rooms { get; }

    /// <summary>Where play begins: the room and its node.</summary>
    public (int Room, int Node) Start { get; }

    /// <summary>What finishes the game.</summary>
    public Requirement Goal { get; }

    /// <summary>What opening a cap of <paramref name="colour"/> takes, in a room <paramref name="heated"/> or not: nothing of a blue one.</summary>
    /// <exception cref="InvalidDataException">The logic says nothing of the colour.</exception>
    public Requirement Opening(DoorColour colour, bool heated) =>
        colour == DoorColour.Blue ? Free.Instance
        : (heated ? _heatedOpenings : _openings).TryGetValue(colour, out Requirement? opening) ? opening
        : throw new InvalidDataException($"The logic does not say what opens a {colour} door.");

    /// <summary>The logic laid out for <paramref name="skill"/>, once for each.</summary>
    internal LogicGraph GraphFor(RandomizerSkill skill)
    {
        if (!_laid.TryGetValue(skill, out LogicGraph? graph))
            _laid.Add(skill, graph = new LogicGraph(this, skill));
        return graph;
    }

    /// <summary>Whether it is hot at <paramref name="door"/>.</summary>
    internal bool IsHeatedAt(ExitRef door) => TryNodeOf(door, out (int Room, int Node) at) && Rooms[at.Room].Heated.Contains(at.Node);

    /// <summary>Whether <paramref name="door"/> has a lock of its own.</summary>
    internal bool IsLocked(ExitRef door) => TryNodeOf(door, out (int Room, int Node) at) && Rooms[at.Room].Locks.ContainsKey(at.Node);

    /// <summary>Whether someone who comes in by <paramref name="door"/> is at it, or has nothing to do to come to it.</summary>
    internal bool ComesStraightBack(ExitRef door)
    {
        if (!TryNodeOf(door, out (int Room, int Node) at))
            return false;
        LogicRoom room = Rooms[at.Room];
        return !room.Spawn.TryGetValue(at.Node, out int arrival) || arrival == at.Node
            || room.From(arrival).Any(link => link.To == at.Node && link.Requires is Free);
    }

    /// <summary>The room and node of the door <paramref name="exit"/> is, when the logic knows it.</summary>
    public bool TryNodeOf(ExitRef exit, out (int Room, int Node) node) => _doors.TryGetValue(exit, out node);

    /// <summary>The place of every item the logic knows, by the name it is remembered by.</summary>
    public IEnumerable<string> ItemPlaces => Rooms.SelectMany(room => room.ItemPlaces);

    /// <summary>The logic the text of <see cref="RandomizerSettings.LogicFile"/> <paramref name="text"/> gives.</summary>
    /// <exception cref="JsonReadException">It cannot be read.</exception>
    /// <exception cref="InvalidDataException">It names a room or node it does not give.</exception>
    public static Logic Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Read(new JsonReader(text));
    }

    private static Logic Read(JsonReader reader)
    {
        var rooms = new List<LogicRoom>();
        (string Room, string Node)? start = null;
        Requirement? goal = null;
        var openings = new Dictionary<DoorColour, Requirement>();
        var heatedOpenings = new Dictionary<DoorColour, Requirement>();
        reader.BeginObject();
        while (reader.NextProperty(out string name))
        {
            switch (name)
            {
                case "start":
                    string? room = null, node = null;
                    reader.BeginObject();
                    while (reader.NextProperty(out string key))
                    {
                        if (key == "room")
                            room = reader.ReadString();
                        else if (key == "node")
                            node = reader.ReadString();
                        else
                            throw reader.Unknown();
                    }

                    start = (room ?? throw reader.Missing("room"), node ?? throw reader.Missing("node"));
                    break;
                case "goal":
                    goal = Requirement.Read(reader, []);
                    break;
                case "openings" or "heated_openings":
                    reader.BeginObject();
                    while (reader.NextProperty(out string colour))
                        (name == "openings" ? openings : heatedOpenings).Add(DoorColours.Named(colour), Requirement.Read(reader, []));
                    break;
                case "rooms":
                    reader.BeginObject();
                    while (reader.NextProperty(out string scene))
                        rooms.Add(LogicRoom.Read(reader, scene));
                    break;
                case "credits":
                case "notables":
                    reader.SkipValue();
                    break;
                default:
                    throw reader.Unknown();
            }
        }

        if (start is not { } begin)
            throw reader.Missing("start");
        int startRoom = rooms.FindIndex(room => room.Scene == begin.Room);
        if (startRoom < 0)
            throw reader.Fail($"begins in a room it does not give, \"{begin.Room}\"");
        return new Logic(rooms, (startRoom, rooms[startRoom].NodeOf(begin.Node)), goal ?? throw reader.Missing("goal"), openings, heatedOpenings);
    }
}

/// <summary>One room of the logic: its nodes by number, its doors and items at their nodes, and its ways.</summary>
public sealed class LogicRoom
{
    private readonly Dictionary<string, int> _nodes = new(StringComparer.Ordinal);
    private readonly List<List<LogicLink>> _from = [];
    private readonly List<string> _obstacles = [], _flags = [];

    private LogicRoom(string scene) => Scene = scene;

    /// <summary>The room's scene.</summary>
    public string Scene { get; }

    /// <summary>How many nodes the room has.</summary>
    public int NodeCount => _nodes.Count;

    /// <summary>Each door's exit, by its node.</summary>
    public Dictionary<int, string> Doors { get; } = [];

    /// <summary>The place, by the name it is remembered by, of each item whoever comes to its node takes, by the node.</summary>
    public Dictionary<int, string> Items { get; } = [];

    /// <summary>The place of every item of the room, those taken along a way (<see cref="LogicLink.Takes"/>) with those at nodes.</summary>
    public IEnumerable<string> ItemPlaces => Items.Values.Concat(_from.SelectMany(links => links).SelectMany(link => link.Takes)).Distinct();

    /// <summary>What opening each locked door takes, by its node.</summary>
    public Dictionary<int, Requirement> Locks { get; } = [];

    /// <summary>The doors it is hot at, by their nodes.</summary>
    public HashSet<int> Heated { get; } = [];

    /// <summary>
    /// The bit of what is cleared of the room (<see cref="LogicLink.Clears"/>) that says <paramref name="flag"/> is raised on the
    /// way through it; null for a flag nothing in the room raises. They come after the obstacles' own.
    /// </summary>
    public int? BitOf(string flag) => _flags.IndexOf(flag) is >= 0 and int at ? _obstacles.Count + at : null;

    /// <summary>The flags <paramref name="cleared"/> says are raised.</summary>
    public IReadOnlyList<string> FlagsIn(long cleared) => [.. _flags.Where((_, at) => ((cleared >> (_obstacles.Count + at)) & 1) != 0)];

    /// <summary>
    /// The bit of the obstacle that is the door at <paramref name="node"/> standing open behind whoever came in by it, until the
    /// fight in the room begins ("door_" and the node's name); nothing for any other door.
    /// </summary>
    internal long OpenBehind(int node) =>
        _obstacles.IndexOf("door_" + _nodes.First(named => named.Value == node).Key) is >= 0 and int bit ? 1L << bit : 0;

    /// <summary>The node someone arriving by each door that puts them elsewhere begins at, by the door's node.</summary>
    public Dictionary<int, int> Spawn { get; } = [];

    /// <summary>The ways from <paramref name="node"/>.</summary>
    public IReadOnlyList<LogicLink> From(int node) => node < _from.Count ? _from[node] : [];

    /// <summary>The number of the node the logic names <paramref name="id"/>, given it now if it has none.</summary>
    public int NodeOf(string id)
    {
        if (!_nodes.TryGetValue(id, out int node))
        {
            node = _nodes.Count;
            _nodes.Add(id, node);
            _from.Add([]);
        }

        return node;
    }

    internal static LogicRoom Read(JsonReader reader, string scene)
    {
        var room = new LogicRoom(scene);
        bool given = false;
        IReadOnlyList<string> Obstacles() => given ? room._obstacles : throw reader.Fail("gives its ways or locks before its obstacles");
        reader.BeginObject();
        while (reader.NextProperty(out string name))
        {
            switch (name)
            {
                case "name":
                    reader.SkipValue();
                    break;
                case "doors":
                    ReadMap(reader, (id, value) => room.Doors.Add(room.NodeOf(id), value));
                    break;
                case "items":
                    ReadMap(reader, (id, value) => room.Items.Add(room.NodeOf(id), value));
                    break;
                case "obstacles":
                    given = true;
                    room._obstacles.AddRange(ReadList(reader));
                    break;
                case "heated":
                    room.Heated.UnionWith(ReadList(reader).Select(room.NodeOf));
                    break;
                case "links":
                    reader.BeginArray();
                    while (reader.NextItem())
                        room.ReadLink(reader, Obstacles());
                    break;
                case "locks":
                    reader.BeginObject();
                    while (reader.NextProperty(out string id))
                        room.Locks.Add(room.NodeOf(id), Requirement.Read(reader, Obstacles(), room.NodeOf));
                    break;
                case "spawn":
                    ReadMap(reader, (id, value) => room.Spawn.Add(room.NodeOf(id), room.NodeOf(value)));
                    break;
                default:
                    throw reader.Unknown();
            }
        }

        return room;
    }

    private void ReadLink(JsonReader reader, IReadOnlyList<string> obstacles)
    {
        string? from = null, to = null;
        Requirement? requires = null;
        Drop[]? drops = null;
        long clears = 0, resets = 0;
        IReadOnlyList<string> takes = [];
        (bool chargedAtStart, bool chargedAtEnd) = (false, false);
        reader.BeginObject();
        while (reader.NextProperty(out string name))
        {
            switch (name)
            {
                case "from":
                    from = reader.ReadString();
                    break;
                case "to":
                    to = reader.ReadString();
                    break;
                case "requires":
                    requires = Requirement.Read(reader, obstacles, NodeOf);
                    break;
                case "clears":
                    clears |= Bits();
                    break;
                case "resets":
                    resets = Bits();
                    break;
                case "sets":
                    foreach (string flag in Flags(ReadList(reader)))
                        clears |= 1L << BitOf(flag)!.Value;
                    break;
                case "takes":
                    takes = ReadList(reader);
                    break;
                case "drops":
                    drops = Drop.ReadList(reader);
                    break;
                case "charged_at_start":
                    chargedAtStart = reader.ReadBoolean();
                    break;
                case "charged_at_end":
                    chargedAtEnd = reader.ReadBoolean();
                    break;
                default:
                    throw reader.Unknown();
            }
        }

        int start = NodeOf(from ?? throw reader.Missing("from"));
        Requirement asked = requires ?? throw reader.Missing("requires");
        _from[start].Add(new LogicLink(NodeOf(to ?? throw reader.Missing("to")), drops is null ? asked : new Farms(asked, drops), clears, resets, takes, chargedAtStart, chargedAtEnd));

        long Bits()
        {
            long bits = 0;
            foreach (string obstacle in ReadList(reader))
                bits |= _obstacles.IndexOf(obstacle) is >= 0 and int bit ? 1L << bit : throw reader.Fail($"names an obstacle the room has not, \"{obstacle}\"");
            return bits;
        }
    }

    /// <summary>Takes up flags something in the room raises, each a bit of what is cleared of it.</summary>
    private List<string> Flags(List<string> flags)
    {
        _flags.AddRange(flags.Where(flag => !_flags.Contains(flag)));
        return flags;
    }

    private static void ReadMap(JsonReader reader, Action<string, string> add)
    {
        reader.BeginObject();
        while (reader.NextProperty(out string key))
            add(key, reader.ReadString());
    }

    private static List<string> ReadList(JsonReader reader)
    {
        var list = new List<string>();
        reader.BeginArray();
        while (reader.NextItem())
            list.Add(reader.ReadString());
        return list;
    }
}

/// <summary>A way from one node of a room to another.</summary>
/// <param name="To">The node it reaches.</param>
/// <param name="Requires">What taking it requires and takes.</param>
/// <param name="Clears">The room's obstacles it clears, a bit each, and the flags of the world it raises (<see cref="LogicRoom.BitOf"/>).</param>
/// <param name="Resets">The room's obstacles it puts back.</param>
/// <param name="Takes">The places of the items it takes on the way.</param>
/// <param name="ChargedAtStart">Whether a shinespark's charge may be held as it begins.</param>
/// <param name="ChargedAtEnd">Whether one may be held as it ends.</param>
public sealed record LogicLink(int To, Requirement Requires, long Clears, long Resets, IReadOnlyList<string> Takes, bool ChargedAtStart, bool ChargedAtEnd);
