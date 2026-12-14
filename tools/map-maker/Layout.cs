using Game.Randomizer;

namespace MapMaker;

/// <summary>
/// One map being laid, as Map Rando's generator lays its maps: every cluster of Zebes joined by an end to one already
/// laid, at random, each given an area as it is laid; and the map written as the pool holds it.
/// </summary>
internal sealed class Layout
{
    /// <summary>Map Rando's map: 72 cells across and down (map-gen's configs/zebes.json, map_size).</summary>
    private const int Grid = 72;

    /// <summary>
    /// How much of an area's map of 64 by 32 cells an area may fill: the HUD's little map reads two cells past an edge
    /// (Map Rando's area_bounding_box is 62 by 31).
    /// </summary>
    private const int Columns = 60, Rows = 30;

    private const int FirstColumn = 2, FirstRow = 1;

    /// <summary>Map Rando's least and most cells of an area (min_area_size, max_area_size).</summary>
    private const int LeastArea = 80, MostArea = 400;

    /// <summary>The most candidates tried for one open door, while the map is grown.</summary>
    private const int CandidatesTried = 60;

    /// <summary>The fewest ends left open while the map is grown, so that it does not close before every room is laid.</summary>
    private const int Frontier = 2;

    /// <summary>While the player comes to fewer open ends than this, a cluster that brings more ends is laid first.</summary>
    private const int Thin = 8;

    /// <summary>How many times the mean of the begun areas' cells an area may hold before a room laid beside it goes elsewhere.</summary>
    private const double Balance = 1.5;

    /// <summary>How much nearer the area of the room a cluster is laid beside counts than it lies.</summary>
    private const double Beside = 0.6;

    /// <summary>
    /// Every so many clusters laid the map is kept, to be taken up again there, with other choices, where it cannot go on;
    /// and so many times in all.
    /// </summary>
    private const int KeepEvery = 10, TakenUp = 40;

    /// <summary>The most clusters tried beside the Landing Site for one by which an item is reached holding nothing.</summary>
    private const int StartTried = 400;

    /// <summary>The most clusters tried at the ends the escape comes to, for one by which it reaches the ship.</summary>
    private const int HomingTried = 40;

    private readonly World _world;
    private readonly Random _rng;

    /// <summary>The room the Toilet crosses, and the Toilet's cell from that room's: it is laid with that room.</summary>
    private readonly (string Room, (int X, int Y) Cell) _toilet;

    private Dictionary<string, (int X, int Y)> _place = new(StringComparer.Ordinal);
    private Dictionary<(int X, int Y), string> _occupied = [];
    private HashSet<(int X, int Y)> _reserved = [];
    private int[] _joined;
    // Each area by its number in World.Areas: the area of every room laid; each area's cells, the sums of their columns
    // and rows, and the box about them; and the areas begun, in the order they were.
    private Dictionary<string, int> _area = new(StringComparer.Ordinal);
    private int[] _sizes = new int[World.Areas.Length];
    private (long X, long Y)[] _sums = new (long, long)[World.Areas.Length];
    private (int X0, int Y0, int X1, int Y1)[] _boxes = new (int, int, int, int)[World.Areas.Length];
    private List<int> _begun = [];

    /// <summary>The most open ends found yet, which a list of them is made to hold.</summary>
    private int _openEnds = 16;

    /// <summary>A scratch list of the options of the cluster being tried, kept so that it does not grow anew for each.</summary>
    private readonly List<(End End, End Other)> _options = [];

    /// <summary>The least and most column and row of the cells laid, kept as rooms are laid; none before any is.</summary>
    private (int X0, int Y0, int X1, int Y1)? _extent;

    /// <summary>The walk of the map as laid, extended as clusters are laid and begun anew as the map is taken back.</summary>
    private Walk? _walked;

    /// <summary>Where every exit leads on the map as laid (<see cref="Leads"/>), until a cluster is laid or the map taken back.</summary>
    private int[]? _leads;

    /// <summary>The ends of sand of the rooms laid, in the order they were laid: the open ones are those joined to none.</summary>
    private List<End> _sandLaid = [];

    /// <summary>
    /// The checks of a cluster laid somewhere made on one step of the map, which does not change within it: whether it
    /// fits, shuts sand and strands sand (with the area it would take). Forgotten at each step.
    /// </summary>
    private readonly Dictionary<(List<string> Cluster, int X, int Y), (bool Fits, bool Shuts)> _placed = [];
    private readonly Dictionary<(List<string> Cluster, int X, int Y, int Area), bool> _strands = [];

    public Layout(World world, Random rng)
    {
        _world = world;
        _rng = rng;
        _joined = new int[world.Scenes.Exits.Count];
        Array.Fill(_joined, -1);
        _toilet = world.ToiletCrossings[rng.Next(world.ToiletCrossings.Count)];
    }

    private sealed record State(
        Dictionary<string, (int X, int Y)> Place, Dictionary<(int X, int Y), string> Occupied, HashSet<(int X, int Y)> Reserved, int[] Joined,
        Dictionary<string, int> Area, int[] Sizes, (long X, long Y)[] Sums, (int X0, int Y0, int X1, int Y1)[] Boxes, List<int> Begun,
        (int X0, int Y0, int X1, int Y1)? Extent, List<List<string>> Clusters);

    /// <summary>
    /// Lays every cluster of Zebes on the map, each joined by an end to one already laid, at random: but a cluster with an
    /// end of a rare kind (sand, an elevator), the Toilet or a landmark first, whenever it can be laid, so that it is laid
    /// while an end it meets is open. Each cluster is given an area as it is laid, as Map Rando's generator gives one
    /// (<see cref="AreaFor"/>). The map grows from the Landing Site, a cluster laid beside it first by which a player holding
    /// nothing reaches an item and comes back (<see cref="LayStart"/>). Whether every one is laid.
    /// </summary>
    /// <summary>Why the last <see cref="Grow"/> failed: the start beside the ship, a way through sand left that nothing can meet, or no cluster laid after every take-up.</summary>
    public string Failure { get; private set; } = "";

    public bool Grow()
    {
        List<List<string>> clusters = [.. _world.Clusters.Values.Where(members => !members.Any(_world.Kept.Contains) && !members.Contains(World.Toilet))];
        Shuffle(clusters);
        List<string> first = clusters.First(members => members.Contains(World.LandingSite));
        clusters.Remove(first);
        Put(first, (0, 0), AreaNumber(World.Landmarks[World.LandingSite]));
        if (!LayStart(clusters))
        {
            Failure = "start";
            return false;
        }

        var kept = new List<(int Count, State State)>();
        int takenUp = 0;
        while (clusters.Count > 0)
        {
            if (clusters.Count % KeepEvery == 0 && (kept.Count == 0 || kept[^1].Count != clusters.Count))
                kept.Add((clusters.Count, Save(clusters)));
            List<End> every = OpenEnds(reachedOnly: false);
            // The open ends a cluster still to be laid could meet, and so the ends that keep the map open.
            bool[] wanted = new bool[_world.Keys];
            foreach (List<string> members in clusters)
            {
                foreach (int key in _world.EndKeys[members])
                    wanted[key] = true;
            }

            int usable = every.Count(end => wanted[end.MeetingKey]);
            // Mother Brain's room is come to by its right door, as the player comes to her; until her escape reaches the
            // ship, a cluster is laid first at an open end her escape comes to that makes it reach the ship, her room's
            // left door first, as Map Rando's maps give the escape its way, while the rest of the map grows first at the
            // ends the escape comes to the ship from, so that the two meet.
            bool[] homeward = [];
            bool placed = false;
            _placed.Clear();
            _strands.Clear();
            bool[]? came = _place.ContainsKey(World.MotherBrain) ? _world.Escape.EndsReached(Leads()) : null;
            if (came is not null && !came[_world.Escape.Ship])
            {
                int[] leads = Leads();
                homeward = _world.Escape.ToShip(leads);
                List<End> escaping = [.. every.Where(end => came[end.Exit.Id]).OrderBy(end => end.Exit.Ref != World.EscapeDoor)];
                placed = LayOne(clusters, escaping, usable, wanted, homeward, homing: true);
            }
            else if (!_place.ContainsKey(World.MotherBrain))
            {
                homeward = _world.Escape.ToShip(Leads());
            }

            // A way through sand left open is met first: Map Rando's maps join every one (#4949). A map with one that no
            // cluster still to be laid can meet never joins it: it is taken up again at once, not tried cluster by cluster.
            List<End> sandOpen = [.. every.Where(end => end.Role != Role.Door)];
            bool stranded = Stranded(clusters, null);
            if (!stranded && !placed && sandOpen.Count > 0)
                placed = LayOne(clusters, sandOpen, usable, wanted, homeward);
            if (!stranded)
                placed = placed || LayOne(clusters, OpenEnds(reachedOnly: true), usable, wanted, homeward) || LayOne(clusters, every, usable, wanted, homeward);
            if (!placed)
            {
                // Taken up again where it was last kept, a kept place given up once it has failed twice.
                if (takenUp >= TakenUp || kept.Count == 0)
                {
                    Failure = stranded ? "stranded sand" : "stuck";
                    return false;
                }

                takenUp++;
                if (takenUp % 2 == 0 && kept.Count > 1)
                    kept.RemoveAt(kept.Count - 1);
                clusters = Restore(kept[^1].State);
            }
        }

        return true;
    }

    /// <summary>
    /// Whether laying <paramref name="members"/> moved by <paramref name="moved"/> would leave a way through sand open that
    /// no cluster still to be laid can then meet: each open end of sand, the cluster's own among them, must have a cluster
    /// of the rest that fits where it meets it, or the map can never join it (#4949). Laid and taken back, to look.
    /// </summary>
    private bool StrandsSand(List<List<string>> clusters, List<string> members, (int X, int Y) moved, int area)
    {
        if (_world.SandOf[members].Length == 0 && !AnyOpenSand())
            return false;
        // The map laid and taken back is the map before: its walk and its leads are kept, not worked out anew.
        (Walk? walked, int[]? leads) = (_walked, _leads);
        Undo undo = Put(members, moved, area);
        bool stranded = Stranded(clusters, members);
        TakeBack(undo);
        (_walked, _leads) = (walked, leads);
        return stranded;
    }

    /// <summary>Whether an end of sand laid is joined to none.</summary>
    private bool AnyOpenSand()
    {
        foreach (End end in _sandLaid)
        {
            if (_joined[end.Exit.Id] < 0)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the map as laid has a way through sand open that the clusters still to be laid, <paramref name="clusters"/>
    /// less <paramref name="laid"/>, can never meet: more open ends of one kind than the ends left that meet them (two ends
    /// already laid are never joined to each other), or one end that no cluster left fits at, shutting no sand and with an
    /// area to take it (#4949). Fitting and shutting only grow harder as the map grows, and so does an area's room once
    /// every area is begun.
    /// </summary>
    private bool Stranded(List<List<string>> clusters, List<string>? laid)
    {
        if (!AnyOpenSand())
            return false;
        var rest = new HashSet<List<string>>(clusters, ReferenceEqualityComparer.Instance);
        if (laid is not null)
            rest.Remove(laid);
        var needed = new Dictionary<int, int>();
        foreach (End end in _sandLaid)
        {
            if (_joined[end.Exit.Id] >= 0)
                continue;
            int wanted = needed[end.MeetingKey] = needed.GetValueOrDefault(end.MeetingKey) + 1;
            int left = 0;
            foreach (SandEnd partner in _world.SandByKey.GetValueOrDefault(end.MeetingKey, []))
            {
                if (rest.Contains(partner.Cluster))
                    left++;
            }

            if (wanted > left)
                return true;
        }

        foreach (End end in _sandLaid)
        {
            if (_joined[end.Exit.Id] >= 0)
                continue;
            (int X, int Y) beyond = Outward(end);
            bool meetable = false;
            foreach (SandEnd partner in _world.SandByKey.GetValueOrDefault(end.MeetingKey, []))
            {
                if (!rest.Contains(partner.Cluster))
                    continue;
                (int X, int Y) by = (beyond.X - partner.At.X, beyond.Y - partner.At.Y);
                if (Fits(partner.Cluster, by) && !ShutsSand(partner.Cluster, by) && AreaCouldTake(partner.Cluster, by))
                {
                    meetable = true;
                    break;
                }
            }

            if (!meetable)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether some area could take <paramref name="members"/> moved by <paramref name="moved"/>, as <see cref="AreaFor"/>
    /// judges an area's room, drawing nothing: its landmark's area, or while an area is not yet begun any, or a begun one
    /// whose box and cells stay within Map Rando's.
    /// </summary>
    private bool AreaCouldTake(List<string> members, (int X, int Y) moved)
    {
        List<(int X, int Y)> cells = [.. members.SelectMany(scene => CellsOf(scene, moved))];
        if (ToiletMoved(members, moved) is { } toilet)
            cells.AddRange(CellsOf(World.Toilet, toilet));
        List<int> landmarks = [.. members.Where(World.Landmarks.ContainsKey).Select(scene => AreaNumber(World.Landmarks[scene]))];
        if (landmarks.Count == 0 && _begun.Count < World.Areas.Length)
            return true;
        IEnumerable<int> choices = landmarks.Count > 0 ? landmarks : _begun;
        int minX = cells.Min(cell => cell.X), maxX = cells.Max(cell => cell.X), minY = cells.Min(cell => cell.Y), maxY = cells.Max(cell => cell.Y);
        foreach (int area in choices)
        {
            (int X0, int Y0, int X1, int Y1) box = (minX, minY, maxX, maxY);
            if (_sizes[area] > 0)
            {
                (int X0, int Y0, int X1, int Y1) old = _boxes[area];
                box = (Math.Min(box.X0, old.X0), Math.Min(box.Y0, old.Y0), Math.Max(box.X1, old.X1), Math.Max(box.Y1, old.Y1));
            }

            if (box.X1 - box.X0 < Columns && box.Y1 - box.Y0 < Rows && _sizes[area] + cells.Count <= MostArea)
                return true;
        }

        return false;
    }

    /// <summary>Whether every way through sand is joined, as on every map Map Rando patches (<see cref="ShutsSand"/>, #4949).</summary>
    public bool JoinsEverySand() => !AnyOpenSand();

    /// <summary>
    /// Whether laying <paramref name="members"/> moved by <paramref name="moved"/> would shut a way through sand: an end of
    /// sand of its own whose cell beyond is taken, by the map or by the cluster, by a room that does not meet it there, or an
    /// open end of sand of the map whose cell beyond the cluster takes without meeting it. Map Rando walls up a door its map
    /// joins to none (get_walls, randomize.rs), but has no wall for a door of sand (patch.rs: a wall down or up is chosen by
    /// the door's offset, which no sand door has), so every map it patches joins every way through sand: one shut here
    /// trapped Samus in its pit (#4949).
    /// </summary>
    private bool ShutsSand(List<string> members, (int X, int Y) moved)
    {
        SandEnd[] sand = _world.SandOf[members];
        if (sand.Length == 0 && !AnyOpenSand())
            return false;
        HashSet<(int X, int Y)> cells = _world.CellsOf[members];
        HashSet<(int X, int Y)>? toiletCells = ToiletMoved(members, moved) is { } toilet ? [.. CellsOf(World.Toilet, toilet)] : null;
        bool Covers((int X, int Y) cell) => cells.Contains((cell.X - moved.X, cell.Y - moved.Y)) || (toiletCells?.Contains(cell) ?? false);

        // Whether one of the cluster's ends of sand, where it would lie, meets an end at a cell facing it.
        bool ClusterMeets(int key, (int X, int Y) at, (int X, int Y) beyond)
        {
            foreach (SandEnd other in sand)
            {
                (int X, int Y) otherAt = (other.At.X + moved.X, other.At.Y + moved.Y);
                if (other.End.Key == key && otherAt == beyond && (otherAt.X + other.Out.X, otherAt.Y + other.Out.Y) == at)
                    return true;
            }

            return false;
        }

        foreach (SandEnd own in sand)
        {
            (int X, int Y) at = (own.At.X + moved.X, own.At.Y + moved.Y);
            (int X, int Y) beyond = (at.X + own.Out.X, at.Y + own.Out.Y);
            if (!(Covers(beyond) || _occupied.ContainsKey(beyond) || _reserved.Contains(beyond)))
                continue;
            if (ClusterMeets(own.End.MeetingKey, at, beyond))
                continue;
            if (_occupied.TryGetValue(beyond, out string? room)
                && _world.Ends[room].Any(other => _joined[other.Exit.Id] < 0 && other.Key == own.End.MeetingKey && At(other) == beyond && Outward(other) == at))
                continue;
            return true;
        }

        foreach (End end in _sandLaid)
        {
            if (_joined[end.Exit.Id] >= 0)
                continue;
            (int X, int Y) beyond = Outward(end);
            if (Covers(beyond) && !ClusterMeets(end.MeetingKey, At(end), beyond))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Lays a cluster beside the Landing Site by which a player holding nothing but what the settings begin with reaches a
    /// place an item lies from the ship and comes back, as Map Rando's generator is made to give its maps one (its reward
    /// for an initial item); whether one is laid.
    /// </summary>
    private bool LayStart(List<List<string>> clusters)
    {
        // A cluster with an end beyond the one it is joined by, so that the Landing Site is not shut in behind it.
        var options = new List<(End End, List<string> Members, End Other)>();
        foreach (End end in OpenEnds(reachedOnly: false))
        {
            foreach (List<string> members in clusters)
            {
                if (members.Sum(scene => _world.Ends[scene].Count) <= 1)
                    continue;
                foreach (string scene in members)
                {
                    foreach (End other in _world.Ends[scene])
                    {
                        if (end.MeetingKey == other.Key)
                            options.Add((end, members, other));
                    }
                }
            }
        }

        Shuffle(options);
        foreach ((End end, List<string> members, End other) in options.Take(StartTried))
        {
            (int X, int Y) beyond = Outward(end);
            Room room = _world.Rooms[other.Exit.Room];
            (int X, int Y) moved = (beyond.X - room.Cell.X - other.Cell.X, beyond.Y - room.Cell.Y - other.Cell.Y);
            if (!Fits(members, moved) || ShutsSand(members, moved))
                continue;
            int area = AreaFor(members, moved, end.Exit.Room);
            if (area < 0)
                continue;
            (Walk? walked, int[]? leads) = (_walked, _leads);
            Undo undo = Put(members, moved, area);
            if (_world.Logic.ReachesAnItemAndBack(Leads()))
            {
                clusters.Remove(members);
                return true;
            }

            TakeBack(undo);
            (_walked, _leads) = (walked, leads);
        }

        return false;
    }

    /// <summary>Whether every area is begun and holds Map Rando's fewest cells.</summary>
    public bool AreasLargeEnough() => _sizes.All(size => size >= LeastArea);

    /// <summary>Where every exit leads on the map as laid, -1 for nowhere: those not joined anew, those joined, and those that follow a door.</summary>
    public int[] Leads() => _leads ??= LeadsOf(_joined);

    /// <summary>Where every exit leads on the map whose ends are joined as <paramref name="joined"/> says.</summary>
    private int[] LeadsOf(int[] joined)
    {
        int[] leads = (int[])_world.Fixed.Clone();
        for (int exit = 0; exit < leads.Length; exit++)
        {
            if (joined[exit] >= 0)
                leads[exit] = joined[exit];
        }

        foreach ((int exit, int main) in _world.Follows)
        {
            if (leads[main] >= 0)
                leads[exit] = leads[main];
        }

        return leads;
    }

    /// <summary>The map as the pool holds it: where every room lies, each area moved onto its own map, and where every exit leads.</summary>
    public PoolMap Written()
    {
        var places = new SortedDictionary<string, string>(StringComparer.Ordinal);
        for (int number = 0; number < World.Areas.Length; number++)
        {
            string area = World.Areas[number];
            List<string> scenes = [.. _area.Where(pair => pair.Value == number).Select(pair => pair.Key)];
            List<(int X, int Y)> cells = [.. scenes.SelectMany(scene => CellsOf(scene, MovedOf(scene)))];
            int minX = cells.Min(cell => cell.X), maxX = cells.Max(cell => cell.X), minY = cells.Min(cell => cell.Y), maxY = cells.Max(cell => cell.Y);
            (int X, int Y) shift = (FirstColumn + Scenes.FloorDiv(Columns - (maxX - minX + 1), 2) - minX, FirstRow + Scenes.FloorDiv(Rows - (maxY - minY + 1), 2) - minY);
            foreach (string scene in scenes)
                places[PoolMap.NameOf(scene)] = $"{area}|{_place[scene].X + shift.X}|{_place[scene].Y + shift.Y}";
        }

        foreach (string scene in _world.Kept)
        {
            Room room = _world.Rooms[scene];
            places[PoolMap.NameOf(scene)] = $"{room.Area}|{room.Cell.X}|{room.Cell.Y}";
        }

        var leads = new SortedDictionary<string, string>(StringComparer.Ordinal);
        int[] all = Leads();
        List<Exit> exits = _world.Scenes.Exits;
        for (int exit = 0; exit < all.Length; exit++)
        {
            if (all[exit] >= 0)
                leads[$"{PoolMap.NameOf(exits[exit].Room)}|{exits[exit].Name}"] = $"{PoolMap.NameOf(exits[all[exit]].Room)}|{exits[all[exit]].Name}";
        }

        return new PoolMap { Places = new Dictionary<string, string>(places, StringComparer.Ordinal), Leads = new Dictionary<string, string>(leads, StringComparer.Ordinal) };
    }

    private List<(int X, int Y)> CellsOf(string scene, (int X, int Y) moved)
    {
        Room room = _world.Rooms[scene];
        var cells = new List<(int X, int Y)>(room.Shape.Count);
        foreach ((int x, int y) in room.Shape)
            cells.Add((room.Cell.X + moved.X + x, room.Cell.Y + moved.Y + y));
        return cells;
    }

    /// <summary>How far the Toilet is moved, laid with the cluster <paramref name="members"/> moved so far, if it crosses a room of it.</summary>
    private (int X, int Y)? ToiletMoved(List<string> members, (int X, int Y) moved)
    {
        (string crossed, (int dx, int dy)) = _toilet;
        if (!members.Contains(crossed))
            return null;
        Room room = _world.Rooms[crossed], toilet = _world.Rooms[World.Toilet];
        return (room.Cell.X + moved.X + dx - toilet.Cell.X, room.Cell.Y + moved.Y + dy - toilet.Cell.Y);
    }

    /// <summary>The Toilet's cells of its column between its own, which it crosses another room through.</summary>
    private List<(int X, int Y)> GapsOf((int X, int Y) moved)
    {
        Room room = _world.Rooms[World.Toilet];
        var own = room.Shape.ToHashSet();
        return [.. Enumerable.Range(0, room.Screens.Y).Where(y => !own.Contains((0, y))).Select(y => (room.Cell.X + moved.X, room.Cell.Y + moved.Y + y))];
    }

    private (int X, int Y) MovedOf(string scene)
    {
        Room room = _world.Rooms[scene];
        return (_place[scene].X - room.Cell.X, _place[scene].Y - room.Cell.Y);
    }

    private (int X, int Y) At(End end)
    {
        (int x, int y) = _place[end.Exit.Room];
        return (x + end.Cell.X, y + end.Cell.Y);
    }

    private (int X, int Y) Outward(End end)
    {
        (int x, int y) = At(end);
        (int dx, int dy) = World.WayOut(end.Exit.Travel);
        return (x + dx, y + dy);
    }

    /// <summary>
    /// The ends of the rooms laid that are joined to none, with nothing beyond them; with <paramref name="reachedOnly"/>,
    /// those alone a player holding everything reaches in the map as it is laid so far, where a cluster is laid first,
    /// so that the player comes to it.
    /// </summary>
    private List<End> OpenEnds(bool reachedOnly)
    {
        var ends = new List<End>(_openEnds);
        foreach (string scene in _place.Keys)
        {
            foreach (End end in _world.Ends[scene])
            {
                if (_joined[end.Exit.Id] >= 0)
                    continue;
                (int X, int Y) beyond = Outward(end);
                if (!_occupied.ContainsKey(beyond) && !_reserved.Contains(beyond))
                    ends.Add(end);
            }
        }

        _openEnds = Math.Max(_openEnds, ends.Count);
        if (!reachedOnly)
            return ends;
        _walked ??= new Walk(_world.Logic, bare: false, _world.Logic.Start);
        _walked.Extend(Leads());
        bool[] reached = _walked.Nodes;
        int[] nodeOf = _world.Logic.NodeOfExit;
        return [.. ends.Where(end => nodeOf[end.Exit.Id] >= 0 && reached[nodeOf[end.Exit.Id]])];
    }

    private bool Fits(List<string> cluster, (int X, int Y) moved)
    {
        if (ToiletMoved(cluster, moved) is null)
        {
            // Without the Toilet: every cell free, and the map no larger than Map Rando's, the cells read where they lie.
            (int X0, int Y0, int X1, int Y1) bounds = _extent ?? (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
            foreach (string scene in cluster)
            {
                Room room = _world.Rooms[scene];
                foreach ((int x, int y) in room.Shape)
                {
                    (int X, int Y) cell = (room.Cell.X + moved.X + x, room.Cell.Y + moved.Y + y);
                    if (_occupied.ContainsKey(cell) || _reserved.Contains(cell))
                        return false;
                    bounds = (Math.Min(bounds.X0, cell.X), Math.Min(bounds.Y0, cell.Y), Math.Max(bounds.X1, cell.X), Math.Max(bounds.Y1, cell.Y));
                }
            }

            return bounds.X1 - bounds.X0 < Grid && bounds.Y1 - bounds.Y0 < Grid;
        }

        List<(int X, int Y)> cells = [.. cluster.SelectMany(scene => CellsOf(scene, moved))];
        if (ToiletMoved(cluster, moved) is { } toilet)
        {
            // The Toilet comes with the room it crosses: its own cells free, and its cells between them the crossed
            // room's or free, so that it crosses that room alone.
            var crossed = CellsOf(_toilet.Room, moved).ToHashSet();
            var gaps = GapsOf(toilet);
            if (gaps.Any(cell => _occupied.ContainsKey(cell) || _reserved.Contains(cell)))
                return false;
            var gapSet = gaps.ToHashSet();
            if (cells.Any(cell => gapSet.Contains(cell) && !crossed.Contains(cell)))
                return false;
            // Its own cells clear of the cluster's too: the room it crosses may move with another (the Pants Room with the
            // East Pants Room), which make_maps.py let it lie over, giving a map the game cannot draw (#4939).
            List<(int X, int Y)> own = CellsOf(World.Toilet, toilet);
            var clusterCells = cells.ToHashSet();
            if (own.Any(clusterCells.Contains))
                return false;
            cells.AddRange(own);
        }

        if (cells.Any(cell => _occupied.ContainsKey(cell) || _reserved.Contains(cell)))
            return false;
        int minX = cells.Min(cell => cell.X), maxX = cells.Max(cell => cell.X), minY = cells.Min(cell => cell.Y), maxY = cells.Max(cell => cell.Y);
        if (_extent is { } extent)
        {
            (minX, minY, maxX, maxY) = (Math.Min(minX, extent.X0), Math.Min(minY, extent.Y0), Math.Max(maxX, extent.X1), Math.Max(maxY, extent.Y1));
        }

        return maxX - minX < Grid && maxY - minY < Grid;
    }

    /// <summary>
    /// What one <see cref="Put"/> did, to be undone (<see cref="TakeBack"/>): the rooms it laid, the cells it took and set
    /// aside, the exits it joined, and the extent, area and ends of sand laid as they were.
    /// </summary>
    private sealed record Undo(
        List<string> Scenes, List<(int X, int Y)> Taken, List<(int X, int Y)> SetAside, List<int> Joined,
        (int X0, int Y0, int X1, int Y1)? Extent, int Area, int Size, (long X, long Y) Sum, (int X0, int Y0, int X1, int Y1) Box,
        int Begun, int SandLaid, int[]? Leads);

    /// <summary>Takes back what <paramref name="undo"/>'s <see cref="Put"/> did, the rooms it laid in the reverse of the order they were laid.</summary>
    private void TakeBack(Undo undo)
    {
        for (int at = undo.Scenes.Count - 1; at >= 0; at--)
        {
            _place.Remove(undo.Scenes[at]);
            _area.Remove(undo.Scenes[at]);
        }

        foreach ((int X, int Y) cell in undo.Taken)
            _occupied.Remove(cell);
        foreach ((int X, int Y) cell in undo.SetAside)
            _reserved.Remove(cell);
        foreach (int exit in undo.Joined)
            _joined[exit] = -1;
        _extent = undo.Extent;
        (_sizes[undo.Area], _sums[undo.Area], _boxes[undo.Area]) = (undo.Size, undo.Sum, undo.Box);
        _begun.RemoveRange(undo.Begun, _begun.Count - undo.Begun);
        _sandLaid.RemoveRange(undo.SandLaid, _sandLaid.Count - undo.SandLaid);
        _leads = undo.Leads;
    }

    private Undo Put(List<string> cluster, (int X, int Y) moved, int area)
    {
        var undo = new Undo([], [], [], [], _extent, area, _sizes[area], _sums[area], _boxes[area], _begun.Count, _sandLaid.Count, _leads);
        _leads = null;
        (int X, int Y)? toilet = ToiletMoved(cluster, moved);
        List<(string Scene, (int X, int Y) By)> laid = [.. cluster.Select(scene => (scene, moved))];
        if (toilet is { } toiletBy)
            laid.Add((World.Toilet, toiletBy));
        foreach ((string scene, (int X, int Y) by) in laid)
        {
            Room room = _world.Rooms[scene];
            _place[scene] = (room.Cell.X + by.X, room.Cell.Y + by.Y);
            _area[scene] = area;
            undo.Scenes.Add(scene);
            foreach (End end in _world.Ends[scene])
            {
                if (end.Role != Role.Door)
                    _sandLaid.Add(end);
            }

            foreach ((int X, int Y) cell in CellsOf(scene, by))
            {
                _occupied[cell] = scene;
                undo.Taken.Add(cell);
                (int X0, int Y0, int X1, int Y1) old = _extent ?? (cell.X, cell.Y, cell.X, cell.Y);
                _extent = (Math.Min(old.X0, cell.X), Math.Min(old.Y0, cell.Y), Math.Max(old.X1, cell.X), Math.Max(old.Y1, cell.Y));
                if (_sizes[area] == 0)
                {
                    _begun.Add(area);
                    _boxes[area] = (cell.X, cell.Y, cell.X, cell.Y);
                }

                _sizes[area]++;
                _sums[area] = (_sums[area].X + cell.X, _sums[area].Y + cell.Y);
                (int X0, int Y0, int X1, int Y1) box = _boxes[area];
                _boxes[area] = (Math.Min(box.X0, cell.X), Math.Min(box.Y0, cell.Y), Math.Max(box.X1, cell.X), Math.Max(box.Y1, cell.Y));
            }
        }

        if (toilet is { } gapsBy)
        {
            foreach ((int X, int Y) cell in GapsOf(gapsBy))
            {
                if (!_occupied.ContainsKey(cell) && _reserved.Add(cell))
                    undo.SetAside.Add(cell);
            }
        }

        // Every end of the cluster that meets one facing it, of its kind, is joined to it.
        foreach ((string scene, _) in laid)
        {
            foreach (End end in _world.Ends[scene])
            {
                if (_joined[end.Exit.Id] >= 0)
                    continue;
                (int X, int Y) beyond = Outward(end);
                if (!_occupied.TryGetValue(beyond, out string? otherRoom))
                    continue;
                foreach (End other in _world.Ends[otherRoom])
                {
                    if (_joined[other.Exit.Id] < 0 && end.MeetingKey == other.Key && At(other) == beyond && Outward(other) == At(end))
                    {
                        _joined[end.Exit.Id] = other.Exit.Id;
                        _joined[other.Exit.Id] = end.Exit.Id;
                        undo.Joined.Add(end.Exit.Id);
                        undo.Joined.Add(other.Exit.Id);
                        break;
                    }
                }
            }
        }

        return undo;
    }

    private State Save(List<List<string>> clusters) => new(
        new(_place, StringComparer.Ordinal), new(_occupied), [.. _reserved], (int[])_joined.Clone(), new(_area, StringComparer.Ordinal),
        (int[])_sizes.Clone(), ((long, long)[])_sums.Clone(), ((int, int, int, int)[])_boxes.Clone(), [.. _begun], _extent,
        [.. clusters]);

    private List<List<string>> Restore(State state)
    {
        _place = new(state.Place, StringComparer.Ordinal);
        _occupied = new(state.Occupied);
        _reserved = [.. state.Reserved];
        _joined = (int[])state.Joined.Clone();
        _area = new(state.Area, StringComparer.Ordinal);
        _sizes = (int[])state.Sizes.Clone();
        _sums = ((long, long)[])state.Sums.Clone();
        _boxes = ((int, int, int, int)[])state.Boxes.Clone();
        _begun = [.. state.Begun];
        _extent = state.Extent;
        _sandLaid = [.. _place.Keys.SelectMany(scene => _world.Ends[scene]).Where(end => end.Role != Role.Door)];
        // The map taken back reaches less: it is walked anew.
        _walked = null;
        _leads = null;
        // A cluster's rooms never change, only which clusters are still to be laid.
        return [.. state.Clusters];
    }

    /// <summary>
    /// Lays one of <paramref name="clusters"/> at one of the open <paramref name="ends"/>, the rare first, keeping the map
    /// open, at an end the escape comes to the ship from (<paramref name="homeward"/>) first; with <paramref name="homing"/>,
    /// only one by which the escape then reaches the ship, of the first tried. Whether one is laid.
    /// </summary>
    private bool LayOne(List<List<string>> clusters, List<End> ends, int usable, bool[] wanted, bool[] homeward, bool homing = false)
    {
        int tried = 0;
        int usableHere = ends.Count(end => wanted[end.MeetingKey]);
        // The open ends each kind of end meets, by its key.
        var meeting = new List<End>?[_world.Keys];
        foreach (End end in ends)
            (meeting[end.MeetingKey] ??= []).Add(end);

        var optionsOf = new List<(int Rare, int Brings, double Order, List<string> Members)>();
        foreach (List<string> members in clusters)
        {
            // A cluster laid takes one open end and brings its own others: the map is kept open enough for the rest.
            int[] keys = _world.EndKeys[members];
            int brings = -1;
            bool meets = false;
            foreach (int key in keys)
            {
                if (wanted[key])
                    brings++;
                meets |= meeting[key] is not null;
            }

            if (usable - 1 + brings < Math.Min(Frontier, clusters.Count - 1))
                continue;
            // While the player comes to few open ends, a cluster that brings more is laid first; one with no end meeting
            // an open end is no option.
            if (meets)
                optionsOf.Add((IsRare(members) ? 0 : 1, usableHere < Thin ? -brings : 0, _rng.NextDouble(), members));
        }

        optionsOf.Sort((one, other) => (one.Rare, one.Brings, one.Order).CompareTo((other.Rare, other.Brings, other.Order)));
        foreach ((_, _, _, List<string> members) in optionsOf)
        {
            List<(End End, End Other)> shuffled = _options;
            shuffled.Clear();
            foreach (string scene in members)
            {
                foreach (End other in _world.Ends[scene])
                {
                    if (meeting[other.Key] is { } met)
                    {
                        foreach (End end in met)
                            shuffled.Add((end, other));
                    }
                }
            }

            // Mother Brain's room by the door the player comes to her by; at an end the escape comes home from first; then
            // entered by an end that opens the most of it.
            Shuffle(shuffled);
            foreach ((End end, End other) in FirstTried(shuffled, members.Contains(World.MotherBrain), homeward))
            {
                (int X, int Y) beyond = Outward(end);
                Room room = _world.Rooms[other.Exit.Room];
                // The cluster is moved so that its end's cell lies beyond the open end's.
                (int X, int Y) moved = (beyond.X - room.Cell.X - other.Cell.X, beyond.Y - room.Cell.Y - other.Cell.Y);
                if (!_placed.TryGetValue((members, moved.X, moved.Y), out (bool Fits, bool Shuts) placing))
                {
                    bool fits = Fits(members, moved);
                    _placed[(members, moved.X, moved.Y)] = placing = (fits, fits && ShutsSand(members, moved));
                }

                if (!placing.Fits || placing.Shuts)
                    continue;
                int area = AreaFor(members, moved, end.Exit.Room);
                if (area < 0)
                    continue;
                if (!_strands.TryGetValue((members, moved.X, moved.Y, area), out bool strands))
                    _strands[(members, moved.X, moved.Y, area)] = strands = StrandsSand(clusters, members, moved, area);
                if (strands)
                    continue;
                if (homing)
                {
                    tried++;
                    if (tried > HomingTried)
                        return false;
                    if (!_world.Escape.Reached(Leads(), JoinedWith(members, moved)))
                        continue;
                }

                Put(members, moved, area);
                clusters.Remove(members);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The first <see cref="CandidatesTried"/> of the shuffled <paramref name="options"/>, as a stable sort orders them: at
    /// an end the escape comes home from (<paramref name="homeward"/>) first, then by an end that opens the most of its
    /// room; with <paramref name="motherBrain"/>, none by her room's escape door.
    /// </summary>
    private List<(End End, End Other)> FirstTried(List<(End End, End Other)> options, bool motherBrain, bool[] homeward)
    {
        var keys = new SortedSet<(bool Away, int Opens)>();
        foreach ((End end, End other) in options)
            keys.Add((!Homeward(homeward, end), -_world.Opens[other.Exit.Id]));
        var first = new List<(End End, End Other)>(CandidatesTried);
        foreach ((bool away, int opens) in keys)
        {
            foreach ((End end, End other) in options)
            {
                if (first.Count == CandidatesTried)
                    return first;
                if (motherBrain && other.Exit.Ref == World.EscapeDoor)
                    continue;
                if (!Homeward(homeward, end) == away && -_world.Opens[other.Exit.Id] == opens)
                    first.Add((end, other));
            }
        }

        return first;
    }

    /// <summary>Whether <paramref name="end"/> is one the escape comes to the ship from (<see cref="Escape.ToShip"/>); none is, before the escape is reckoned.</summary>
    private static bool Homeward(bool[] homeward, End end) => end.Exit.Id < homeward.Length && homeward[end.Exit.Id];

    /// <summary>
    /// Where the exits joined once <paramref name="members"/> are laid moved by <paramref name="moved"/> lead, as <see cref="Put"/>
    /// joins them and <see cref="Leads"/> gives them, without laying them: every end of the cluster, and of the Toilet laid
    /// with it, that meets one facing it, and the further blocks of their doorways.
    /// </summary>
    private Dictionary<int, int> JoinedWith(List<string> members, (int X, int Y) moved)
    {
        (int X, int Y)? toilet = ToiletMoved(members, moved);
        List<(string Scene, (int X, int Y) By)> laid = [.. members.Select(scene => (scene, moved))];
        if (toilet is { } toiletBy)
            laid.Add((World.Toilet, toiletBy));
        var places = new Dictionary<string, (int X, int Y)>(StringComparer.Ordinal);
        var cells = new Dictionary<(int X, int Y), string>();
        foreach ((string scene, (int X, int Y) by) in laid)
        {
            Room room = _world.Rooms[scene];
            places[scene] = (room.Cell.X + by.X, room.Cell.Y + by.Y);
            foreach ((int X, int Y) cell in CellsOf(scene, by))
                cells[cell] = scene;
        }

        (int X, int Y) AtWith(End end)
        {
            (int x, int y) = places.TryGetValue(end.Exit.Room, out (int X, int Y) place) ? place : _place[end.Exit.Room];
            return (x + end.Cell.X, y + end.Cell.Y);
        }

        (int X, int Y) OutwardWith(End end)
        {
            (int x, int y) = AtWith(end);
            (int dx, int dy) = World.WayOut(end.Exit.Travel);
            return (x + dx, y + dy);
        }

        // Where the exits joined anew lead, and the further blocks of their doorways with them, as Leads gives them.
        var joined = new Dictionary<int, int>();
        bool IsJoined(int exit) => _joined[exit] >= 0 || joined.ContainsKey(exit);
        foreach ((string scene, _) in laid)
        {
            foreach (End end in _world.Ends[scene])
            {
                if (IsJoined(end.Exit.Id))
                    continue;
                (int X, int Y) beyond = OutwardWith(end);
                if (!cells.TryGetValue(beyond, out string? otherRoom) && !_occupied.TryGetValue(beyond, out otherRoom))
                    continue;
                foreach (End other in _world.Ends[otherRoom])
                {
                    if (!IsJoined(other.Exit.Id) && end.MeetingKey == other.Key && AtWith(other) == beyond && OutwardWith(other) == AtWith(end))
                    {
                        joined[end.Exit.Id] = other.Exit.Id;
                        joined[other.Exit.Id] = end.Exit.Id;
                        break;
                    }
                }
            }
        }

        foreach ((int exit, int to) in joined.ToList())
        {
            if (_world.FollowersOf.TryGetValue(exit, out List<int>? followers))
            {
                foreach (int follower in followers)
                    joined[follower] = to;
            }
        }

        return joined;
    }

    /// <summary>Whether a cluster has an end of a rare kind, sand or an elevator's, brings the Toilet, or is a landmark.</summary>
    private bool IsRare(List<string> members) => _world.RareOf[members] || members.Contains(_toilet.Room);

    /// <summary>
    /// The area a cluster laid so is given: a landmark's own; else the area of the room it is laid beside, or failing that
    /// another already begun, the emptiest first; each held to its area's map and to Map Rando's most cells. An area is
    /// begun by its landmark alone. None when no area has room for it.
    /// </summary>
    private int AreaFor(List<string> members, (int X, int Y) moved, string beside)
    {
        List<(int X, int Y)> cells = [.. members.SelectMany(scene => CellsOf(scene, moved))];
        if (ToiletMoved(members, moved) is { } toilet)
            cells.AddRange(CellsOf(World.Toilet, toilet));
        List<int> landmarks = [.. members.Where(World.Landmarks.ContainsKey).Select(scene => AreaNumber(World.Landmarks[scene]))];
        List<int> choices;
        if (landmarks.Count > 0)
        {
            choices = landmarks;
        }
        else
        {
            // The begun area whose cells lie nearest it, the area beside it nearer by a share, so that each area lies
            // together, as Map Rando's generator holds each near its place; but none far the largest begun while another
            // has room, so that the areas grow as one another.
            double x = cells.Average(cell => cell.X), y = cells.Average(cell => cell.Y);
            double mean = _begun.Sum(area => _sizes[area]) / (double)_begun.Count;
            int besideArea = _area[beside];
            choices = [.. _begun.Select(area =>
            {
                double cx = _sums[area].X / (double)_sizes[area], cy = _sums[area].Y / (double)_sizes[area];
                double near = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) * (area == besideArea ? Beside : 1);
                return (Area: area, Distance: near + (_sizes[area] > Balance * mean ? 1000 : 0), Order: _rng.NextDouble());
            }).ToList().OrderBy(each => each.Distance).ThenBy(each => each.Order).Select(each => each.Area)];
        }

        int minX = cells.Min(cell => cell.X), maxX = cells.Max(cell => cell.X), minY = cells.Min(cell => cell.Y), maxY = cells.Max(cell => cell.Y);
        foreach (int area in choices)
        {
            (int X0, int Y0, int X1, int Y1) box = (minX, minY, maxX, maxY);
            if (_sizes[area] > 0)
            {
                (int X0, int Y0, int X1, int Y1) old = _boxes[area];
                box = (Math.Min(box.X0, old.X0), Math.Min(box.Y0, old.Y0), Math.Max(box.X1, old.X1), Math.Max(box.Y1, old.Y1));
            }

            if (box.X1 - box.X0 < Columns && box.Y1 - box.Y0 < Rows && _sizes[area] + cells.Count <= MostArea)
                return area;
        }

        return -1;
    }

    private static int AreaNumber(string area) => Array.IndexOf(World.Areas, area) is >= 0 and var number
        ? number
        : throw new InvalidOperationException($"{area} is none of the areas.");

    private void Shuffle<T>(List<T> list)
    {
        for (int at = list.Count - 1; at > 0; at--)
        {
            int other = _rng.Next(at + 1);
            (list[at], list[other]) = (list[other], list[at]);
        }
    }
}
