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

/// <summary>
/// An end of sand of a cluster: the cluster, the end, the cell it lies in where the cluster lies unmoved, and the way
/// out of it to the cell it meets.
/// </summary>
internal sealed record SandEnd(Cluster Cluster, End End, (int X, int Y) At, (int X, int Y) Out);

/// <summary>
/// Rooms that move together on the map, and all that is fixed of them, worked out once as the world is read, so that a
/// map laying them asks nothing of them twice: their ends, their ends of sand, their cells where they lie unmoved with
/// the box about them and their sums, the areas their landmarks begin, and which of the world's rooms they hold.
/// </summary>
internal sealed class Cluster
{
    public required int Id { get; init; }

    /// <summary>Its rooms' scenes, in the order the world lists them.</summary>
    public required List<string> Scenes { get; init; }

    /// <summary>Its rooms by their numbers (<see cref="World.RoomList"/>), as <see cref="Scenes"/> lists them.</summary>
    public required int[] Rooms { get; init; }

    /// <summary>Its cells where it lies unmoved, as a list.</summary>
    public required (int X, int Y)[] CellList { get; init; }

    /// <summary>Whether each cell of <see cref="Box"/> is one of its own, row by row across the box.</summary>
    public required bool[] Mask { get; init; }

    /// <summary>Whether the cell at <paramref name="x"/>, <paramref name="y"/>, where it lies unmoved, is one of its own.</summary>
    public bool Covers(int x, int y) =>
        x >= Box.X0 && x <= Box.X1 && y >= Box.Y0 && y <= Box.Y1 && Mask[(y - Box.Y0) * (Box.X1 - Box.X0 + 1) + x - Box.X0];

    /// <summary>Every end of its rooms, room by room.</summary>
    public required End[] Ends { get; init; }

    /// <summary>The keys of its ends, as <see cref="Ends"/> lists them.</summary>
    public required int[] Keys { get; init; }

    /// <summary>Its ends of sand, which name it: set once it is made.</summary>
    public SandEnd[] Sand { get; set; } = [];

    /// <summary>Its cells where it lies unmoved.</summary>
    public required HashSet<(int X, int Y)> Cells { get; init; }

    /// <summary>The box about its cells where it lies unmoved.</summary>
    public required (int X0, int Y0, int X1, int Y1) Box { get; init; }

    /// <summary>The sums of its cells' columns and rows where it lies unmoved.</summary>
    public required (long X, long Y) Sum { get; init; }

    /// <summary>The areas its landmarks begin, by their numbers, room by room.</summary>
    public required int[] Landmarks { get; init; }

    /// <summary>Whether it is a landmark or has an end of a rare kind, sand or an elevator's (the Toilet aside).</summary>
    public required bool Rare { get; init; }

    public required bool HoldsLandingSite { get; init; }

    public required bool HoldsMotherBrain { get; init; }

    /// <summary>Whether it holds a room that stays as it is, or is the Toilet, laid only with the room it crosses: it is not laid as itself.</summary>
    public required bool Stays { get; init; }
}

/// <summary>An end of a room the map joins anew.</summary>
internal sealed record End(Exit Exit, Role Role)
{
    /// <summary>Its room's number (<see cref="World.RoomList"/>).</summary>
    public int Room { get; set; }

    /// <summary>What the end is, by its kind and the way it faces (<see cref="World.Key"/>).</summary>
    public int Key { get; set; }

    /// <summary>What an end meeting it is: an end meets those whose key is this.</summary>
    public int MeetingKey { get; set; }

    /// <summary>The cell of its room it is in, as Map Rando's room maps place it (<see cref="World.EndCell"/>).</summary>
    public (int X, int Y) Cell { get; set; }
}

/// <summary>
/// The arrays and stack the escape's walks are worked out in, one a layout's, so that no walk makes its own: each walk's
/// answer is its own array, until that walk is asked again.
/// </summary>
internal sealed class EscapeScratch
{
    public bool[] Reached = [];
    public bool[] Homeward = [];
    public int[] First = [];
    public int[] Next = [];
    public readonly Stack<int> Todo = new();

    /// <summary><paramref name="array"/> of <paramref name="length"/>, cleared: made the first time, and again only for another length.</summary>
    public T[] Sized<T>(ref T[] array, int length)
    {
        if (array.Length != length)
            array = new T[length];
        else
            Array.Clear(array);
        return array;
    }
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
    /// Every end the escape comes to from Mother Brain's room, as the world's exits lead, but for the exits
    /// <paramref name="joined"/> leads anew: whether each end, by its number, is one. Worked out in
    /// <paramref name="scratch"/>, whose <see cref="EscapeScratch.Reached"/> it is, until it is asked again.
    /// </summary>
    public bool[] EndsReached(int[] leads, EscapeScratch scratch, Dictionary<int, int>? joined = null)
    {
        (int[][] across, _) = Tables();
        bool[] seen = scratch.Sized(ref scratch.Reached, across.Length);
        Stack<int> todo = scratch.Todo;
        todo.Clear();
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

    /// <summary>Whether the ship is reached as <paramref name="leads"/> say, but for the exits <paramref name="joined"/> leads anew.</summary>
    public bool Reached(int[] leads, EscapeScratch scratch, Dictionary<int, int>? joined = null) => EndsReached(leads, scratch, joined)[Ship];

    /// <summary>
    /// Every end the escape comes to the ship from, as the world's exits lead: whether each end, by its number, is one.
    /// Worked out in <paramref name="scratch"/>, whose <see cref="EscapeScratch.Homeward"/> it is, until it is asked again.
    /// </summary>
    public bool[] ToShip(int[] leads, EscapeScratch scratch)
    {
        (_, int[][] back) = Tables();
        int[] first = scratch.Sized(ref scratch.First, back.Length);
        Array.Fill(first, -1);
        int[] next = scratch.Sized(ref scratch.Next, leads.Length);
        for (int exit = 0; exit < leads.Length; exit++)
        {
            if (leads[exit] < 0)
                continue;
            next[exit] = first[leads[exit]];
            first[leads[exit]] = exit;
        }

        bool[] seen = scratch.Sized(ref scratch.Homeward, back.Length);
        Stack<int> todo = scratch.Todo;
        todo.Clear();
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

        RoomList = [.. Rooms.Values];
        RoomIdOf = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int id = 0; id < RoomList.Length; id++)
            RoomIdOf[RoomList[id].Scene] = id;
        ToiletRoom = RoomIdOf[Toilet];
        MotherBrainRoom = RoomIdOf[MotherBrain];
        EscapeDoorExit = scenes.Exits.Single(exit => exit.Ref == EscapeDoor).Id;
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
            end.Room = RoomIdOf[end.Exit.Room];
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
        FollowersOf = new int[scenes.Exits.Count][];
        Array.Fill(FollowersOf, []);
        foreach (IGrouping<int, (int Exit, int Main)> group in Follows.GroupBy(follow => follow.Main))
            FollowersOf[group.Key] = [.. group.Select(follow => follow.Exit)];
        var rare = Clusters.Keys.ToDictionary(root => root, root => Clusters[root].Any(scene => Landmarks.ContainsKey(scene))
            || Clusters[root].Any(scene => Ends[scene].Any(end => end.Role != Role.Door || Kind(end.Exit, end.Role).Name == "elevator")), StringComparer.Ordinal);

        // Each cluster and all that is fixed of it, in the order of Clusters, and then its ends of sand, which name it, and
        // every end of sand by its key: worked out once, for every map laid (#4949).
        var clusters = new List<Cluster>(Clusters.Count);
        foreach ((string root, List<string> members) in Clusters)
        {
            var cells = new HashSet<(int X, int Y)>();
            (int X0, int Y0, int X1, int Y1) box = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
            (long X, long Y) sum = (0, 0);
            foreach (string scene in members)
            {
                Room room = Rooms[scene];
                foreach ((int x, int y) in room.Shape)
                {
                    (int X, int Y) cell = (room.Cell.X + x, room.Cell.Y + y);
                    cells.Add(cell);
                    box = (Math.Min(box.X0, cell.X), Math.Min(box.Y0, cell.Y), Math.Max(box.X1, cell.X), Math.Max(box.Y1, cell.Y));
                    sum = (sum.X + cell.X, sum.Y + cell.Y);
                }
            }

            int width = box.X1 - box.X0 + 1;
            var mask = new bool[width * (box.Y1 - box.Y0 + 1)];
            foreach ((int x, int y) in cells)
                mask[(y - box.Y0) * width + x - box.X0] = true;
            clusters.Add(new Cluster
            {
                Id = clusters.Count,
                Scenes = members,
                Rooms = [.. members.Select(scene => RoomIdOf[scene])],
                CellList = [.. cells],
                Mask = mask,
                Ends = [.. members.SelectMany(scene => Ends[scene])],
                Keys = [.. members.SelectMany(scene => Ends[scene]).Select(end => end.Key)],
                Cells = cells,
                Box = box,
                Sum = sum,
                Landmarks = [.. members.Where(Landmarks.ContainsKey).Select(scene => Array.IndexOf(Areas, Landmarks[scene]))],
                Rare = rare[root],
                HoldsLandingSite = members.Contains(LandingSite),
                HoldsMotherBrain = members.Contains(MotherBrain),
                Stays = members.Any(Kept.Contains) || members.Contains(Toilet),
            });
        }

        var byKey = new List<SandEnd>?[Keys];
        foreach (Cluster cluster in clusters)
        {
            var sand = new List<SandEnd>();
            foreach (string scene in cluster.Scenes)
            {
                Room room = Rooms[scene];
                foreach (End end in Ends[scene])
                {
                    if (end.Role == Role.Door)
                        continue;
                    var each = new SandEnd(cluster, end, (room.Cell.X + end.Cell.X, room.Cell.Y + end.Cell.Y), WayOut(end.Exit.Travel));
                    sand.Add(each);
                    (byKey[end.Key] ??= []).Add(each);
                }
            }

            cluster.Sand = [.. sand];
        }

        ClusterList = [.. clusters];
        SandByKey = [.. byKey.Select(ofKey => ofKey?.ToArray() ?? [])];
        Laid = [.. clusters.Where(cluster => !cluster.Stays)];
        LandingCluster = clusters.Single(cluster => cluster.HoldsLandingSite);
        ClusterOfScene = new Dictionary<string, Cluster>(StringComparer.Ordinal);
        foreach (Cluster cluster in clusters)
        {
            foreach (string scene in cluster.Scenes)
                ClusterOfScene[scene] = cluster;
        }

        ShapeOf = [.. RoomList.Select(room => room.Shape.ToHashSet())];
        ToiletGaps = [.. between];
        EndsOf = [.. RoomList.Select(room => Ends[room.Scene].ToArray())];
        ToiletCrossingRooms = [.. ToiletCrossings.Select(crossing => (RoomIdOf[crossing.Room], crossing.Cell))];
        ClusterOfRoom = [.. RoomList.Select(room => ClusterOfScene[room.Scene])];
    }

    /// <summary>The cluster each room is in, by the room's number.</summary>
    public Cluster[] ClusterOfRoom { get; }

    /// <summary>Every room, numbered by its place here: a room's number reads it, its ends and its shape directly.</summary>
    public Room[] RoomList { get; }

    /// <summary>Each room's number, by its scene: read as the world is made and a map written, never while one is laid.</summary>
    public Dictionary<string, int> RoomIdOf { get; }

    /// <summary>The ends of each room that a map joins anew, by the room's number.</summary>
    public End[][] EndsOf { get; }

    public int ToiletRoom { get; }

    public int MotherBrainRoom { get; }

    /// <summary>The number of Mother Brain's room's escape door's exit (<see cref="EscapeDoor"/>).</summary>
    public int EscapeDoorExit { get; }

    /// <summary>Where the Toilet may cross a room (<see cref="ToiletCrossings"/>), the room by its number.</summary>
    public (int Room, (int X, int Y) Cell)[] ToiletCrossingRooms { get; }

    /// <summary>Every cluster, in the order of <see cref="Clusters"/>.</summary>
    public Cluster[] ClusterList { get; }

    /// <summary>The clusters a map lays itself, in the order of <see cref="Clusters"/>: those that do not stay as they are.</summary>
    public Cluster[] Laid { get; }

    /// <summary>The cluster that holds the Landing Site, which a map grows from.</summary>
    public Cluster LandingCluster { get; }

    /// <summary>The cluster each room is in.</summary>
    public Dictionary<string, Cluster> ClusterOfScene { get; }

    /// <summary>Each room's cells where it lies within its own map, as a set, by the room's number.</summary>
    public HashSet<(int X, int Y)>[] ShapeOf { get; }

    /// <summary>The rows of the Toilet's column between its own cells, which it crosses another room through.</summary>
    public int[] ToiletGaps { get; }

    /// <summary>Every end of sand of the clusters, by its key.</summary>
    public SandEnd[][] SandByKey { get; }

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

    /// <summary>The further blocks of each door's doorway, by the door's exit's number: none for most.</summary>
    public int[][] FollowersOf { get; }

    /// <summary>The ends of each room that a map joins anew.</summary>
    public Dictionary<string, List<End>> Ends { get; }

    /// <summary>How many of its room's other ends each end opens.</summary>
    public int[] Opens { get; }

    /// <summary>How many kinds of end there are, by the way they face (<see cref="End.Key"/>).</summary>
    public int Keys { get; }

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
