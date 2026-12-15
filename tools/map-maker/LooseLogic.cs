using System.Text.Json;
using Game.Randomizer;

namespace MapMaker;

/// <summary>
/// A requirement made ready to ask: true or false where the settings alone decide it, else a test of the flags held and
/// the room's obstacles cleared, each a bit of a mask.
/// </summary>
internal sealed class Test
{
    public static readonly Test Always = new(Kind.Always, 0, []);
    public static readonly Test Never = new(Kind.Never, 0, []);

    private readonly Kind _kind;
    private readonly uint _bit;
    private readonly Test[] _parts;

    private Test(Kind kind, uint bit, Test[] parts)
    {
        (_kind, _bit, _parts) = (kind, bit, parts);
    }

    private enum Kind
    {
        Always,
        Never,
        Flag,
        Cleared,
        NotCleared,
        All,
        Any,
    }

    public bool IsAlways => _kind == Kind.Always;

    public bool IsNever => _kind == Kind.Never;

    public static Test Flag(uint bit) => new(Kind.Flag, bit, []);

    public static Test Obstacle(uint bit, bool wanted) => new(wanted ? Kind.Cleared : Kind.NotCleared, bit, []);

    public static Test All(Test[] parts) => new(Kind.All, 0, parts);

    public static Test Any(Test[] parts) => new(Kind.Any, 0, parts);

    public bool Holds(uint flags, uint cleared)
    {
        switch (_kind)
        {
            case Kind.Always:
                return true;
            case Kind.Never:
                return false;
            case Kind.Flag:
                return (flags & _bit) != 0;
            case Kind.Cleared:
                return (cleared & _bit) != 0;
            case Kind.NotCleared:
                return (cleared & _bit) == 0;
            case Kind.All:
                foreach (Test part in _parts)
                {
                    if (!part.Holds(flags, cleared))
                        return false;
                }

                return true;
            default:
                foreach (Test part in _parts)
                {
                    if (part.Holds(flags, cleared))
                        return true;
                }

                return false;
        }
    }
}

/// <summary>A way from one node of a room to another: what it requires, the flags it sets and the obstacles it clears.</summary>
internal readonly record struct Way(int To, Test Requires, uint Sets, uint Clears);

/// <summary>
/// The randomizer's logic, judged loosely by the base settings' techniques, strats and runway: holding everything, or
/// holding nothing but what the settings begin with (bare). Every requirement but a technique, a named strat, a runway,
/// a flag, an obstacle or "never" is taken as met holding everything; bare, an item is not held, and a capacity or an
/// energy is what the settings begin with.
/// </summary>
internal sealed class LooseLogic
{
    private readonly HashSet<string> _techniques;
    private readonly HashSet<string> _notables;
    private readonly double _runway;
    private readonly IReadOnlyDictionary<string, int> _starting;
    private readonly double _energyShare;
    private readonly Dictionary<string, uint> _flagBits = new(StringComparer.Ordinal);
    private readonly Dictionary<string, uint> _obstacleBits = new(StringComparer.Ordinal);

    public LooseLogic(string logicFile, RandomizerSettings settings, Scenes scenes)
    {
        _techniques = [.. settings.Techniques];
        _notables = [.. settings.Notables];
        _runway = settings.Runway;
        _starting = settings.Starting;
        _energyShare = settings.EnergyShare;
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(logicFile));
        JsonElement logic = document.RootElement;
        var nodes = new Dictionary<(string Scene, string Node), int>();
        int NodeOf(string scene, string node)
        {
            if (!nodes.TryGetValue((scene, node), out int id))
            {
                id = nodes.Count;
                nodes.Add((scene, node), id);
            }

            return id;
        }

        var exitIds = scenes.Exits.ToDictionary(exit => exit.Ref, exit => exit.Id);
        var exitOfNode = new Dictionary<int, int>();
        var nodeOfExit = new Dictionary<int, int>();
        var ways = new Dictionary<int, List<Way>>();
        var bareWays = new Dictionary<int, List<Way>>();
        var locks = new Dictionary<int, Test>();
        var bareLocks = new Dictionary<int, Test>();
        var yields = new Dictionary<int, uint>();
        var items = new HashSet<int>();
        foreach (JsonProperty roomProperty in logic.GetProperty("rooms").EnumerateObject())
        {
            string scene = roomProperty.Name;
            JsonElement room = roomProperty.Value;
            foreach (JsonProperty door in room.GetProperty("doors").EnumerateObject())
            {
                int node = NodeOf(scene, door.Name);
                // An exit the rooms have not leads nowhere, as no map names it.
                if (exitIds.TryGetValue(new ExitRef(scene, door.Value.GetString()!), out int exit))
                {
                    nodeOfExit[exit] = node;
                    exitOfNode[node] = exit;
                }
                else
                {
                    exitOfNode[node] = -1;
                }
            }

            foreach (JsonProperty item in room.GetProperty("items").EnumerateObject())
                items.Add(NodeOf(scene, item.Name));
            foreach (JsonElement link in room.GetProperty("links").EnumerateArray())
            {
                int from = NodeOf(scene, Text(link.GetProperty("from")));
                int to = NodeOf(scene, Text(link.GetProperty("to")));
                uint sets = link.TryGetProperty("sets", out JsonElement set) ? Mask(set, _flagBits) : 0;
                uint clears = link.TryGetProperty("clears", out JsonElement clear) ? Mask(clear, _obstacleBits) : 0;
                foreach ((bool bare, Dictionary<int, List<Way>> into) in new[] { (false, ways), (true, bareWays) })
                {
                    Test requires = Compiled(link.GetProperty("requires"), bare);
                    if (requires.IsNever)
                        continue;
                    if (!into.TryGetValue(from, out List<Way>? list))
                        into[from] = list = [];
                    list.Add(new Way(to, requires, sets, clears));
                }
            }

            if (room.TryGetProperty("locks", out JsonElement lockList))
            {
                foreach (JsonProperty lockProperty in lockList.EnumerateObject())
                {
                    locks[NodeOf(scene, lockProperty.Name)] = Compiled(lockProperty.Value, false);
                    bareLocks[NodeOf(scene, lockProperty.Name)] = Compiled(lockProperty.Value, true);
                }
            }

            if (room.TryGetProperty("yields", out JsonElement yieldList))
            {
                foreach (JsonProperty yielded in yieldList.EnumerateObject())
                    yields[NodeOf(scene, yielded.Name)] = Mask(yielded.Value, _flagBits);
            }
        }

        JsonElement start = logic.GetProperty("start");
        Start = NodeOf(start.GetProperty("room").GetString()!, Text(start.GetProperty("node")));
        Goal = Compiled(logic.GetProperty("goal"), false);
        Nodes = nodes.Count;
        ExitOfNode = Table(exitOfNode, Walk.NoDoor);
        NodeOfExit = new int[scenes.Exits.Count];
        Array.Fill(NodeOfExit, -1);
        foreach ((int exit, int node) in nodeOfExit)
            NodeOfExit[exit] = node;
        Ways = WayTable(ways);
        BareWays = WayTable(bareWays);
        Locks = LockTable(locks);
        BareLocks = LockTable(bareLocks);
        Yields = new uint[Nodes];
        foreach ((int node, uint flags) in yields)
            Yields[node] = flags;
        ItemNodes = [.. items.Order()];
        if (_flagBits.Count > 32 || _obstacleBits.Count > 7)
            throw new InvalidDataException($"The logic has {_flagBits.Count} flags and {_obstacleBits.Count} obstacles: more than the walk's masks hold.");
    }

    /// <summary>How many nodes the logic has.</summary>
    public int Nodes { get; }

    /// <summary>Where play begins.</summary>
    public int Start { get; }

    public Test Goal { get; }

    /// <summary>The exit of each node that is a door: -1 for a door the rooms have not, <see cref="Walk.NoDoor"/> for a node that is no door.</summary>
    public int[] ExitOfNode { get; }

    /// <summary>The node of each exit the logic knows, -1 for one it does not.</summary>
    public int[] NodeOfExit { get; }

    public Way[][] Ways { get; }

    public Way[][] BareWays { get; }

    /// <summary>What leaving by each door requires, null for nothing.</summary>
    public Test?[] Locks { get; }

    public Test?[] BareLocks { get; }

    /// <summary>The flags reaching each node gives.</summary>
    public uint[] Yields { get; }

    /// <summary>The nodes items lie at.</summary>
    public int[] ItemNodes { get; }

    /// <summary>
    /// The nodes a player holding everything, or bare, reaches from where play begins (or from <paramref name="origin"/>),
    /// as the game's traversal walks, in the world whose exits lead as <paramref name="leads"/> says; and whether they
    /// reach what finishes the game.
    /// </summary>
    public (bool[] Reached, bool Finishes) Reached(int[] leads, bool bare = false, int origin = -1)
    {
        var walk = new Walk(this, bare, origin < 0 ? Start : origin);
        walk.Extend(leads);
        return (walk.Nodes, Goal.Holds(walk.Flags, 0));
    }

    /// <summary>
    /// Whether a player holding nothing but what the settings begin with reaches a place an item lies from where play
    /// begins, at the ship, and comes back from it: Map Rando's initially bireachable item location.
    /// </summary>
    public bool ReachesAnItemAndBack(int[] leads)
    {
        bool[] bare = Reached(leads, bare: true).Reached;
        foreach (int item in ItemNodes)
        {
            if (bare[item] && Reached(leads, bare: true, origin: item).Reached[Start])
                return true;
        }

        return false;
    }

    private static string Text(JsonElement element) => element.ValueKind == JsonValueKind.String ? element.GetString()! : element.GetRawText();

    private static uint Mask(JsonElement names, Dictionary<string, uint> bits)
    {
        uint mask = 0;
        foreach (JsonElement name in names.EnumerateArray())
            mask |= Bit(name.GetString()!, bits);
        return mask;
    }

    private static uint Bit(string name, Dictionary<string, uint> bits)
    {
        if (!bits.TryGetValue(name, out uint bit))
        {
            if (bits.Count >= 32)
                throw new InvalidDataException($"More than 32 names of the logic's kind of \"{name}\".");
            bit = 1u << bits.Count;
            bits.Add(name, bit);
        }

        return bit;
    }

    /// <summary>Whether a requirement the settings alone decide holds, holding everything or bare.</summary>
    private bool Holds(JsonElement requirement, bool bare)
    {
        if (requirement.ValueKind == JsonValueKind.String)
        {
            string text = requirement.GetString()!;
            if (text is "free" or "never")
                return text == "free";
            int colon = text.IndexOf(':', StringComparison.Ordinal);
            string kind = colon < 0 ? text : text[..colon];
            string what = colon < 0 ? "" : text[(colon + 1)..];
            return kind switch
            {
                "tech" => _techniques.Contains(what),
                "notable" => _notables.Contains(what),
                "item" => !bare,
                _ => true,
            };
        }

        if (requirement.TryGetProperty("runway", out JsonElement runway))
            return runway.GetDouble() >= _runway;
        if (bare && requirement.TryGetProperty("capacity", out JsonElement capacity))
            return _starting.GetValueOrDefault(capacity[0].GetString()!) >= capacity[1].GetDouble();
        if (bare && requirement.TryGetProperty("energy", out JsonElement energy))
            return _starting.GetValueOrDefault("energy") > energy.GetDouble() * _energyShare;
        return true;
    }

    /// <summary>A requirement made ready to ask, holding everything or bare.</summary>
    private Test Compiled(JsonElement requirement, bool bare)
    {
        if (requirement.ValueKind == JsonValueKind.String)
        {
            string text = requirement.GetString()!;
            int colon = text.IndexOf(':', StringComparison.Ordinal);
            string kind = colon < 0 ? text : text[..colon];
            string what = colon < 0 ? "" : text[(colon + 1)..];
            if (kind == "flag")
                return Test.Flag(Bit(what, _flagBits));
            if (kind is "obstacle" or "!obstacle")
                return Test.Obstacle(Bit(what, _obstacleBits), kind == "obstacle");
            return Holds(requirement, bare) ? Test.Always : Test.Never;
        }

        bool every = requirement.TryGetProperty("and", out JsonElement and);
        if (every || requirement.TryGetProperty("or", out and))
        {
            Test[] parts = [.. and.EnumerateArray().Select(each => Compiled(each, bare))];
            if (parts.Any(part => every ? part.IsNever : part.IsAlways))
                return every ? Test.Never : Test.Always;
            Test[] tests = [.. parts.Where(part => !part.IsAlways && !part.IsNever)];
            if (tests.Length == 0)
                return every ? Test.Always : Test.Never;
            return every ? Test.All(tests) : Test.Any(tests);
        }

        return Holds(requirement, bare) ? Test.Always : Test.Never;
    }

    private int[] Table(Dictionary<int, int> values, int none)
    {
        int[] table = new int[Nodes];
        Array.Fill(table, none);
        foreach ((int node, int value) in values)
            table[node] = value;
        return table;
    }

    private Way[][] WayTable(Dictionary<int, List<Way>> ways)
    {
        var table = new Way[Nodes][];
        for (int node = 0; node < Nodes; node++)
            table[node] = ways.TryGetValue(node, out List<Way>? list) ? [.. list] : [];
        return table;
    }

    private Test?[] LockTable(Dictionary<int, Test> locks)
    {
        var table = new Test?[Nodes];
        foreach ((int node, Test test) in locks)
            table[node] = test;
        return table;
    }
}

/// <summary>
/// What a player holding everything, or bare, reaches from a node, as <see cref="LooseLogic.Reached"/> walks it, kept as
/// the map is laid so that a map laid further only extends it: a map laid further only ever lets the player reach more,
/// so what was reached stays reached, and the walk goes on from the exits that led nowhere before and the ways a flag
/// held back. It reaches exactly the nodes a walk begun anew does for the same exits; a map taken back is walked anew.
/// </summary>
internal sealed class Walk
{
    /// <summary>What <see cref="LooseLogic.ExitOfNode"/> gives a node that is no door.</summary>
    public const int NoDoor = -2;

    private readonly LooseLogic _logic;
    private readonly Way[][] _ways;
    private readonly Test?[] _locks;
    /// <summary>
    /// The states reached, a bit for each node and set of obstacles cleared (at most seven obstacles, so 128 sets a node):
    /// read directly, not hashed.
    /// </summary>
    private readonly ulong[] _seen;
    private readonly Stack<(int Node, uint Cleared)> _todo = new();
    private List<(Test Requires, uint Cleared, int Node, uint NextCleared, uint Sets)> _heldBack = [];
    private List<(int Node, uint Cleared)> _dangling = [];

    public Walk(LooseLogic logic, bool bare, int start)
    {
        _logic = logic;
        (_ways, _locks) = bare ? (logic.BareWays, logic.BareLocks) : (logic.Ways, logic.Locks);
        Nodes = new bool[logic.Nodes];
        _seen = new ulong[logic.Nodes * 128 / 64];
        Go(start, 0);
    }

    /// <summary>The nodes reached so far.</summary>
    public bool[] Nodes { get; }

    /// <summary>The flags held so far.</summary>
    public uint Flags { get; private set; }

    /// <summary>Walks on in the world whose exits lead as <paramref name="leads"/> says, a world laid at least as far as the last.</summary>
    public void Extend(int[] leads)
    {
        List<(int Node, uint Cleared)> dangling = _dangling;
        _dangling = [];
        foreach ((int node, uint cleared) in dangling)
        {
            if (!Leave(leads, node, cleared))
                _dangling.Add((node, cleared));
        }

        while (true)
        {
            uint found = 0;
            while (_todo.Count > 0)
            {
                (int at, uint cleared) = _todo.Pop();
                found |= _logic.Yields[at];
                foreach (Way way in _ways[at])
                {
                    if (way.Requires.Holds(Flags, cleared))
                    {
                        found |= way.Sets;
                        Go(way.To, cleared | way.Clears);
                    }
                    else
                    {
                        _heldBack.Add((way.Requires, cleared, way.To, cleared | way.Clears, way.Sets));
                    }
                }

                if (_logic.ExitOfNode[at] != NoDoor && !Leave(leads, at, cleared))
                    _dangling.Add((at, cleared));
            }

            found &= ~Flags;
            while (found != 0)
            {
                Flags |= found;
                found = 0;
                var still = new List<(Test, uint, int, uint, uint)>(_heldBack.Count);
                foreach ((Test requires, uint cleared, int node, uint nextCleared, uint sets) in _heldBack)
                {
                    if (requires.Holds(Flags, cleared))
                    {
                        found |= sets;
                        Go(node, nextCleared);
                    }
                    else
                    {
                        still.Add((requires, cleared, node, nextCleared, sets));
                    }
                }

                _heldBack = still;
                found &= ~Flags;
            }

            if (_todo.Count == 0)
                return;
        }
    }

    /// <summary>Takes the door at <paramref name="at"/>, as the game's traversal does; whether it led anywhere.</summary>
    private bool Leave(int[] leads, int at, uint cleared)
    {
        int exit = _logic.ExitOfNode[at];
        int to = exit < 0 ? -1 : leads[exit];
        int node = to < 0 ? -1 : _logic.NodeOfExit[to];
        if (node < 0)
            return false;
        Test? test = _locks[at];
        if (test is null || test.Holds(Flags, cleared))
            Go(node, 0);
        else
            _heldBack.Add((test, cleared, node, 0, 0));
        return true;
    }

    private void Go(int node, uint cleared)
    {
        int state = node * 128 + (int)cleared;
        ulong bit = 1UL << (state & 63);
        if ((_seen[state >> 6] & bit) == 0)
        {
            _seen[state >> 6] |= bit;
            Nodes[node] = true;
            _todo.Push((node, cleared));
        }
    }
}
