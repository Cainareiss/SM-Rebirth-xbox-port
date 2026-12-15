using System.Text.Json;

namespace MapMaker;

/// <summary>
/// The ways through each room with nothing but what Samus begins with, at one skill (map-gen's data/initial-item-graph.json):
/// its model is told of a map whether an item can be reached from the ship and come back from.
/// </summary>
internal sealed class StartGraph
{
    public StartGraph(string file, World world, string roomsFile)
    {
        using JsonDocument data = JsonDocument.Parse(File.ReadAllText(file));
        JsonElement[] nodes = [.. data.RootElement.GetProperty("nodes").EnumerateArray()];
        NodeCount = nodes.Length;
        var nodeOf = new Dictionary<(int Room, int Node), int>();
        for (int node = 0; node < nodes.Length; node++)
            nodeOf.Add((nodes[node].GetProperty("room_id").GetInt32(), nodes[node].GetProperty("node_id").GetInt32()), node);
        Start = nodeOf[ModelSettings.Start];
        Item = [.. nodes.Select(node => node.GetProperty("item").GetBoolean())];

        JsonElement[] graphs = [.. data.RootElement.GetProperty("graphs").EnumerateArray()];
        GraphCount = graphs.Length;
        Graph = Array.FindIndex(graphs, graph => graph.GetProperty("difficulty").GetString() == ModelSettings.Skill && graph.GetProperty("wall_jump").GetBoolean());
        (int From, int To)[] edges = [.. graphs[Graph].GetProperty("edges").EnumerateArray().Select(edge => (edge[0].GetInt32(), edge[1].GetInt32()))];
        Leads = [.. Enumerable.Range(0, NodeCount).Select(node => edges.Where(edge => edge.From == node).Select(edge => edge.To).ToArray())];
        Comes = [.. Enumerable.Range(0, NodeCount).Select(node => edges.Where(edge => edge.To == node).Select(edge => edge.From).ToArray())];

        // Each door's node, by its number in Map Rando's room.
        NodeOfEnd = new int[world.Ends.Length];
        EndOfNode = new int[NodeCount];
        Array.Fill(EndOfNode, -1);
        using JsonDocument rooms = JsonDocument.Parse(File.ReadAllText(roomsFile));
        RoomNodes = new int[world.Pieces.Length][];
        foreach (Piece piece in world.Pieces)
        {
            JsonElement room = rooms.RootElement[piece.Id];
            int id = room.GetProperty("room_id").GetInt32();
            RoomNodes[piece.Id] = [.. Enumerable.Range(0, NodeCount).Where(node => nodes[node].GetProperty("room_id").GetInt32() == id)];
            int[] doors = [.. room.GetProperty("doors").EnumerateArray().SelectMany(part => part.EnumerateArray()).Select(door => door.GetProperty("id").GetInt32())];
            for (int door = 0; door < doors.Length; door++)
            {
                int node = nodeOf[(id, doors[door])];
                NodeOfEnd[piece.Ends[door].Id] = node;
                EndOfNode[node] = piece.Ends[door].Id;
            }
        }
    }

    public int NodeCount { get; }

    public int GraphCount { get; }

    /// <summary>The node Samus begins at, and the number of the skill's graph.</summary>
    public int Start { get; }

    public int Graph { get; }

    public bool[] Item { get; }

    public int[][] Leads { get; }

    public int[][] Comes { get; }

    public int[] NodeOfEnd { get; }

    public int[] EndOfNode { get; }

    public int[][] RoomNodes { get; }
}

/// <summary>
/// Of each place of the rooms laid, whether Samus gets there from where she begins, and back, with nothing found: 0 not,
/// 1 so, 2 so by a way past an item (map-gen's InitialItemState).
/// </summary>
internal sealed class StartReach(StartGraph graph)
{
    private readonly byte[] _out = new byte[graph.NodeCount], _back = new byte[graph.NodeCount];
    private readonly Stack<int> _next = new();

    public void Clear()
    {
        Array.Clear(_out);
        Array.Clear(_back);
    }

    public void CopyFrom(StartReach other)
    {
        other._out.CopyTo(_out, 0);
        other._back.CopyTo(_back, 0);
    }

    /// <summary>Adds a room, each end joined as <paramref name="joined"/> says.</summary>
    public void Add(int piece, int[] joined)
    {
        Spread(_out, graph.Leads, piece, joined);
        Spread(_back, graph.Comes, piece, joined);
    }

    /// <summary>Whether an item is reached and come back from.</summary>
    public bool HasItem
    {
        get
        {
            for (int node = 0; node < _out.Length; node++)
            {
                if (graph.Item[node] && _out[node] > 0 && _back[node] > 0)
                    return true;
            }

            return false;
        }
    }

    /// <summary>What is told of an end: three times how it is got to, and how it is come back from.</summary>
    public (int Out, int Back) At(int end) => (_out[graph.NodeOfEnd[end]], _back[graph.NodeOfEnd[end]]);

    private void Spread(byte[] reached, int[][] ways, int piece, int[] joined)
    {
        _next.Clear();
        foreach (int node in graph.RoomNodes[piece])
        {
            if (node == graph.Start)
            {
                reached[node] = (byte)(graph.Item[node] ? 2 : 1);
                _next.Push(node);
            }

            if (Across(node) is >= 0 and int other && reached[other] != 0)
                _next.Push(other);
        }

        while (_next.TryPop(out int node))
        {
            foreach (int way in ways[node])
                Reach(node, way);
            if (Across(node) is >= 0 and int other)
                Reach(node, other);
        }

        int Across(int node) => graph.EndOfNode[node] is >= 0 and int end && joined[end] is >= 0 and int met ? graph.NodeOfEnd[met] : -1;

        void Reach(int from, int to)
        {
            byte value = graph.Item[to] ? (byte)2 : reached[from];
            if (value <= reached[to])
                return;
            reached[to] = value;
            _next.Push(to);
        }
    }
}
