using System.Text.Json;
using Game.Randomizer;

namespace MapMaker;

/// <summary>What an end of a room is to the map: a door, a fall through sand, or the way in such a fall comes to.</summary>
internal enum Role
{
    Door,
    Fall,
    WayIn,
}

/// <summary>An end of a room the map joins anew.</summary>
/// <summary>
/// An end of sand of a cluster: the cluster, the end, the cell it lies in where the cluster lies unmoved, and the way
/// out of it to the cell it meets.
/// </summary>
internal sealed record SandEnd(List<string> Cluster, End End, (int X, int Y) At, (int X, int Y) Out);

internal sealed record End(Exit Exit, Role Role)
{
    /// <summary>What the end is, by its kind and the way it faces (<see cref="World.Key"/>).</summary>
    public int Key { get; set; }

    /// <summary>What an end meeting it is: an end meets those whose key is this.</summary>
    public int MeetingKey { get; set; }

    /// <summary>The cell of its room it is in, as Map Rando's room maps place it (<see cref="World.EndCell"/>).</summary>
    public (int X, int Y) Cell { get; set; }
}

/// <summary>The escape's timings (escape.json): whether a world's ship is reached from Mother Brain's room, as Map Rando asks.</summary>
internal sealed class Escape
{
    private readonly Dictionary<int, HashSet<int>> _across = [];
    private readonly Dictionary<int, HashSet<int>> _back = [];
    private readonly Dictionary<string, int> _ends;
    private readonly int _exits;
    private (int[][] Across, int[][] Back)? _tables;

    public Escape(string escapeFile, RandomizerSettings settings, Scenes scenes)
    {
        _exits = scenes.Exits.Count;
        _ends = scenes.Exits.ToDictionary(exit => exit.Written, exit => exit.Id, StringComparer.Ordinal);
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(escapeFile));
        JsonElement escape = document.RootElement;
        Start = EndOf(PoolMap.SceneOf(escape.GetProperty("start").GetProperty("room").GetString()!), escape.GetProperty("start").GetProperty("exit").GetString()!);
        Ship = EndOf(PoolMap.SceneOf(escape.GetProperty("ship").GetProperty("room").GetString()!), escape.GetProperty("ship").GetProperty("exit").GetString()!);
        HashSet<string> techniques = [.. settings.Techniques];
        var held = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["can_mid_air_morph"] = techniques.Contains("canMidAirMorph"),
            ["can_acid_dive"] = techniques.Contains("canSuitlessLavaDive"),
            ["can_kago"] = techniques.Contains("canKago"),
            ["can_moonfall"] = techniques.Contains("canMoonfall"),
            ["can_off_camera_shot"] = techniques.Contains("canOffScreenSuperShot"),
            ["can_reverse_gate"] = techniques.Contains("canHyperGateShot"),
            ["can_hero_shot"] = techniques.Contains("canHeroShot"),
            ["can_one_tap_shortcharge"] = settings.Runway <= 25,
            ["enemies_cleared"] = false,
            ["can_use_power_bombs"] = false,
        };
        foreach (JsonElement room in escape.GetProperty("rooms").EnumerateArray())
        {
            string scene = PoolMap.SceneOf(room.GetProperty("room").GetString()!);
            foreach (JsonElement way in room.GetProperty("ways").EnumerateArray())
            {
                if (!way.GetProperty("requires").EnumerateArray().All(requirement => held[requirement.GetString()!]))
                    continue;
                int from = EndOf(scene, way.GetProperty("from").GetString()!), to = EndOf(scene, way.GetProperty("to").GetString()!);
                Add(_across, from, to);
                Add(_back, to, from);
            }
        }
    }

    public int Start { get; }

    public int Ship { get; }

    /// <summary>
    /// Every end the escape comes to from Mother Brain's room, as the world's exits lead: whether each end, by its number,
    /// is one.
    /// </summary>
    public bool[] EndsReached(int[] leads, Dictionary<int, int>? joined = null)
    {
        (int[][] across, _) = Tables();
        bool[] seen = new bool[across.Length];
        var todo = new Stack<int>();
        seen[Start] = true;
        todo.Push(Start);
        while (todo.Count > 0)
        {
            int at = todo.Pop();
            foreach (int next in across[at])
            {
                if (!seen[next])
                {
                    seen[next] = true;
                    todo.Push(next);
                }
            }

            if (at >= _exits)
                continue;
            int to = joined is not null && joined.TryGetValue(at, out int anew) ? anew : leads[at];
            if (to >= 0 && !seen[to])
            {
                seen[to] = true;
                todo.Push(to);
            }
        }

        return seen;
    }

    public bool Reached(int[] leads) => EndsReached(leads)[Ship];

    /// <summary>Whether the ship is reached as <paramref name="leads"/> say, but for the exits <paramref name="joined"/> leads anew.</summary>
    public bool Reached(int[] leads, Dictionary<int, int> joined) => EndsReached(leads, joined)[Ship];

    /// <summary>Every end the escape comes to the ship from, as the world's exits lead: whether each end, by its number, is one.</summary>
    public bool[] ToShip(int[] leads)
    {
        (_, int[][] back) = Tables();
        int[] first = new int[back.Length];
        Array.Fill(first, -1);
        int[] next = new int[leads.Length];
        for (int exit = 0; exit < leads.Length; exit++)
        {
            if (leads[exit] < 0)
                continue;
            next[exit] = first[leads[exit]];
            first[leads[exit]] = exit;
        }

        bool[] seen = new bool[back.Length];
        var todo = new Stack<int>();
        seen[Ship] = true;
        todo.Push(Ship);
        while (todo.Count > 0)
        {
            int at = todo.Pop();
            foreach (int before in back[at])
            {
                if (!seen[before])
                {
                    seen[before] = true;
                    todo.Push(before);
                }
            }

            for (int led = first[at]; led >= 0; led = next[led])
            {
                if (!seen[led])
                {
                    seen[led] = true;
                    todo.Push(led);
                }
            }
        }

        return seen;
    }

    /// <summary>The escape's ways across rooms, from each end and back to it, by the ends' numbers.</summary>
    private (int[][] Across, int[][] Back) Tables() => _tables ??= (Table(_across), Table(_back));

    private int[][] Table(Dictionary<int, HashSet<int>> ways)
    {
        var table = new int[_ends.Count][];
        for (int end = 0; end < table.Length; end++)
            table[end] = ways.TryGetValue(end, out HashSet<int>? to) ? [.. to] : [];
        return table;
    }

    private static void Add(Dictionary<int, HashSet<int>> ways, int from, int to)
    {
        if (!ways.TryGetValue(from, out HashSet<int>? set))
            ways[from] = set = [];
        set.Add(to);
    }

    /// <summary>The end of the escape a room's end of that name is: its exit's, or one of the escape's own.</summary>
    private int EndOf(string scene, string name)
    {
        string written = $"{scene}|{name}";
        if (!_ends.TryGetValue(written, out int end))
        {
            end = _exits + (_ends.Count - _exits);
            _ends.Add(written, end);
        }

        return end;
    }
}

/// <summary>The rooms, their doors, what moves together, and what of them cannot move or be joined anew.</summary>
internal sealed class World
{
    public const string Toilet = "res://game/rooms/maridia/toilet.tscn";
    public const string LandingSite = "res://game/rooms/crateria/landing_site.tscn";
    public const string MotherBrain = "res://game/rooms/tourian/mother_brain.tscn";

    /// <summary>Mother Brain's room's left door, where the escape begins (Map Rando's escape timer's).</summary>
    public static readonly ExitRef EscapeDoor = new(MotherBrain, "ToTourianEscape1");

    /// <summary>The six areas the map is parted into, each drawn on its own area's map.</summary>
    public static readonly string[] Areas = ["crateria", "brinstar", "norfair", "wrecked_ship", "maridia", "tourian"];

    /// <summary>Map Rando's default landmarks: the room each area is grown from.</summary>
    public static readonly Dictionary<string, string> Landmarks = new(StringComparer.Ordinal)
    {
        [LandingSite] = "crateria",
        ["res://game/rooms/brinstar/kraid.tscn"] = "brinstar",
        ["res://game/rooms/norfair/ridley.tscn"] = "norfair",
        ["res://game/rooms/wrecked_ship/phantoon.tscn"] = "wrecked_ship",
        ["res://game/rooms/maridia/draygon.tscn"] = "maridia",
        [MotherBrain] = "tourian",
    };

    /// <summary>
    /// The rooms of this game that are parts of one room of Map Rando's (map-gen's room_definitions/zebes.json), with that
    /// room: the East Pants Room is the Pants Room's east, and the Homing Geemer Room a part of the West Ocean's.
    /// </summary>
    private static readonly Dictionary<string, string> Merged = new(StringComparer.Ordinal)
    {
        ["res://game/rooms/maridia/east_pants.tscn"] = "res://game/rooms/maridia/pants.tscn",
        ["res://game/rooms/crateria/pre_bowling.tscn"] = "res://game/rooms/crateria/west_ocean.tscn",
    };

    /// <summary>The areas that stay as they are.</summary>
    private static readonly HashSet<string> KeptAreas = new(StringComparer.Ordinal) { "ceres" };

    private static readonly (int X, int Y)[] WaysOut = [(1, 0), (-1, 0), (0, 1), (0, -1)]; // Door.Way: Right, Left, Down, Up
    private static readonly int[] Opposite = [1, 0, 3, 2];

    private readonly Dictionary<string, int> _keys = new(StringComparer.Ordinal);
    private readonly Dictionary<ExitRef, Exit> _exits;

    public World(Scenes scenes, LooseLogic logic, Escape escape, string crossingsFile)
    {
        Scenes = scenes;
        Logic = logic;
        Escape = escape;
        Rooms = scenes.Rooms;
        var exits = scenes.Exits.ToDictionary(exit => exit.Ref);
        _exits = exits;
        foreach (Exit exit in scenes.Exits)
        {
            if (exit.To is { } to && !exits.ContainsKey(to))
                throw new InvalidDataException($"{exit.Written} leads to {to}, which is no exit.");
        }

        Kept = [.. Rooms.Values.Where(room => KeptAreas.Contains(room.Area)).Select(room => room.Scene)];
        var parent = Rooms.Keys.ToDictionary(scene => scene, scene => scene, StringComparer.Ordinal);
        string Find(string scene)
        {
            while (parent[scene] != scene)
            {
                parent[scene] = parent[parent[scene]];
                scene = parent[scene];
            }

            return scene;
        }

        foreach ((string scene, string roomOf) in Merged)
            parent[Find(scene)] = Find(roomOf);
        Clusters = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string scene in Rooms.Keys)
        {
            string root = Find(scene);
            if (!Clusters.TryGetValue(root, out List<string>? members))
                Clusters[root] = members = [];
            members.Add(scene);
        }

        ClusterOf = Rooms.Keys.ToDictionary(scene => scene, Find, StringComparer.Ordinal);
        foreach (string scene in Kept)
        {
            if (Clusters[ClusterOf[scene]].Any(other => !KeptAreas.Contains(Rooms[other].Area)))
                throw new InvalidDataException($"The kept room {scene} moves with rooms of Zebes.");
        }

        // Where the Toilet may cross a room: its cells between its own over one or more of the room's in a column Map
        // Rando allows, its own clear of the room. Each is the room and the Toilet's cell from the room's.
        Room toilet = Rooms[Toilet];
        var own = toilet.Shape.ToHashSet();
        List<int> between = [.. Enumerable.Range(0, toilet.Screens.Y).Where(y => !own.Contains((0, y)))];
        ToiletCrossings = [];
        using (JsonDocument crossings = JsonDocument.Parse(File.ReadAllText(crossingsFile)))
        {
            foreach (JsonProperty crossed in crossings.RootElement.GetProperty("columns").EnumerateObject())
            {
                var cells = Rooms[crossed.Name].Shape.ToHashSet();
                foreach (JsonElement columnElement in crossed.Value.EnumerateArray())
                {
                    int column = columnElement.GetInt32();
                    for (int dy = -toilet.Screens.Y; dy < toilet.Screens.Y + 8; dy++)
                    {
                        if (toilet.Shape.Any(cell => cells.Contains((column, dy + cell.Y))))
                            continue;
                        if (between.Any(y => cells.Contains((column, dy + y))))
                            ToiletCrossings.Add((crossed.Name, (column, dy)));
                    }
                }
            }
        }

        if (ClusterOf[Toilet] != Toilet || Clusters[Toilet].Count != 1)
            throw new InvalidDataException("The Toilet moves with another room.");
        List<string> landmarkClusters = [.. Landmarks.Keys.Select(scene => ClusterOf[scene])];
        if (landmarkClusters.Distinct().Count() != landmarkClusters.Count)
            throw new InvalidDataException("Two landmarks move together.");

        // The ends a map joins anew: doors that lead both ways, falls through sand and the ways in they fall to. A door's
        // further blocks of its doorway follow the door: the one whose way leads back to it is the door.
        Fixed = new int[scenes.Exits.Count];
        Array.Fill(Fixed, -1);
        Follows = [];
        Ends = Rooms.Keys.ToDictionary(scene => scene, _ => new List<End>(), StringComparer.Ordinal);
        foreach (Exit exit in scenes.Exits.OrderBy(exit => exit.Written, StringComparer.Ordinal))
        {
            if (exit.To is not { } leadsTo)
                continue;
            Exit target = exits[leadsTo];
            bool inside = Kept.Contains(exit.Room) || Kept.Contains(leadsTo.Room) || ClusterOf[exit.Room] == ClusterOf[leadsTo.Room];
            if (target.WayIn)
            {
                if (inside)
                {
                    Fixed[exit.Id] = target.Id;
                }
                else
                {
                    Ends[exit.Room].Add(new End(exit, Role.Fall));
                    Ends[target.Room].Add(new End(target, Role.WayIn));
                }

                continue;
            }

            if (target.To != exit.Ref)
            {
                Exit? main = Rooms[exit.Room].Exits.FirstOrDefault(other => other != exit && other.To == leadsTo && exits[other.To.Value].To == other.Ref);
                if (main is not null)
                    Follows.Add((exit.Id, main.Id));
                else
                    Fixed[exit.Id] = target.Id;
                continue;
            }

            if (inside)
                Fixed[exit.Id] = target.Id;
            else
                Ends[exit.Room].Add(new End(exit, Role.Door));
        }

        foreach (End end in Ends.Values.SelectMany(ends => ends))
        {
            end.Key = KeyId(Key(end, false));
            end.MeetingKey = KeyId(Key(end, true));
            end.Cell = EndCell(end);
        }

        // How many of its room's other ends a player holding everything comes to from each end, within the room, the
        // flags of the world taken as held: a room is entered first by an end that opens the rest of it, as Map Rando's
        // generator joins its rooms' parts by their connections.
        Opens = new int[scenes.Exits.Count];
        foreach ((string scene, List<End> ends) in Ends)
        {
            List<int> nodes = [.. ends.Select(end => logic.NodeOfExit[end.Exit.Id])];
            foreach (End end in ends)
            {
                int start = logic.NodeOfExit[end.Exit.Id];
                var seen = new HashSet<int> { start };
                var todo = new Stack<int>();
                todo.Push(start);
                while (todo.Count > 0)
                {
                    int at = todo.Pop();
                    if (at < 0)
                        continue;
                    foreach (Way way in logic.Ways[at])
                    {
                        if (seen.Add(way.To))
                            todo.Push(way.To);
                    }
                }

                Opens[end.Exit.Id] = nodes.Distinct().Count(node => node >= 0 && node != start && seen.Contains(node));
            }
        }

        Keys = _keys.Count;
        FollowersOf = Follows.GroupBy(follow => follow.Main).ToDictionary(group => group.Key, group => group.Select(follow => follow.Exit).ToList());
        EndKeys = new Dictionary<List<string>, int[]>(ReferenceEqualityComparer.Instance);
        RareOf = new Dictionary<List<string>, bool>(ReferenceEqualityComparer.Instance);
        foreach (List<string> members in Clusters.Values)
            EndKeys[members] = [.. members.SelectMany(scene => Ends[scene]).Select(end => end.Key)];
        Rare = Clusters.Keys.ToDictionary(root => root, root => Clusters[root].Any(scene => Landmarks.ContainsKey(scene))
            || Clusters[root].Any(scene => Ends[scene].Any(end => end.Role != Role.Door || Kind(end.Exit, end.Role).Name == "elevator")), StringComparer.Ordinal);
        foreach (List<string> members in Clusters.Values)
            RareOf[members] = Rare[ClusterOf[members[0]]];

        // Each cluster's ends of sand and cells where they lie unmoved, and every end of sand by its key, cluster by
        // cluster in the order of Clusters: worked out once, for the map's checks of its ways through sand (#4949).
        SandOf = new Dictionary<List<string>, SandEnd[]>(ReferenceEqualityComparer.Instance);
        CellsOf = new Dictionary<List<string>, HashSet<(int X, int Y)>>(ReferenceEqualityComparer.Instance);
        var byKey = new Dictionary<int, List<SandEnd>>();
        foreach (List<string> members in Clusters.Values)
        {
            var sand = new List<SandEnd>();
            var cells = new HashSet<(int X, int Y)>();
            foreach (string scene in members)
            {
                Room room = Rooms[scene];
                foreach ((int x, int y) in room.Shape)
                    cells.Add((room.Cell.X + x, room.Cell.Y + y));
                foreach (End end in Ends[scene])
                {
                    if (end.Role == Role.Door)
                        continue;
                    var each = new SandEnd(members, end, (room.Cell.X + end.Cell.X, room.Cell.Y + end.Cell.Y), WayOut(end.Exit.Travel));
                    sand.Add(each);
                    if (!byKey.TryGetValue(end.Key, out List<SandEnd>? ofKey))
                        byKey[end.Key] = ofKey = [];
                    ofKey.Add(each);
                }
            }

            SandOf[members] = [.. sand];
            CellsOf[members] = cells;
        }

        SandByKey = byKey.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
    }

    /// <summary>Each cluster's ends of sand, by the cluster.</summary>
    public Dictionary<List<string>, SandEnd[]> SandOf { get; }

    /// <summary>Each cluster's cells where its rooms lie unmoved, by the cluster.</summary>
    public Dictionary<List<string>, HashSet<(int X, int Y)>> CellsOf { get; }

    /// <summary>Every end of sand of the clusters, by its key.</summary>
    public Dictionary<int, SandEnd[]> SandByKey { get; }

    public Scenes Scenes { get; }

    public LooseLogic Logic { get; }

    public Escape Escape { get; }

    public Dictionary<string, Room> Rooms { get; }

    /// <summary>The rooms that stay as they are.</summary>
    public HashSet<string> Kept { get; }

    /// <summary>The rooms that move together, by the first of them.</summary>
    public Dictionary<string, List<string>> Clusters { get; }

    public Dictionary<string, string> ClusterOf { get; }

    public List<(string Room, (int X, int Y) Cell)> ToiletCrossings { get; }

    /// <summary>Where each exit that is not joined anew leads, -1 for one that is, or leads nowhere.</summary>
    public int[] Fixed { get; }

    /// <summary>The further blocks of a doorway, each with the door it follows.</summary>
    public List<(int Exit, int Main)> Follows { get; }

    /// <summary>The further blocks of each door's doorway, by the door.</summary>
    public Dictionary<int, List<int>> FollowersOf { get; }

    /// <summary>The ends of each room that a map joins anew.</summary>
    public Dictionary<string, List<End>> Ends { get; }

    /// <summary>How many of its room's other ends each end opens.</summary>
    public int[] Opens { get; }

    /// <summary>Whether a cluster, by its first room, is a landmark or has an end of a rare kind, sand or an elevator's (the Toilet aside).</summary>
    public Dictionary<string, bool> Rare { get; }

    /// <summary>How many kinds of end there are, by the way they face (<see cref="End.Key"/>).</summary>
    public int Keys { get; }

    /// <summary>The keys of every end of each cluster's rooms, by the cluster.</summary>
    public Dictionary<List<string>, int[]> EndKeys { get; }

    /// <summary>Whether each cluster is rare (<see cref="Rare"/>), by the cluster.</summary>
    public Dictionary<List<string>, bool> RareOf { get; }

    public static (int X, int Y) WayOut(int travel) => WaysOut[travel];

    /// <summary>What an end is joined to: a door to a door of its kind facing it, a fall to a way in facing it.</summary>
    public (string Name, int Facing) Kind(Exit exit, Role role)
    {
        if (role != Role.Door)
            return ("sand", role == Role.Fall ? exit.Travel : Opposite[exit.Travel]);
        if (exit.Travel is 0 or 1)
            return ("across", exit.Travel == 0 ? 1 : 0);
        Exit partner = _exits[exit.To!.Value];
        bool lift = exit.Step == 0 || partner.Step == 0;
        return (lift ? "elevator" : "up and down", exit.Travel == 2 ? 1 : 0);
    }

    /// <summary>The cell of the room an end is in, as Map Rando's room maps place it: an elevator's at the end of its shaft.</summary>
    private (int X, int Y) EndCell(End end)
    {
        if (end.Role == Role.Door && Kind(end.Exit, end.Role).Name == "elevator")
        {
            List<int> column = [.. Rooms[end.Exit.Room].Shape.Where(cell => cell.X == end.Exit.Cell.X).Select(cell => cell.Y)];
            return (end.Exit.Cell.X, end.Exit.Travel == 2 ? column.Max() : column.Min());
        }

        return end.Exit.Cell;
    }

    /// <summary>
    /// What an end is, by its kind and the way it faces; with <paramref name="meeting"/>, what an end meeting it is: so
    /// that an end meets those whose key is its meeting key.
    /// </summary>
    private string Key(End end, bool meeting)
    {
        int travel = meeting ? Opposite[end.Exit.Travel] : end.Exit.Travel;
        if (end.Role == Role.Door)
            return $"{Kind(end.Exit, end.Role).Name}|{travel}";
        Role role = meeting ? (end.Role == Role.Fall ? Role.WayIn : Role.Fall) : end.Role;
        return $"{role}|{travel}";
    }

    private int KeyId(string key)
    {
        if (!_keys.TryGetValue(key, out int id))
        {
            id = _keys.Count;
            _keys.Add(key, id);
        }

        return id;
    }
}
