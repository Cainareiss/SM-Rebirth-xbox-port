using Game.Randomizer;

namespace MapMaker;

/// <summary>
/// One map being laid, as Map Rando's generator lays its maps: every cluster of Zebes joined by an end to one already
/// laid, at random, each given an area as it is laid; and the map written as the pool holds it. One is made for each
/// worker and laid again for each attempt (<see cref="Begin"/>): what it lays with is kept and cleared, not made anew; all
/// that is fixed of a cluster is read from the world's <see cref="Cluster"/>; rooms are read by their numbers and the map's
/// cells from one grid, directly, never by a key hashed.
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

    /// <summary>
    /// The cells the grid holds each way, from <see cref="Least"/>: every cell a map lays, which lies within
    /// <see cref="Grid"/> of the Landing Site, and every cell a cluster tried beside it is looked at in, with room to spare.
    /// A cell beyond it holds nothing.
    /// </summary>
    private const int Span = 512, Least = -192;

    /// <summary>What a cell of the grid holds that is no room's: nothing, or set aside for the Toilet's crossing.</summary>
    private const int Empty = -1, SetAside = -2;

    /// <summary>The options of a step, the rare first, then those that bring the most ends while few are open, then at random.</summary>
    private static readonly Comparison<(int Rare, int Brings, double Order, Cluster Cluster)> ByOption =
        (one, other) => (one.Rare, one.Brings, one.Order).CompareTo((other.Rare, other.Brings, other.Order));

    /// <summary>The areas a cluster may take, nearest first, then at random, then in the order of those begun, as a stable sort orders them.</summary>
    private static readonly Comparison<(int Area, double Distance, double Order, int At)> ByNearness =
        (one, other) => (one.Distance, one.Order, one.At).CompareTo((other.Distance, other.Order, other.At));

    private readonly World _world;
    private Random _rng = new(0);

    /// <summary>The room the Toilet crosses, by its number, and the Toilet's cell from that room's: it is laid with that room's cluster.</summary>
    private (int Room, (int X, int Y) Cell) _toilet;
    private Cluster _toiletCluster;

    /// <summary>Where each room is laid, by its number, whether it is, and the rooms laid in the order they were.</summary>
    private readonly (int X, int Y)[] _at;
    private readonly bool[] _isLaid;
    private readonly List<int> _laidOrder = [];

    /// <summary>
    /// The map's cells, column by column from <see cref="Least"/>: the number of the room laid in each, or
    /// <see cref="Empty"/> or <see cref="SetAside"/>; and every cell set, in the order it was, to clear them again.
    /// </summary>
    private readonly int[] _cells = new int[Span * Span];
    private readonly List<int> _set = [];

    private readonly int[] _joined;
    // Each area by its number in World.Areas: the area of every room laid, by the room's number; each area's cells, the
    // sums of their columns and rows, and the box about them; and the areas begun, in the order they were.
    private readonly int[] _areaOf;
    private readonly int[] _sizes = new int[World.Areas.Length];
    private readonly (long X, long Y)[] _sums = new (long, long)[World.Areas.Length];
    private readonly (int X0, int Y0, int X1, int Y1)[] _boxes = new (int, int, int, int)[World.Areas.Length];
    private readonly List<int> _begun = [];

    /// <summary>The least and most column and row of the cells laid, kept as rooms are laid; none before any is.</summary>
    private (int X0, int Y0, int X1, int Y1)? _extent;

    /// <summary>The walk of the map as laid, extended as clusters are laid and begun anew as the map is taken back.</summary>
    private Walk? _walked;

    /// <summary>
    /// Where every exit leads on the map as laid (<see cref="Leads"/>), worked out into the one array kept for it: whether
    /// it holds the map as laid, and how many times it has been worked out, so that a placement taken back knows whether
    /// what it held is still there.
    /// </summary>
    private readonly int[] _leads;
    private bool _leadsHeld;
    private int _leadsWorked;

    /// <summary>The ends of sand of the rooms laid, in the order they were laid: the open ones are those joined to none.</summary>
    private readonly List<End> _sandLaid = [];

    /// <summary>Whether each cluster, by its number, is still to be laid in this attempt.</summary>
    private readonly bool[] _unlaid;

    /// <summary>The clusters still to be laid, in the order they are tried.</summary>
    private readonly List<Cluster> _clusters = [];

    /// <summary>
    /// The checks of a cluster laid somewhere made on one step of the map, which does not change within it: whether it
    /// fits, shuts sand and strands sand (with the area it would take). Forgotten at each step.
    /// </summary>
    private readonly Dictionary<(int Cluster, int X, int Y), (bool Fits, bool Shuts)> _placed = [];
    private readonly Dictionary<(int Cluster, int X, int Y, int Area), bool> _strands = [];

    // What a step and its checks work in, kept from one to the next and cleared, never made anew.
    private readonly List<End> _every = [], _reached = [], _escaping = [], _sandOpen = [];
    private readonly bool[] _wanted;
    private readonly int[] _needed;
    private readonly List<End>[] _meeting;
    private readonly List<int> _meetingKeys = [];
    private readonly List<(int Rare, int Brings, double Order, Cluster Cluster)> _optionsOf = [];
    private readonly List<(End End, End Other)> _options = [];
    private readonly SortedSet<(bool Away, int Opens)> _firstKeys = [];
    private readonly List<(End End, End Other)> _first = new(CandidatesTried);
    private readonly List<(End End, Cluster Cluster, End Other)> _startOptions = [];
    private readonly List<(int Area, double Distance, double Order, int At)> _nearness = [];
    private readonly List<(int Count, State State)> _kept = [];
    private readonly Stack<State> _spare = new();
    private readonly Undo _undo = new();

    // Where a cluster would lie, for the exits it would join (JoinedWith): its rooms' places by number, and a grid of its
    // cells, each cleared after.
    private readonly (int X, int Y)[] _withAt;
    private readonly bool[] _withLaid;
    private readonly List<int> _withRooms = [];
    private readonly int[] _withCells = new int[Span * Span];
    private readonly List<int> _withSet = [];
    private readonly Dictionary<int, int> _withJoined = [];
    private readonly List<(int Exit, int To)> _withFollowed = [];

    /// <summary>What the escape's walks are worked out in.</summary>
    public EscapeScratch EscapeWork { get; } = new();

    public Layout(World world)
    {
        _world = world;
        int rooms = world.RoomList.Length;
        _at = new (int, int)[rooms];
        _isLaid = new bool[rooms];
        _areaOf = new int[rooms];
        _withAt = new (int, int)[rooms];
        _withLaid = new bool[rooms];
        Array.Fill(_cells, Empty);
        Array.Fill(_withCells, Empty);
        _joined = new int[world.Scenes.Exits.Count];
        _leads = new int[world.Scenes.Exits.Count];
        _unlaid = new bool[world.ClusterList.Length];
        _wanted = new bool[world.Keys];
        _needed = new int[world.Keys];
        _meeting = new List<End>[world.Keys];
        for (int key = 0; key < _meeting.Length; key++)
            _meeting[key] = [];
        _toiletCluster = world.LandingCluster;
    }

    /// <summary>
    /// A map kept, to be taken up again: the rooms laid in order with their places and areas, the cells set with what
    /// they hold, and the rest of the map as laid then, with the clusters still to be laid. Kept and filled again, not
    /// made anew.
    /// </summary>
    private sealed class State
    {
        public readonly List<(int Room, (int X, int Y) At, int Area)> Laid = [];
        public readonly List<(int Cell, int Holds)> Set = [];
        public int[] Joined = [];
        public readonly int[] Sizes = new int[World.Areas.Length];
        public readonly (long X, long Y)[] Sums = new (long, long)[World.Areas.Length];
        public readonly (int X0, int Y0, int X1, int Y1)[] Boxes = new (int, int, int, int)[World.Areas.Length];
        public readonly List<int> Begun = [];
        public (int X0, int Y0, int X1, int Y1)? Extent;
        public readonly List<Cluster> Clusters = [];
    }

    /// <summary>Why the last <see cref="Grow"/> failed: the start beside the ship, a way through sand left that nothing can meet, or no cluster laid after every take-up.</summary>
    public string Failure { get; private set; } = "";

    /// <summary>Begins a map anew, its choices drawn from <paramref name="rng"/>: nothing laid, and the Toilet's crossing drawn.</summary>
    public void Begin(Random rng)
    {
        _rng = rng;
        ClearLaid();
        Array.Fill(_joined, -1);
        Array.Clear(_sizes);
        Array.Clear(_sums);
        Array.Clear(_boxes);
        _begun.Clear();
        _extent = null;
        _walked = null;
        _leadsHeld = false;
        _sandLaid.Clear();
        foreach ((int _, State state) in _kept)
            _spare.Push(state);
        _kept.Clear();
        Failure = "";
        _toilet = _world.ToiletCrossingRooms[rng.Next(_world.ToiletCrossingRooms.Length)];
        _toiletCluster = _world.ClusterOfRoom[_toilet.Room];
    }

    /// <summary>Takes every room laid off the map, and every cell set, clearing only those.</summary>
    private void ClearLaid()
    {
        foreach (int room in _laidOrder)
            _isLaid[room] = false;
        _laidOrder.Clear();
        foreach (int cell in _set)
            _cells[cell] = Empty;
        _set.Clear();
    }

    /// <summary>The grid's index of a cell, or -1 for a cell beyond it, which holds nothing.</summary>
    private static int CellIndex(int x, int y)
    {
        int column = x - Least, row = y - Least;
        return (uint)column < Span && (uint)row < Span ? column * Span + row : -1;
    }

    /// <summary>What a cell holds: a room's number, <see cref="Empty"/> or <see cref="SetAside"/>.</summary>
    private int Holds((int X, int Y) cell) => CellIndex(cell.X, cell.Y) is >= 0 and var at ? _cells[at] : Empty;

    /// <summary>Whether a cell is taken by a room laid or set aside for the Toilet.</summary>
    private bool Taken((int X, int Y) cell) => Holds(cell) != Empty;

    /// <summary>
    /// Lays every cluster of Zebes on the map, each joined by an end to one already laid, at random: but a cluster with an
    /// end of a rare kind (sand, an elevator), the Toilet or a landmark first, whenever it can be laid, so that it is laid
    /// while an end it meets is open. Each cluster is given an area as it is laid, as Map Rando's generator gives one
    /// (<see cref="AreaFor"/>). The map grows from the Landing Site, a cluster laid beside it first by which a player holding
    /// nothing reaches an item and comes back (<see cref="LayStart"/>). Whether every one is laid.
    /// </summary>
    public bool Grow()
    {
        List<Cluster> clusters = _clusters;
        clusters.Clear();
        clusters.AddRange(_world.Laid);
        Array.Clear(_unlaid);
        foreach (Cluster cluster in clusters)
            _unlaid[cluster.Id] = true;
        Shuffle(clusters);
        Cluster first = _world.LandingCluster;
        Laid(clusters, first);
        Put(first, (0, 0), Array.IndexOf(World.Areas, World.Landmarks[World.LandingSite]), null);
        if (!LayStart(clusters))
        {
            Failure = "start";
            return false;
        }

        int takenUp = 0;
        while (clusters.Count > 0)
        {
            if (clusters.Count % KeepEvery == 0 && (_kept.Count == 0 || _kept[^1].Count != clusters.Count))
                _kept.Add((clusters.Count, Save(clusters)));
            List<End> every = OpenEnds(_every, reachedOnly: false);
            // The open ends a cluster still to be laid could meet, and so the ends that keep the map open.
            bool[] wanted = _wanted;
            Array.Clear(wanted);
            foreach (Cluster cluster in clusters)
            {
                foreach (int key in cluster.Keys)
                    wanted[key] = true;
            }

            int usable = 0;
            foreach (End end in every)
            {
                if (wanted[end.MeetingKey])
                    usable++;
            }

            // Mother Brain's room is come to by its right door, as the player comes to her; until her escape reaches the
            // ship, a cluster is laid first at an open end her escape comes to that makes it reach the ship, her room's
            // left door first, as Map Rando's maps give the escape its way, while the rest of the map grows first at the
            // ends the escape comes to the ship from, so that the two meet.
            bool[] homeward = [];
            bool placed = false;
            _placed.Clear();
            _strands.Clear();
            bool motherBrain = _isLaid[_world.MotherBrainRoom];
            bool[]? came = motherBrain ? _world.Escape.EndsReached(Leads(), EscapeWork) : null;
            if (came is not null && !came[_world.Escape.Ship])
            {
                int[] leads = Leads();
                homeward = _world.Escape.ToShip(leads, EscapeWork);
                _escaping.Clear();
                foreach (End end in every)
                {
                    if (came[end.Exit.Id] && end.Exit.Id == _world.EscapeDoorExit)
                        _escaping.Add(end);
                }

                foreach (End end in every)
                {
                    if (came[end.Exit.Id] && end.Exit.Id != _world.EscapeDoorExit)
                        _escaping.Add(end);
                }

                placed = LayOne(clusters, _escaping, usable, wanted, homeward, homing: true);
            }
            else if (!motherBrain)
            {
                homeward = _world.Escape.ToShip(Leads(), EscapeWork);
            }

            // A way through sand left open is met first: Map Rando's maps join every one (#4949). A map with one that no
            // cluster still to be laid can meet never joins it: it is taken up again at once, not tried cluster by cluster.
            _sandOpen.Clear();
            foreach (End end in every)
            {
                if (end.Role != Role.Door)
                    _sandOpen.Add(end);
            }

            bool stranded = Stranded(null);
            if (!stranded && !placed && _sandOpen.Count > 0)
                placed = LayOne(clusters, _sandOpen, usable, wanted, homeward);
            if (!stranded)
                placed = placed || LayOne(clusters, OpenEnds(_reached, reachedOnly: true), usable, wanted, homeward) || LayOne(clusters, every, usable, wanted, homeward);
            if (!placed)
            {
                // Taken up again where it was last kept, a kept place given up once it has failed twice.
                if (takenUp >= TakenUp || _kept.Count == 0)
                {
                    Failure = stranded ? "stranded sand" : "stuck";
                    return false;
                }

                takenUp++;
                if (takenUp % 2 == 0 && _kept.Count > 1)
                {
                    _spare.Push(_kept[^1].State);
                    _kept.RemoveAt(_kept.Count - 1);
                }

                Restore(_kept[^1].State, clusters);
            }
        }

        return true;
    }

    /// <summary>Takes <paramref name="cluster"/> out of those still to be laid.</summary>
    private void Laid(List<Cluster> clusters, Cluster cluster)
    {
        clusters.Remove(cluster);
        _unlaid[cluster.Id] = false;
    }

    /// <summary>
    /// Whether laying <paramref name="cluster"/> moved by <paramref name="moved"/> would leave a way through sand open that
    /// no cluster still to be laid can then meet: each open end of sand, the cluster's own among them, must have a cluster
    /// of the rest that fits where it meets it, or the map can never join it (#4949). Laid and taken back, to look.
    /// </summary>
    private bool StrandsSand(Cluster cluster, (int X, int Y) moved, int area)
    {
        if (cluster.Sand.Length == 0 && !AnyOpenSand())
            return false;
        // The map laid and taken back is the map before: its walk is kept, not worked out anew.
        Walk? walked = _walked;
        Put(cluster, moved, area, _undo);
        bool stranded = Stranded(cluster);
        TakeBack(_undo);
        _walked = walked;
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
    /// Whether the map as laid has a way through sand open that the clusters still to be laid, less
    /// <paramref name="laid"/>, can never meet: more open ends of one kind than the ends left that meet them (two ends
    /// already laid are never joined to each other), or one end that no cluster left fits at, shutting no sand and with an
    /// area to take it (#4949). Fitting and shutting only grow harder as the map grows, and so does an area's room once
    /// every area is begun.
    /// </summary>
    private bool Stranded(Cluster? laid)
    {
        if (!AnyOpenSand())
            return false;
        bool Unlaid(Cluster cluster) => _unlaid[cluster.Id] && cluster != laid;
        Array.Clear(_needed);
        foreach (End end in _sandLaid)
        {
            if (_joined[end.Exit.Id] >= 0)
                continue;
            int wanted = ++_needed[end.MeetingKey];
            int left = 0;
            foreach (SandEnd partner in _world.SandByKey[end.MeetingKey])
            {
                if (Unlaid(partner.Cluster))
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
            foreach (SandEnd partner in _world.SandByKey[end.MeetingKey])
            {
                if (!Unlaid(partner.Cluster))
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
    /// The box about <paramref name="cluster"/>'s cells moved by <paramref name="moved"/>, with the Toilet's own where it
    /// is laid with it, how many cells they are, and the sums of their columns and rows.
    /// </summary>
    private ((int X0, int Y0, int X1, int Y1) Box, int Count, (long X, long Y) Sum) CellsMoved(Cluster cluster, (int X, int Y) moved)
    {
        (int X0, int Y0, int X1, int Y1) box = (cluster.Box.X0 + moved.X, cluster.Box.Y0 + moved.Y, cluster.Box.X1 + moved.X, cluster.Box.Y1 + moved.Y);
        int count = cluster.CellList.Length;
        (long X, long Y) sum = (cluster.Sum.X + (long)moved.X * count, cluster.Sum.Y + (long)moved.Y * count);
        if (ToiletMoved(cluster, moved) is { } toilet)
        {
            Room room = _world.RoomList[_world.ToiletRoom];
            foreach ((int x, int y) in room.Shape)
            {
                (int X, int Y) cell = (room.Cell.X + toilet.X + x, room.Cell.Y + toilet.Y + y);
                box = (Math.Min(box.X0, cell.X), Math.Min(box.Y0, cell.Y), Math.Max(box.X1, cell.X), Math.Max(box.Y1, cell.Y));
                sum = (sum.X + cell.X, sum.Y + cell.Y);
                count++;
            }
        }

        return (box, count, sum);
    }

    /// <summary>Whether an area holding <paramref name="area"/>'s cells as laid could take cells of <paramref name="box"/> and <paramref name="count"/>.</summary>
    private bool AreaHolds(int area, (int X0, int Y0, int X1, int Y1) box, int count)
    {
        if (_sizes[area] > 0)
        {
            (int X0, int Y0, int X1, int Y1) old = _boxes[area];
            box = (Math.Min(box.X0, old.X0), Math.Min(box.Y0, old.Y0), Math.Max(box.X1, old.X1), Math.Max(box.Y1, old.Y1));
        }

        return box.X1 - box.X0 < Columns && box.Y1 - box.Y0 < Rows && _sizes[area] + count <= MostArea;
    }

    /// <summary>
    /// Whether some area could take <paramref name="cluster"/> moved by <paramref name="moved"/>, as <see cref="AreaFor"/>
    /// judges an area's room, drawing nothing: its landmark's area, or while an area is not yet begun any, or a begun one
    /// whose box and cells stay within Map Rando's.
    /// </summary>
    private bool AreaCouldTake(Cluster cluster, (int X, int Y) moved)
    {
        if (cluster.Landmarks.Length == 0 && _begun.Count < World.Areas.Length)
            return true;
        ((int X0, int Y0, int X1, int Y1) box, int count, _) = CellsMoved(cluster, moved);
        if (cluster.Landmarks.Length > 0)
        {
            foreach (int area in cluster.Landmarks)
            {
                if (AreaHolds(area, box, count))
                    return true;
            }

            return false;
        }

        foreach (int area in _begun)
        {
            if (AreaHolds(area, box, count))
                return true;
        }

        return false;
    }

    /// <summary>Whether every way through sand is joined, as on every map Map Rando patches (<see cref="ShutsSand"/>, #4949).</summary>
    public bool JoinsEverySand() => !AnyOpenSand();

    /// <summary>Whether <paramref name="cell"/> is one of the Toilet's own, laid moved by <paramref name="toilet"/>.</summary>
    private bool ToiletCovers((int X, int Y) toilet, (int X, int Y) cell)
    {
        Room room = _world.RoomList[_world.ToiletRoom];
        return _world.ShapeOf[_world.ToiletRoom].Contains((cell.X - room.Cell.X - toilet.X, cell.Y - room.Cell.Y - toilet.Y));
    }

    /// <summary>
    /// Whether laying <paramref name="cluster"/> moved by <paramref name="moved"/> would shut a way through sand: an end of
    /// sand of its own whose cell beyond is taken, by the map or by the cluster, by a room that does not meet it there, or an
    /// open end of sand of the map whose cell beyond the cluster takes without meeting it. Map Rando walls up a door its map
    /// joins to none (get_walls, randomize.rs), but has no wall for a door of sand (patch.rs: a wall down or up is chosen by
    /// the door's offset, which no sand door has), so every map it patches joins every way through sand: one shut here
    /// trapped Samus in its pit (#4949).
    /// </summary>
    private bool ShutsSand(Cluster cluster, (int X, int Y) moved)
    {
        SandEnd[] sand = cluster.Sand;
        if (sand.Length == 0 && !AnyOpenSand())
            return false;
        (int X, int Y)? toilet = ToiletMoved(cluster, moved);
        bool Covers((int X, int Y) cell) =>
            cluster.Covers(cell.X - moved.X, cell.Y - moved.Y) || (toilet is { } by && ToiletCovers(by, cell));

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

        // Whether an open end of the room laid at a cell meets one at a cell facing it.
        bool MapMeets(int room, int key, (int X, int Y) at, (int X, int Y) beyond)
        {
            foreach (End other in _world.EndsOf[room])
            {
                if (_joined[other.Exit.Id] < 0 && other.Key == key && At(other) == beyond && Outward(other) == at)
                    return true;
            }

            return false;
        }

        foreach (SandEnd own in sand)
        {
            (int X, int Y) at = (own.At.X + moved.X, own.At.Y + moved.Y);
            (int X, int Y) beyond = (at.X + own.Out.X, at.Y + own.Out.Y);
            int holds = Holds(beyond);
            if (!(Covers(beyond) || holds != Empty))
                continue;
            if (ClusterMeets(own.End.MeetingKey, at, beyond))
                continue;
            if (holds >= 0 && MapMeets(holds, own.End.MeetingKey, at, beyond))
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
    private bool LayStart(List<Cluster> clusters)
    {
        // A cluster with an end beyond the one it is joined by, so that the Landing Site is not shut in behind it.
        List<(End End, Cluster Cluster, End Other)> options = _startOptions;
        options.Clear();
        foreach (End end in OpenEnds(_every, reachedOnly: false))
        {
            foreach (Cluster cluster in clusters)
            {
                if (cluster.Ends.Length <= 1)
                    continue;
                foreach (End other in cluster.Ends)
                {
                    if (end.MeetingKey == other.Key)
                        options.Add((end, cluster, other));
                }
            }
        }

        Shuffle(options);
        for (int tried = 0; tried < options.Count && tried < StartTried; tried++)
        {
            (End end, Cluster cluster, End other) = options[tried];
            (int X, int Y) moved = MovedTo(end, other);
            if (!Fits(cluster, moved) || ShutsSand(cluster, moved))
                continue;
            int area = AreaFor(cluster, moved, end.Room);
            if (area < 0)
                continue;
            Walk? walked = _walked;
            Put(cluster, moved, area, _undo);
            if (_world.Logic.ReachesAnItemAndBack(Leads()))
            {
                Laid(clusters, cluster);
                return true;
            }

            TakeBack(_undo);
            _walked = walked;
        }

        return false;
    }

    /// <summary>How far a cluster is moved so that its end <paramref name="other"/>'s cell lies beyond the open end <paramref name="end"/>'s.</summary>
    private (int X, int Y) MovedTo(End end, End other)
    {
        (int X, int Y) beyond = Outward(end);
        Room room = _world.RoomList[other.Room];
        return (beyond.X - room.Cell.X - other.Cell.X, beyond.Y - room.Cell.Y - other.Cell.Y);
    }

    /// <summary>Whether every area is begun and holds Map Rando's fewest cells.</summary>
    public bool AreasLargeEnough()
    {
        foreach (int size in _sizes)
        {
            if (size < LeastArea)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Where every exit leads on the map as laid, -1 for nowhere: those not joined anew, those joined, and those that follow
    /// a door. The one array kept for it, worked out again only once the map has changed.
    /// </summary>
    public int[] Leads()
    {
        if (_leadsHeld)
            return _leads;
        Array.Copy(_world.Fixed, _leads, _leads.Length);
        for (int exit = 0; exit < _leads.Length; exit++)
        {
            if (_joined[exit] >= 0)
                _leads[exit] = _joined[exit];
        }

        foreach ((int exit, int main) in _world.Follows)
        {
            if (_leads[main] >= 0)
                _leads[exit] = _leads[main];
        }

        _leadsHeld = true;
        _leadsWorked++;
        return _leads;
    }

    /// <summary>The map as the pool holds it: where every room lies, each area moved onto its own map, and where every exit leads.</summary>
    public PoolMap Written()
    {
        var places = new SortedDictionary<string, string>(StringComparer.Ordinal);
        for (int number = 0; number < World.Areas.Length; number++)
        {
            string area = World.Areas[number];
            (int minX, int minY, int maxX, int maxY) = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
            foreach (int room in _laidOrder)
            {
                if (_areaOf[room] != number)
                    continue;
                foreach ((int x, int y) in _world.RoomList[room].Shape)
                {
                    (int X, int Y) cell = (_at[room].X + x, _at[room].Y + y);
                    (minX, minY, maxX, maxY) = (Math.Min(minX, cell.X), Math.Min(minY, cell.Y), Math.Max(maxX, cell.X), Math.Max(maxY, cell.Y));
                }
            }

            (int X, int Y) shift = (FirstColumn + Scenes.FloorDiv(Columns - (maxX - minX + 1), 2) - minX, FirstRow + Scenes.FloorDiv(Rows - (maxY - minY + 1), 2) - minY);
            foreach (int room in _laidOrder)
            {
                if (_areaOf[room] == number)
                    places[PoolMap.NameOf(_world.RoomList[room].Scene)] = $"{area}|{_at[room].X + shift.X}|{_at[room].Y + shift.Y}";
            }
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

    /// <summary>How far the Toilet is moved, laid with <paramref name="cluster"/> moved so far, if it crosses a room of it.</summary>
    private (int X, int Y)? ToiletMoved(Cluster cluster, (int X, int Y) moved)
    {
        if (cluster != _toiletCluster)
            return null;
        (int crossed, (int dx, int dy)) = _toilet;
        Room room = _world.RoomList[crossed], toilet = _world.RoomList[_world.ToiletRoom];
        return (room.Cell.X + moved.X + dx - toilet.Cell.X, room.Cell.Y + moved.Y + dy - toilet.Cell.Y);
    }

    private (int X, int Y) At(End end)
    {
        (int x, int y) = _at[end.Room];
        return (x + end.Cell.X, y + end.Cell.Y);
    }

    private (int X, int Y) Outward(End end)
    {
        (int x, int y) = At(end);
        (int dx, int dy) = World.WayOut(end.Exit.Travel);
        return (x + dx, y + dy);
    }

    /// <summary>
    /// Fills <paramref name="into"/> with the ends of the rooms laid that are joined to none, with nothing beyond them; with
    /// <paramref name="reachedOnly"/>, those alone a player holding everything reaches in the map as it is laid so far,
    /// where a cluster is laid first, so that the player comes to it.
    /// </summary>
    private List<End> OpenEnds(List<End> into, bool reachedOnly)
    {
        into.Clear();
        bool[]? reached = null;
        int[] nodeOf = _world.Logic.NodeOfExit;
        if (reachedOnly)
        {
            _walked ??= new Walk(_world.Logic, bare: false, _world.Logic.Start);
            _walked.Extend(Leads());
            reached = _walked.Nodes;
        }

        foreach (int room in _laidOrder)
        {
            foreach (End end in _world.EndsOf[room])
            {
                if (_joined[end.Exit.Id] >= 0 || Taken(Outward(end)))
                    continue;
                if (reached is not null && !(nodeOf[end.Exit.Id] >= 0 && reached[nodeOf[end.Exit.Id]]))
                    continue;
                into.Add(end);
            }
        }

        return into;
    }

    private bool Fits(Cluster cluster, (int X, int Y) moved)
    {
        (int X, int Y)? toilet = ToiletMoved(cluster, moved);
        (int X0, int Y0, int X1, int Y1) bounds = _extent ?? (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        foreach ((int x, int y) in cluster.CellList)
        {
            (int X, int Y) cell = (x + moved.X, y + moved.Y);
            if (Taken(cell))
                return false;
            bounds = (Math.Min(bounds.X0, cell.X), Math.Min(bounds.Y0, cell.Y), Math.Max(bounds.X1, cell.X), Math.Max(bounds.Y1, cell.Y));
        }

        if (toilet is { } by)
        {
            // The Toilet comes with the room it crosses: its cells between its own the crossed room's or free and none
            // another of the cluster's, so that it crosses that room alone; its own cells free, and clear of the
            // cluster's too: the room it crosses may move with another (the Pants Room with the East Pants Room), which
            // make_maps.py let it lie over, giving a map the game cannot draw (#4939).
            Room room = _world.RoomList[_world.ToiletRoom], crossed = _world.RoomList[_toilet.Room];
            HashSet<(int X, int Y)> crossedShape = _world.ShapeOf[_toilet.Room];
            foreach (int y in _world.ToiletGaps)
            {
                (int X, int Y) gap = (room.Cell.X + by.X, room.Cell.Y + by.Y + y);
                if (Taken(gap))
                    return false;
                bool clusters = cluster.Covers(gap.X - moved.X, gap.Y - moved.Y);
                bool crossedHere = crossedShape.Contains((gap.X - crossed.Cell.X - moved.X, gap.Y - crossed.Cell.Y - moved.Y));
                if (clusters && !crossedHere)
                    return false;
            }

            foreach ((int x, int y) in room.Shape)
            {
                (int X, int Y) cell = (room.Cell.X + by.X + x, room.Cell.Y + by.Y + y);
                if (cluster.Covers(cell.X - moved.X, cell.Y - moved.Y) || Taken(cell))
                    return false;
                bounds = (Math.Min(bounds.X0, cell.X), Math.Min(bounds.Y0, cell.Y), Math.Max(bounds.X1, cell.X), Math.Max(bounds.Y1, cell.Y));
            }
        }

        return bounds.X1 - bounds.X0 < Grid && bounds.Y1 - bounds.Y0 < Grid;
    }

    /// <summary>
    /// What one <see cref="Put"/> did, to be undone (<see cref="TakeBack"/>): how many rooms were laid and cells set
    /// before it, the exits it joined, and the extent, area, ends of sand laid and leads as they were. One is kept and
    /// filled again for every placement looked at.
    /// </summary>
    private sealed class Undo
    {
        public readonly List<int> Joined = [];
        public (int X0, int Y0, int X1, int Y1)? Extent;
        public int Laid, Set, Area, Size, Begun, SandLaid, LeadsWorked;
        public (long X, long Y) Sum;
        public (int X0, int Y0, int X1, int Y1) Box;
        public bool LeadsHeld;
    }

    /// <summary>Takes back what <paramref name="undo"/>'s <see cref="Put"/> did: the rooms it laid and the cells it set, the latest first.</summary>
    private void TakeBack(Undo undo)
    {
        for (int at = _laidOrder.Count - 1; at >= undo.Laid; at--)
            _isLaid[_laidOrder[at]] = false;
        _laidOrder.RemoveRange(undo.Laid, _laidOrder.Count - undo.Laid);
        for (int at = _set.Count - 1; at >= undo.Set; at--)
            _cells[_set[at]] = Empty;
        _set.RemoveRange(undo.Set, _set.Count - undo.Set);
        foreach (int exit in undo.Joined)
            _joined[exit] = -1;
        _extent = undo.Extent;
        (_sizes[undo.Area], _sums[undo.Area], _boxes[undo.Area]) = (undo.Size, undo.Sum, undo.Box);
        _begun.RemoveRange(undo.Begun, _begun.Count - undo.Begun);
        _sandLaid.RemoveRange(undo.SandLaid, _sandLaid.Count - undo.SandLaid);
        // The leads held before are held again only if they were not worked out anew meanwhile.
        _leadsHeld = undo.LeadsHeld && _leadsWorked == undo.LeadsWorked;
    }

    /// <summary>Lays <paramref name="cluster"/> moved by <paramref name="moved"/> in <paramref name="area"/>, and what meets; noting in <paramref name="undo"/>, if given, what it does.</summary>
    private void Put(Cluster cluster, (int X, int Y) moved, int area, Undo? undo)
    {
        if (undo is not null)
        {
            undo.Joined.Clear();
            (undo.Laid, undo.Set, undo.Extent, undo.Area, undo.Size, undo.Sum, undo.Box) =
                (_laidOrder.Count, _set.Count, _extent, area, _sizes[area], _sums[area], _boxes[area]);
            (undo.Begun, undo.SandLaid, undo.LeadsHeld, undo.LeadsWorked) = (_begun.Count, _sandLaid.Count, _leadsHeld, _leadsWorked);
        }

        _leadsHeld = false;
        (int X, int Y)? toilet = ToiletMoved(cluster, moved);
        foreach (int room in cluster.Rooms)
            PutRoom(room, moved, area);
        if (toilet is { } toiletBy)
            PutRoom(_world.ToiletRoom, toiletBy, area);

        if (toilet is { } gapsBy)
        {
            Room room = _world.RoomList[_world.ToiletRoom];
            foreach (int y in _world.ToiletGaps)
            {
                int at = CellIndex(room.Cell.X + gapsBy.X, room.Cell.Y + gapsBy.Y + y);
                if (_cells[at] == Empty)
                {
                    _cells[at] = SetAside;
                    _set.Add(at);
                }
            }
        }

        // Every end of the cluster that meets one facing it, of its kind, is joined to it.
        foreach (int room in cluster.Rooms)
            JoinRoom(room, undo);
        if (toilet is not null)
            JoinRoom(_world.ToiletRoom, undo);
    }

    private void PutRoom(int room, (int X, int Y) by, int area)
    {
        Room laid = _world.RoomList[room];
        _at[room] = (laid.Cell.X + by.X, laid.Cell.Y + by.Y);
        _isLaid[room] = true;
        _laidOrder.Add(room);
        _areaOf[room] = area;
        foreach (End end in _world.EndsOf[room])
        {
            if (end.Role != Role.Door)
                _sandLaid.Add(end);
        }

        foreach ((int x, int y) in laid.Shape)
        {
            (int X, int Y) cell = (laid.Cell.X + by.X + x, laid.Cell.Y + by.Y + y);
            int at = CellIndex(cell.X, cell.Y);
            _cells[at] = room;
            _set.Add(at);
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

    private void JoinRoom(int room, Undo? undo)
    {
        foreach (End end in _world.EndsOf[room])
        {
            if (_joined[end.Exit.Id] >= 0)
                continue;
            (int X, int Y) beyond = Outward(end);
            int otherRoom = Holds(beyond);
            if (otherRoom < 0)
                continue;
            foreach (End other in _world.EndsOf[otherRoom])
            {
                if (_joined[other.Exit.Id] < 0 && end.MeetingKey == other.Key && At(other) == beyond && Outward(other) == At(end))
                {
                    _joined[end.Exit.Id] = other.Exit.Id;
                    _joined[other.Exit.Id] = end.Exit.Id;
                    undo?.Joined.Add(end.Exit.Id);
                    undo?.Joined.Add(other.Exit.Id);
                    break;
                }
            }
        }
    }

    /// <summary>Keeps the map as laid and <paramref name="clusters"/>, in a kept place made once and filled again.</summary>
    private State Save(List<Cluster> clusters)
    {
        State state = _spare.Count > 0 ? _spare.Pop() : new State();
        state.Laid.Clear();
        foreach (int room in _laidOrder)
            state.Laid.Add((room, _at[room], _areaOf[room]));
        state.Set.Clear();
        foreach (int cell in _set)
            state.Set.Add((cell, _cells[cell]));
        if (state.Joined.Length != _joined.Length)
            state.Joined = new int[_joined.Length];
        Array.Copy(_joined, state.Joined, _joined.Length);
        Array.Copy(_sizes, state.Sizes, _sizes.Length);
        Array.Copy(_sums, state.Sums, _sums.Length);
        Array.Copy(_boxes, state.Boxes, _boxes.Length);
        state.Begun.Clear();
        state.Begun.AddRange(_begun);
        state.Extent = _extent;
        state.Clusters.Clear();
        state.Clusters.AddRange(clusters);
        return state;
    }

    /// <summary>Takes the map back to <paramref name="state"/>, and <paramref name="clusters"/> to those still to be laid then.</summary>
    private void Restore(State state, List<Cluster> clusters)
    {
        ClearLaid();
        _sandLaid.Clear();
        foreach ((int room, (int X, int Y) at, int area) in state.Laid)
        {
            (_at[room], _areaOf[room], _isLaid[room]) = (at, area, true);
            _laidOrder.Add(room);
            foreach (End end in _world.EndsOf[room])
            {
                if (end.Role != Role.Door)
                    _sandLaid.Add(end);
            }
        }

        foreach ((int cell, int holds) in state.Set)
        {
            _cells[cell] = holds;
            _set.Add(cell);
        }

        Array.Copy(state.Joined, _joined, _joined.Length);
        Array.Copy(state.Sizes, _sizes, _sizes.Length);
        Array.Copy(state.Sums, _sums, _sums.Length);
        Array.Copy(state.Boxes, _boxes, _boxes.Length);
        _begun.Clear();
        _begun.AddRange(state.Begun);
        _extent = state.Extent;
        // The map taken back reaches less: it is walked anew.
        _walked = null;
        _leadsHeld = false;
        // A cluster's rooms never change, only which clusters are still to be laid.
        clusters.Clear();
        clusters.AddRange(state.Clusters);
        Array.Clear(_unlaid);
        foreach (Cluster cluster in clusters)
            _unlaid[cluster.Id] = true;
    }

    /// <summary>
    /// Lays one of <paramref name="clusters"/> at one of the open <paramref name="ends"/>, the rare first, keeping the map
    /// open, at an end the escape comes to the ship from (<paramref name="homeward"/>) first; with <paramref name="homing"/>,
    /// only one by which the escape then reaches the ship, of the first tried. Whether one is laid.
    /// </summary>
    private bool LayOne(List<Cluster> clusters, List<End> ends, int usable, bool[] wanted, bool[] homeward, bool homing = false)
    {
        int tried = 0;
        int usableHere = 0;
        // The open ends each kind of end meets, by its key.
        foreach (int key in _meetingKeys)
            _meeting[key].Clear();
        _meetingKeys.Clear();
        foreach (End end in ends)
        {
            if (wanted[end.MeetingKey])
                usableHere++;
            List<End> met = _meeting[end.MeetingKey];
            if (met.Count == 0)
                _meetingKeys.Add(end.MeetingKey);
            met.Add(end);
        }

        List<(int Rare, int Brings, double Order, Cluster Cluster)> optionsOf = _optionsOf;
        optionsOf.Clear();
        foreach (Cluster cluster in clusters)
        {
            // A cluster laid takes one open end and brings its own others: the map is kept open enough for the rest.
            int brings = -1;
            bool meets = false;
            foreach (int key in cluster.Keys)
            {
                if (wanted[key])
                    brings++;
                meets |= _meeting[key].Count > 0;
            }

            if (usable - 1 + brings < Math.Min(Frontier, clusters.Count - 1))
                continue;
            // While the player comes to few open ends, a cluster that brings more is laid first; one with no end meeting
            // an open end is no option.
            if (meets)
                optionsOf.Add((IsRare(cluster) ? 0 : 1, usableHere < Thin ? -brings : 0, _rng.NextDouble(), cluster));
        }

        optionsOf.Sort(ByOption);
        foreach ((_, _, _, Cluster cluster) in optionsOf)
        {
            List<(End End, End Other)> shuffled = _options;
            shuffled.Clear();
            foreach (End other in cluster.Ends)
            {
                foreach (End end in _meeting[other.Key])
                    shuffled.Add((end, other));
            }

            // Mother Brain's room by the door the player comes to her by; at an end the escape comes home from first; then
            // entered by an end that opens the most of it.
            Shuffle(shuffled);
            foreach ((End end, End other) in FirstTried(shuffled, cluster.HoldsMotherBrain, homeward))
            {
                // The cluster is moved so that its end's cell lies beyond the open end's.
                (int X, int Y) moved = MovedTo(end, other);
                if (!_placed.TryGetValue((cluster.Id, moved.X, moved.Y), out (bool Fits, bool Shuts) placing))
                {
                    bool fits = Fits(cluster, moved);
                    _placed[(cluster.Id, moved.X, moved.Y)] = placing = (fits, fits && ShutsSand(cluster, moved));
                }

                if (!placing.Fits || placing.Shuts)
                    continue;
                int area = AreaFor(cluster, moved, end.Room);
                if (area < 0)
                    continue;
                if (!_strands.TryGetValue((cluster.Id, moved.X, moved.Y, area), out bool strands))
                    _strands[(cluster.Id, moved.X, moved.Y, area)] = strands = StrandsSand(cluster, moved, area);
                if (strands)
                    continue;
                if (homing)
                {
                    tried++;
                    if (tried > HomingTried)
                        return false;
                    if (!_world.Escape.Reached(Leads(), EscapeWork, JoinedWith(cluster, moved)))
                        continue;
                }

                Put(cluster, moved, area, null);
                Laid(clusters, cluster);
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
        SortedSet<(bool Away, int Opens)> keys = _firstKeys;
        keys.Clear();
        foreach ((End end, End other) in options)
            keys.Add((!Homeward(homeward, end), -_world.Opens[other.Exit.Id]));
        List<(End End, End Other)> first = _first;
        first.Clear();
        foreach ((bool away, int opens) in keys)
        {
            foreach ((End end, End other) in options)
            {
                if (first.Count == CandidatesTried)
                    return first;
                if (motherBrain && other.Exit.Id == _world.EscapeDoorExit)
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
    /// Where the exits joined once <paramref name="cluster"/> is laid moved by <paramref name="moved"/> lead, as <see cref="Put"/>
    /// joins them and <see cref="Leads"/> gives them, without laying it: every end of the cluster, and of the Toilet laid
    /// with it, that meets one facing it, and the further blocks of their doorways. Worked out in what is kept for it, and
    /// that cleared after.
    /// </summary>
    private Dictionary<int, int> JoinedWith(Cluster cluster, (int X, int Y) moved)
    {
        (int X, int Y)? toilet = ToiletMoved(cluster, moved);
        void Lay(int room, (int X, int Y) by)
        {
            Room laid = _world.RoomList[room];
            _withAt[room] = (laid.Cell.X + by.X, laid.Cell.Y + by.Y);
            _withLaid[room] = true;
            _withRooms.Add(room);
            foreach ((int x, int y) in laid.Shape)
            {
                int at = CellIndex(laid.Cell.X + by.X + x, laid.Cell.Y + by.Y + y);
                if (at < 0)
                    continue;
                _withCells[at] = room;
                _withSet.Add(at);
            }
        }

        foreach (int room in cluster.Rooms)
            Lay(room, moved);
        if (toilet is { } toiletBy)
            Lay(_world.ToiletRoom, toiletBy);

        (int X, int Y) AtWith(End end)
        {
            (int x, int y) = _withLaid[end.Room] ? _withAt[end.Room] : _at[end.Room];
            return (x + end.Cell.X, y + end.Cell.Y);
        }

        (int X, int Y) OutwardWith(End end)
        {
            (int x, int y) = AtWith(end);
            (int dx, int dy) = World.WayOut(end.Exit.Travel);
            return (x + dx, y + dy);
        }

        // Where the exits joined anew lead, and the further blocks of their doorways with them, as Leads gives them.
        Dictionary<int, int> joined = _withJoined;
        joined.Clear();
        bool IsJoined(int exit) => _joined[exit] >= 0 || joined.ContainsKey(exit);
        void Join(int room)
        {
            foreach (End end in _world.EndsOf[room])
            {
                if (IsJoined(end.Exit.Id))
                    continue;
                (int X, int Y) beyond = OutwardWith(end);
                int at = CellIndex(beyond.X, beyond.Y);
                int otherRoom = at < 0 ? Empty : _withCells[at] >= 0 ? _withCells[at] : _cells[at];
                if (otherRoom < 0)
                    continue;
                foreach (End other in _world.EndsOf[otherRoom])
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

        foreach (int room in cluster.Rooms)
            Join(room);
        if (toilet is not null)
            Join(_world.ToiletRoom);

        foreach (int room in _withRooms)
            _withLaid[room] = false;
        _withRooms.Clear();
        foreach (int at in _withSet)
            _withCells[at] = Empty;
        _withSet.Clear();

        _withFollowed.Clear();
        foreach ((int exit, int to) in joined)
            _withFollowed.Add((exit, to));
        foreach ((int exit, int to) in _withFollowed)
        {
            foreach (int follower in _world.FollowersOf[exit])
                joined[follower] = to;
        }

        return joined;
    }

    /// <summary>Whether a cluster has an end of a rare kind, sand or an elevator's, brings the Toilet, or is a landmark.</summary>
    private bool IsRare(Cluster cluster) => cluster.Rare || cluster == _toiletCluster;

    /// <summary>
    /// The area a cluster laid so is given: a landmark's own; else the area of the room it is laid beside, or failing that
    /// another already begun, the emptiest first; each held to its area's map and to Map Rando's most cells. An area is
    /// begun by its landmark alone. None when no area has room for it.
    /// </summary>
    private int AreaFor(Cluster cluster, (int X, int Y) moved, int besideRoom)
    {
        ((int X0, int Y0, int X1, int Y1) box, int count, (long X, long Y) sum) = CellsMoved(cluster, moved);
        if (cluster.Landmarks.Length > 0)
        {
            foreach (int area in cluster.Landmarks)
            {
                if (AreaHolds(area, box, count))
                    return area;
            }

            return -1;
        }

        // The begun area whose cells lie nearest it, the area beside it nearer by a share, so that each area lies together,
        // as Map Rando's generator holds each near its place; but none far the largest begun while another has room, so
        // that the areas grow as one another. Each begun area draws its place among equals, in the order begun.
        double x = sum.X / (double)count, y = sum.Y / (double)count;
        long cells = 0;
        foreach (int area in _begun)
            cells += _sizes[area];
        double mean = cells / (double)_begun.Count;
        int besideArea = _areaOf[besideRoom];
        List<(int Area, double Distance, double Order, int At)> nearness = _nearness;
        nearness.Clear();
        foreach (int area in _begun)
        {
            double cx = _sums[area].X / (double)_sizes[area], cy = _sums[area].Y / (double)_sizes[area];
            double near = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) * (area == besideArea ? Beside : 1);
            nearness.Add((area, near + (_sizes[area] > Balance * mean ? 1000 : 0), _rng.NextDouble(), nearness.Count));
        }

        nearness.Sort(ByNearness);
        foreach ((int area, _, _, _) in nearness)
        {
            if (AreaHolds(area, box, count))
                return area;
        }

        return -1;
    }

    private void Shuffle<T>(List<T> list)
    {
        for (int at = list.Count - 1; at > 0; at--)
        {
            int other = _rng.Next(at + 1);
            (list[at], list[other]) = (list[other], list[at]);
        }
    }
}
