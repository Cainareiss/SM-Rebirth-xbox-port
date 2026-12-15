namespace MapMaker;

/// <summary>
/// A map as it would be with a candidate laid, as Map Rando's model is told it (map-gen's FeaturePlan and the tensors
/// src/engine.rs packs it in): the rooms laid and what of them is known, and each end open.
/// </summary>
internal sealed class Snapshot(World world)
{
    /// <summary>How far each part is from others, twelve distances of each in turn.</summary>
    public const int DistanceRows = 12;

    /// <summary>The cells about an open end told of, across and down.</summary>
    public const int Window = 8;

    /// <summary>How many of the open ends nearest it an open end is told of.</summary>
    public const int Neighbours = 4;

    /// <summary>An open end: the edge it is on, its kind, number and area, how it is got to from where Samus begins, the cells about it, and the ends nearest it.</summary>
    public struct Row
    {
        public int X, Y, Upright, Kind, End, Area, Reach;
        public ulong Cells;
        public (int Row, int Ways) Near0, Near1, Near2, Near3;
    }

    /// <summary>A way a room lacks, which the map might give by two open ends, and how far it is to one and from the other.</summary>
    public readonly record struct WayQuery(int Missing, int Out, int Back, int ToOut, int FromBack, int Now);

    /// <summary>A part that might come nearer a save or refill by an open end: which of the four (to it from a save, from it to one, and so of refills), and how far each is now.</summary>
    public struct NearQuery
    {
        public int Part, Row, Distance, Targets;
        public int SaveTo, SaveFrom, RefillTo, RefillFrom;
    }

    public byte[] Unused { get; } = new byte[world.Pieces.Length];

    public sbyte[] X { get; } = new sbyte[world.Pieces.Length];

    public sbyte[] Y { get; } = new sbyte[world.Pieces.Length];

    /// <summary>The area of each room, six for one not laid.</summary>
    public byte[] Area { get; } = new byte[world.Pieces.Length];

    public byte[] Distances { get; } = new byte[DistanceRows * world.PartCount];

    /// <summary>Of the areas, whether each is begun, its box, size and map stations, and how many doors lead from one to another.</summary>
    public short[] Areas { get; } = new short[World.Areas.Length * 7 + 1];

    /// <summary>What each end is joined to, by its place among those left the other way; -1 for an end joined to none.</summary>
    public short[] Match { get; } = new short[world.Ends.Length];

    /// <summary>What of the map is known already, as a one or none for each thing it may be.</summary>
    public byte[] Known { get; } = new byte[KnownCount(world)];

    /// <summary>The room the Toilet crosses; -1 where none or it is not laid.</summary>
    public int Crossed { get; set; }

    /// <summary>Whether an item can be reached and come back from with nothing: 0 that it can, 1 that it cannot, -1 not known.</summary>
    public int NoItem { get; set; }

    /// <summary>Whether, before the candidate, it was open whether Phantoon's rooms share a neighbour, whether they share an area, and whether each landmark is in its own.</summary>
    public byte[] Undecided { get; } = new byte[2 + World.Areas.Length];

    /// <summary>The candidate's price: of its area begun so early or late, of its room at this step, and of its room in its area.</summary>
    public float Price { get; set; }

    /// <summary>Whether an area is yet to be begun, and whether a room is yet to be laid, so that their prices to come count.</summary>
    public (bool Areas, bool Rooms) ToCome { get; set; }

    public List<Row> Rows { get; } = [];

    public List<WayQuery> Ways { get; } = [];

    public List<NearQuery> Nears { get; } = [];

    /// <summary>The candidate.</summary>
    public Layout.Placement Placement { get; set; }

    /// <summary>
    /// How long <see cref="Known"/> is: whether each two areas are joined; that each way a room lacks is given or not, and
    /// within how many doors; of the Toilet, Phantoon's rooms and the landmarks; each area's size and map stations, too few,
    /// right or too many; each wet room out of Maridia or in it and each hot one of Norfair; and of the map's width and of
    /// saves and stations too near.
    /// </summary>
    public static int KnownCount(World world)
    {
        int areas = World.Areas.Length;
        return areas * (areas - 1) / 2 + 4 * world.Missing.Length + 2 * (3 + areas) + 2 * 3 * areas
            + 2 * world.Pieces.Count(piece => piece.Water > 0) + 2 * world.Pieces.Count(piece => piece.Heat > 0) + 2 * 3;
    }
}
