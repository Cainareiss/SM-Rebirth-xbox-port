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

    private readonly Dictionary<DoorColour, Requirement> _openings;

    private Logic(List<LogicRoom> rooms, (int Room, int Node) start, Requirement goal, Dictionary<DoorColour, Requirement> openings)
    {
        (Rooms, Start, Goal, _openings) = (rooms, start, goal, openings);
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

    /// <summary>What opening a cap of <paramref name="colour"/> requires: nothing of a blue one.</summary>
    /// <exception cref="InvalidDataException">The logic says nothing of the colour.</exception>
    public Requirement Opening(DoorColour colour) =>
        colour == DoorColour.Blue ? Free.Instance
        : _openings.TryGetValue(colour, out Requirement? opening) ? opening
        : throw new InvalidDataException($"The logic does not say what opens a {colour} door.");

    /// <summary>The room and node of the door <paramref name="exit"/> is, when the logic knows it.</summary>
    public bool TryNodeOf(ExitRef exit, out (int Room, int Node) node) => _doors.TryGetValue(exit, out node);

    /// <summary>The place of every item the logic knows, by the name it is remembered by.</summary>
    public IEnumerable<string> ItemPlaces => Rooms.SelectMany(room => room.Items.Values);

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
                case "openings":
                    reader.BeginObject();
                    while (reader.NextProperty(out string colour))
                        openings.Add(DoorColours.Named(colour), Requirement.Read(reader, []));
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
        return new Logic(rooms, (startRoom, rooms[startRoom].NodeOf(begin.Node)), goal ?? throw reader.Missing("goal"), openings);
    }
}

/// <summary>One room of the logic: its nodes by number, its doors and items at their nodes, and its ways.</summary>
public sealed class LogicRoom
{
    private readonly Dictionary<string, int> _nodes = new(StringComparer.Ordinal);
    private readonly List<List<LogicLink>> _from = [];

    private LogicRoom(string scene) => Scene = scene;

    /// <summary>The room's scene.</summary>
    public string Scene { get; }

    /// <summary>How many nodes the room has.</summary>
    public int NodeCount => _nodes.Count;

    /// <summary>Each door's exit, by its node.</summary>
    public Dictionary<int, string> Doors { get; } = [];

    /// <summary>Each item's place, by the name it is remembered by, by its node.</summary>
    public Dictionary<int, string> Items { get; } = [];

    /// <summary>What leaving by each locked door, or taking each locked item, requires, by its node (#4931).</summary>
    public Dictionary<int, Requirement> Locks { get; } = [];

    /// <summary>The flags reaching each node that gives any gives.</summary>
    public Dictionary<int, IReadOnlyList<string>> Yields { get; } = [];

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
        List<string>? obstacles = null;
        IReadOnlyList<string> Obstacles() => obstacles ?? throw reader.Fail("gives its ways or locks before its obstacles");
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
                    obstacles = [];
                    reader.BeginArray();
                    while (reader.NextItem())
                        obstacles.Add(reader.ReadString());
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
                case "yields":
                    reader.BeginObject();
                    while (reader.NextProperty(out string id))
                        room.Yields.Add(room.NodeOf(id), ReadList(reader));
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
        int clears = 0;
        IReadOnlyList<string> sets = [];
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
                    foreach (string obstacle in ReadList(reader))
                    {
                        int bit = obstacles.ToList().IndexOf(obstacle);
                        clears |= bit >= 0 ? 1 << bit : throw reader.Fail($"clears an obstacle the room has not, \"{obstacle}\"");
                    }

                    break;
                case "sets":
                    sets = ReadList(reader);
                    break;
                default:
                    throw reader.Unknown();
            }
        }

        int start = NodeOf(from ?? throw reader.Missing("from"));
        _from[start].Add(new LogicLink(NodeOf(to ?? throw reader.Missing("to")), requires ?? throw reader.Missing("requires"), clears, sets));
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
/// <param name="Requires">What taking it requires.</param>
/// <param name="Clears">The room's obstacles it clears, a bit each.</param>
/// <param name="Sets">The flags of the world it reaches.</param>
public sealed record LogicLink(int To, Requirement Requires, int Clears, IReadOnlyList<string> Sets);
