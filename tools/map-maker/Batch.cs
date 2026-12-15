using TorchSharp;
using static TorchSharp.torch;

namespace MapMaker;

/// <summary>Many maps told of at once (<see cref="Snapshot"/>), as the tensors the model reads, on its device.</summary>
internal sealed class Batch : IDisposable
{
    private readonly List<Tensor> _all = [];

    public Batch(World world, IReadOnlyList<Snapshot> maps, Device device)
    {
        Device = device;
        Maps = maps.Count;
        int rooms = world.Pieces.Length, ends = world.Ends.Length, areas = World.Areas.Length;
        Unused = Told<byte>(rooms, static (map, into) => map.Unused.CopyTo(into));
        X = Told<sbyte>(rooms, static (map, into) => map.X.CopyTo(into)).to(ScalarType.Int64);
        Y = Told<sbyte>(rooms, static (map, into) => map.Y.CopyTo(into)).to(ScalarType.Int64);
        Area = Told<byte>(rooms, static (map, into) => map.Area.CopyTo(into)).to(ScalarType.Int64);
        Distances = Told<byte>(Snapshot.DistanceRows * world.PartCount, static (map, into) => map.Distances.CopyTo(into)).to(ScalarType.Int64);
        Areas = Told<short>(areas * 7 + 1, static (map, into) => map.Areas.CopyTo(into));
        Match = Told<short>(ends, static (map, into) => map.Match.CopyTo(into)).to(ScalarType.Int64);
        MatchEnd = torch.where(Match.ge(0), Match + Send(world.Ends.Select(end => (long)world.FirstEnd[end.Way ^ 1]).ToArray(), [ends]), Match);
        Known = Told<byte>(Snapshot.KnownCount(world), static (map, into) => map.Known.CopyTo(into));
        Undecided = Told<byte>(2 + areas, static (map, into) => map.Undecided.CopyTo(into));
        Crossed = Each(map => (long)map.Crossed);
        NoItem = Each(map => (long)map.NoItem);
        Price = Each(map => map.Price);
        AreasToCome = Each(map => map.ToCome.Areas ? 1f : 0);
        RoomsToCome = Each(map => map.ToCome.Rooms ? 1f : 0);
        RowCount = Each(map => (long)map.Rows.Count);
        FirstRow = RowCount.cumsum(0) - RowCount;

        (int Map, Snapshot.Row Row)[] rows = [.. maps.SelectMany((map, at) => map.Rows.Select(row => (at, row)))];
        Tensor OfRow(Func<Snapshot.Row, long> what) => Send(Array.ConvertAll(rows, each => what(each.Row)), [rows.Length]);
        MapOfRow = Send(Array.ConvertAll(rows, each => (long)each.Map), [rows.Length]);
        PlaceOfRow = Send(maps.SelectMany(map => Enumerable.Range(0, map.Rows.Count).Select(place => (long)place)).ToArray(), [rows.Length]);
        MostRows = maps.Max(map => map.Rows.Count);
        RowX = OfRow(row => row.X);
        RowY = OfRow(row => row.Y);
        RowUpright = OfRow(row => row.Upright);
        RowKind = OfRow(row => row.Kind);
        RowEnd = OfRow(row => row.End);
        RowArea = OfRow(row => row.Area);
        RowReach = OfRow(row => row.Reach);
        Near = Send(rows.SelectMany(each => (long[])[each.Row.Near0.Row, each.Row.Near1.Row, each.Row.Near2.Row, each.Row.Near3.Row]).ToArray(), [rows.Length, Snapshot.Neighbours]);
        NearWays = Send(rows.SelectMany(each => (long[])[each.Row.Near0.Ways, each.Row.Near1.Ways, each.Row.Near2.Ways, each.Row.Near3.Ways]).ToArray(), [rows.Length, Snapshot.Neighbours]);
        const int cells = Snapshot.Window * Snapshot.Window;
        byte[] about = new byte[rows.Length * cells];
        for (int row = 0; row < rows.Length; row++)
        {
            for (int cell = 0; cell < cells; cell++)
                about[row * cells + cell] = (byte)((rows[row].Row.Cells >> cell) & 1);
        }

        CellsAbout = Send(about, [rows.Length, cells]);

        (int Map, Snapshot.WayQuery Way)[] ways = [.. maps.SelectMany((map, at) => map.Ways.Select(way => (at, way)))];
        Tensor OfWay(Func<Snapshot.WayQuery, long> what) => Send(Array.ConvertAll(ways, each => what(each.Way)), [ways.Length]);
        WayMap = Send(Array.ConvertAll(ways, each => (long)each.Map), [ways.Length]);
        WayMissing = OfWay(way => way.Missing);
        WayOut = OfWay(way => way.Out);
        WayBack = OfWay(way => way.Back);
        WayToOut = OfWay(way => way.ToOut);
        WayFromBack = OfWay(way => way.FromBack);
        WayNow = OfWay(way => way.Now);

        (int Map, Snapshot.NearQuery Near)[] nears = [.. maps.SelectMany((map, at) => map.Nears.Select(near => (at, near)))];
        Tensor OfNear(Func<Snapshot.NearQuery, long> what) => Send(Array.ConvertAll(nears, each => what(each.Near)), [nears.Length]);
        NearMap = Send(Array.ConvertAll(nears, each => (long)each.Map), [nears.Length]);
        NearPart = OfNear(near => near.Part);
        NearRow = OfNear(near => near.Row);
        NearDistance = OfNear(near => near.Distance);
        NearTargets = OfNear(near => near.Targets);
        NearNow = Send(nears.SelectMany(each => (long[])[each.Near.SaveTo, each.Near.SaveFrom, each.Near.RefillTo, each.Near.RefillFrom]).ToArray(), [nears.Length, 4]);

        Tensor Told<T>(int width, Action<Snapshot, Span<T>> tell) where T : unmanaged
        {
            T[] all = new T[maps.Count * width];
            _ = Parallel.For(0, maps.Count, map => tell(maps[map], all.AsSpan(map * width, width)));
            return Send(all, [maps.Count, width]);
        }

        Tensor Each<T>(Func<Snapshot, T> what) where T : unmanaged => Send(maps.Select(what).ToArray(), [maps.Count]);
    }

    public Device Device { get; }

    /// <summary>How many maps there are.</summary>
    public int Maps { get; }

    // Of each map.
    public Tensor Unused { get; }

    public Tensor X { get; }

    public Tensor Y { get; }

    public Tensor Area { get; }

    public Tensor Distances { get; }

    public Tensor Areas { get; }

    /// <summary>What each end is joined to: by its place among those left the other way, and by its number; -1 for none.</summary>
    public Tensor Match { get; }

    public Tensor MatchEnd { get; }

    public Tensor Known { get; }

    public Tensor Undecided { get; }

    public Tensor Crossed { get; }

    public Tensor NoItem { get; }

    public Tensor Price { get; }

    public Tensor AreasToCome { get; }

    public Tensor RoomsToCome { get; }

    public Tensor RowCount { get; }

    public Tensor FirstRow { get; }

    // Of each open end, those of one map after another's.
    public Tensor MapOfRow { get; }

    /// <summary>Which of its map's open ends each is, and the most any map has.</summary>
    public Tensor PlaceOfRow { get; }

    public int MostRows { get; }

    public Tensor RowX { get; }

    public Tensor RowY { get; }

    public Tensor RowUpright { get; }

    public Tensor RowKind { get; }

    public Tensor RowEnd { get; }

    public Tensor RowArea { get; }

    public Tensor RowReach { get; }

    public Tensor CellsAbout { get; }

    public Tensor Near { get; }

    public Tensor NearWays { get; }

    // Of each way a room lacks that the map might give.
    public Tensor WayMap { get; }

    public Tensor WayMissing { get; }

    public Tensor WayOut { get; }

    public Tensor WayBack { get; }

    public Tensor WayToOut { get; }

    public Tensor WayFromBack { get; }

    public Tensor WayNow { get; }

    // Of each part that may come nearer a save or a refill.
    public Tensor NearMap { get; }

    public Tensor NearPart { get; }

    public Tensor NearRow { get; }

    public Tensor NearDistance { get; }

    public Tensor NearTargets { get; }

    public Tensor NearNow { get; }

    public void Dispose()
    {
        foreach (Tensor tensor in _all)
            tensor.Dispose();
    }

    private Tensor Send<T>(T[] values, long[] shape) where T : unmanaged
    {
        Tensor sent = values switch
        {
            byte[] bytes => tensor(bytes, shape, ScalarType.Byte, Device),
            sbyte[] bytes => tensor(bytes, shape, ScalarType.Int8, Device),
            short[] shorts => tensor(shorts, shape, ScalarType.Int16, Device),
            long[] longs => tensor(longs, shape, ScalarType.Int64, Device),
            float[] floats => tensor(floats, shape, ScalarType.Float32, Device),
            _ => throw new ArgumentException($"{typeof(T)} is no number a tensor is of."),
        };
        _all.Add(sent);
        return sent;
    }
}
