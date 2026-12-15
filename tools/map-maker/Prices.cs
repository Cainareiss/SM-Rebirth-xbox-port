using TorchSharp;
using static TorchSharp.torch;

namespace MapMaker;

/// <summary>
/// What each choice is priced, so that map after map is not made alike: a door joined to another, a room in an area, an
/// area begun so early or late and a room laid at a step (map-gen's BalanceModel and python/loss.py's price tables). They
/// hang on nothing but the settings, and so are found once.
/// </summary>
internal sealed class Prices
{
    private readonly float[,] _areaOrder, _roomArea, _roomStep;

    public Prices(World world, Weights weights, Tensor settings, Device device)
    {
        using var scope = NewDisposeScope();
        (int rooms, int areas, int doors) = (world.Pieces.Length, World.Areas.Length, world.Ends.Length);
        int[] count = [.. Enumerable.Range(0, 4).Select(way => world.Ends.Count(end => end.Way == way))];

        // A door's price with each it may be joined to, less what it costs on average where doors are joined every way as often.
        string[] ways = ["left", "right", "up", "down"];
        Tensor raw = Net(weights, "door_net", settings);
        Doors = zeros([doors, doors], ScalarType.Float32, device);
        long at = 0;
        for (int way = 0; way < ways.Length; way++)
        {
            int other = way ^ 1;
            Tensor compatible = weights[$"balance_model.{ways[way]}_compatibility"];
            CheckCompatible(world, way, compatible);
            Tensor likely = Evenly(way < other ? compatible : weights[$"balance_model.{ways[other]}_compatibility"]).to(device);
            if (way > other)
                likely = likely.transpose(0, 1);
            Tensor prices = raw.narrow(0, at, count[way] * count[other]).reshape(count[way], count[other]);
            at += count[way] * count[other];
            prices = torch.where(compatible, prices - (prices * likely).sum(1, keepdim: true), zeros_like(prices)) * ModelSettings.DoorBalance;
            Doors.narrow(0, world.FirstEnd[way], count[way]).narrow(1, world.FirstEnd[other], count[other]).copy_(prices);
        }

        // Proposals are priced for both doors of the pair.
        Tensor both = Doors + Doors.transpose(0, 1);

        // A room's price in each area, less its average over those it is wanted in as often as asked; none where it is kept in one.
        Tensor area = Net(weights, "area_net", settings).narrow(0, 0, rooms * areas).reshape(rooms, areas);
        Tensor wanted = tensor(Wanted(world), [rooms, areas]).to(device);
        Kept = tensor(world.Pieces.Select(piece => piece.Landmark >= 0).ToArray()).to(device);
        Tensor roomArea = torch.where(Kept.unsqueeze(1), zeros_like(area), area - (area * wanted).sum(1, keepdim: true));

        Tensor order = Net(weights, "order_net", settings).narrow(0, 0, areas * areas).reshape(areas, areas);
        AreaOrder = order - order.mean([1], keepdim: true);
        Tensor step = Net(weights, "step_net", settings).narrow(0, 0, rooms * rooms).reshape(rooms, rooms);
        RoomStep = step - step.mean([1], keepdim: true);

        (_areaOrder, _roomArea, _roomStep) = (Table(AreaOrder), Table(roomArea), Table(RoomStep));
        Tensor roomOfEnd = tensor(world.Ends.Select(end => (long)end.Piece.Id).ToArray()).to(device);
        // For each open end, each end and area proposed for it.
        Proposals = (both.unsqueeze(2) + roomArea.index_select(0, roomOfEnd).unsqueeze(0)).reshape(doors, doors * areas);
        _ = Doors.MoveToOuterDisposeScope();
        _ = Kept.MoveToOuterDisposeScope();
        _ = AreaOrder.MoveToOuterDisposeScope();
        RoomStep = RoomStep.index_select(0, roomOfEnd).MoveToOuterDisposeScope();
        _ = Proposals.MoveToOuterDisposeScope();
    }

    /// <summary>The price of each end joined to each.</summary>
    public Tensor Doors { get; }

    /// <summary>Which rooms are kept in an area, and so have no price for it.</summary>
    public Tensor Kept { get; }

    /// <summary>Of each open end, the price of each end and area proposed for it, but for what hangs on the step.</summary>
    public Tensor Proposals { get; }

    /// <summary>The price of each area being the first begun, the second and so on.</summary>
    public Tensor AreaOrder { get; }

    /// <summary>The price of the room of each end being laid at each step.</summary>
    public Tensor RoomStep { get; }

    public float OfRoomAtStep(int room, int step) => _roomStep[room, step];

    public float OfRoomInArea(int room, int area) => _roomArea[room, area];

    public float OfAreaInOrder(int order, int area) => _areaOrder[order, area];

    private static float[,] Table(Tensor prices)
    {
        float[] values = prices.cpu().data<float>().ToArray();
        var table = new float[prices.shape[0], prices.shape[1]];
        Buffer.BlockCopy(values, 0, table, 0, values.Length * sizeof(float));
        return table;
    }

    private static Tensor Net(Weights weights, string name, Tensor settings)
    {
        Tensor x = settings;
        for (int layer = 0; layer <= 4; layer += 2)
        {
            (Tensor weight, Tensor bias) = (weights[$"balance_model.{name}.{layer}.weight"], weights[$"balance_model.{name}.{layer}.bias"]);
            x = nn.functional.linear(x.to(weight.dtype), weight, bias);
            if (layer < 4)
                x = nn.functional.gelu(x);
        }

        return x.to(ScalarType.Float32).squeeze(0);
    }

    /// <summary>The model was trained on which doors may be joined: ours must be the same.</summary>
    private static void CheckCompatible(World world, int way, Tensor theirs)
    {
        bool[] may = theirs.cpu().data<bool>().ToArray();
        End[] ends = [.. world.Ends.Where(end => end.Way == way)];
        int others = may.Length / ends.Length, first = world.FirstEnd[way ^ 1];
        for (int at = 0; at < ends.Length; at++)
        {
            HashSet<int> ours = [.. ends[at].Compatible.Select(end => end.Id - first)];
            for (int other = 0; other < others; other++)
            {
                if (ours.Contains(other) != may[at * others + other])
                    throw new InvalidDataException($"Map Rando's model has it otherwise than this whether a door of {ends[at].Piece.Name} may be joined to one of {world.Ends[first + other].Piece.Name}.");
            }
        }
    }

    /// <summary>How often each two doors are joined where every door is, each way of joining them all as often (sinkhorn_door_target).</summary>
    private static Tensor Evenly(Tensor compatible)
    {
        Tensor likely = compatible.cpu().to(ScalarType.Float64);
        while (true)
        {
            likely /= likely.sum(1, keepdim: true);
            likely /= likely.sum(0, keepdim: true);
            if ((likely.sum(1) - 1).abs().max().ToDouble() <= 1e-10)
                return likely.to(ScalarType.Float32);
        }
    }

    /// <summary>How likely each room is wanted to be in each area (compute_area_balance_targets).</summary>
    private static float[] Wanted(World world)
    {
        int areas = World.Areas.Length;
        float[] share = [.. ModelSettings.AreaRooms.Select(rooms => rooms / ModelSettings.AreaRooms.Sum())];
        return [.. world.Pieces.SelectMany(piece =>
        {
            float[] likely = [.. share];
            if (piece.HasMapStation)
                // Each area has one, and the Wrecked Ship its own.
                likely = [.. Enumerable.Range(0, areas).Select(area => area == world.PhantoonBoss.Landmark ? 0 : 1f / (areas - 1))];
            else if (piece.Heat > 0)
                likely = Toward(ModelSettings.Norfair, ModelSettings.Hot[piece.Heat - 1]);
            else if (piece.Water > 0)
                likely = Toward(ModelSettings.Maridia, ModelSettings.Wet[piece.Water - 1]);
            if (piece.Landmark >= 0)
                likely = [.. Enumerable.Range(0, areas).Select(area => area == piece.Landmark ? 1f : 0)];
            return likely;
        })];

        float[] Toward(int preferred, float rate) =>
            [.. Enumerable.Range(0, areas).Select(area => area == preferred ? rate : (1 - rate) * share[area] / (1 - share[preferred]))];
    }
}
