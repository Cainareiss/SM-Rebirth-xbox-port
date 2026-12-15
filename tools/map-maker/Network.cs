using TorchSharp;
using static TorchSharp.torch;

namespace MapMaker;

/// <summary>
/// Map Rando's trained model (map-gen's python/model.py and features.py): told of maps, it says how each would turn out,
/// and for each open end of each, how good each room and area joined to it would be. Its greater part is reckoned in
/// halved numbers (bfloat16), as it was trained, and its answers in whole ones.
/// </summary>
internal sealed class Network
{
    private const int Layers = 4, Coordinates = 256, Middle = 128;

    /// <summary>The surest the model is told to be of a thing known ("DETERMINISTIC_INVALID_LOGIT").</summary>
    private const float Sure = 20;

    private readonly Dictionary<string, Tensor> _weights = new(StringComparer.Ordinal);
    private readonly World _world;
    private readonly Prices _prices;
    private readonly Tensor _settings, _areaX, _areaY, _areaScale;
    private readonly int[] _endsEachWay;

    public Network(World world, Weights weights, Prices prices, Tensor settings, Device device)
    {
        (_world, _prices, _settings) = (world, prices, settings.to(ScalarType.BFloat16));
        _endsEachWay = [.. Enumerable.Range(0, 4).Select(way => world.Ends.Count(end => end.Way == way))];
        (_areaX, _areaY) = (tensor(ModelSettings.AreaX).to(device) / ModelSettings.Size, tensor(ModelSettings.AreaY).to(device) / ModelSettings.Size);
        int areas = World.Areas.Length;
        float[] scales = [1, ModelSettings.AreaWidth, ModelSettings.AreaWidth, ModelSettings.AreaHeight, ModelSettings.AreaHeight, ModelSettings.MostArea, 1];
        _areaScale = tensor((float[])[.. scales.SelectMany(scale => Enumerable.Repeat(scale, areas)), areas]).to(ScalarType.BFloat16).to(device);
        foreach (string name in Names())
            _weights.Add(name, weights[$"ema_model.{name}"]);
    }

    /// <summary>What the model says of the maps of a batch: how good each is, and of each open end what its proposals are found from.</summary>
    public (Tensor Value, Tensor Proposing) Judge(Batch batch)
    {
        using var scope = NewDisposeScope();
        Tensor ends = OfEnds(batch), whole = Linear("global_mlp", OfMap(batch)), wholeOfRow = whole.index_select(0, batch.MapOfRow);

        // Each open end is told of those nearest it, four times over.
        Tensor near = batch.Near, isNear = near.ge(0), nearRow = batch.FirstRow.index_select(0, batch.MapOfRow).unsqueeze(1) + near.clamp(min: 0);
        Tensor isNearMask = isNear.unsqueeze(2), pair = OfPairs(batch, nearRow), nearCount = isNearMask.sum(1).clamp(min: 1);
        (long rows, long nears) = (near.shape[0], near.shape[1]);
        for (int layer = 0; layer < Layers && rows > 0; layer++)
        {
            Tensor from = Linear($"source_message_layers.{layer}", ends).index_select(0, nearRow.flatten()).reshape(rows, nears, -1);
            Tensor told = Linear($"message_output_layers.{layer}.1", nn.functional.gelu(from + Linear($"pair_message_layers.{layer}", pair))) * isNearMask;
            told = told.sum(1) / nearCount;
            ends += Linear($"update_layers.{layer}.2", nn.functional.gelu(Linear($"update_layers.{layer}.0", cat([ends, told, wholeOfRow], -1))));
        }

        Tensor proposing = cat([ends, wholeOfRow], -1);
        Tensor state = ends.to(ScalarType.Float32);
        Tensor pooled = Pooled(batch, ends, state, whole);
        Tensor value = Value(batch, state, whole, pooled);
        return (value.MoveToOuterDisposeScope(), proposing.MoveToOuterDisposeScope());
    }

    /// <summary>How good each end and area is for each open end, from what <see cref="Judge"/> gave of it.</summary>
    public Tensor Propose(Tensor proposing)
    {
        using var scope = NewDisposeScope();
        return Linear("proposal_output.layers.2", nn.functional.gelu(Linear("proposal_output.layers.0", proposing.to(ScalarType.Float32)))).MoveToOuterDisposeScope();
    }

    // ---------------------------------------------------------------- what it is told

    private Tensor OfMap(Batch batch)
    {
        long maps = batch.Maps;
        int rooms = _world.Pieces.Length, areas = World.Areas.Length;
        Tensor roomNumber = arange(rooms, ScalarType.Int64, batch.Device).unsqueeze(0) * Coordinates;
        Tensor placed = (1 - batch.Unused).to(ScalarType.BFloat16).unsqueeze(2);
        Tensor at = Of("global_features.5.embedding_x", roomNumber + batch.X + Middle) * Of("global_features.5.embedding_y", roomNumber + batch.Y + Middle);
        Tensor places = (at * placed).sum(1) / placed.sum(1).clamp(min: 1).sqrt();

        // What each end is joined to.
        string[] ways = ["left", "right", "up", "down"];
        Tensor? joined = null;
        for (int way = 0; way < ways.Length; way++)
        {
            (int count, int others) = (_endsEachWay[way], _endsEachWay[way ^ 1]);
            Tensor match = batch.Match.narrow(1, _world.FirstEnd[way], count);
            Tensor row = arange(count, ScalarType.Int64, batch.Device).unsqueeze(0) * (others + 1) + match.clamp(min: 0);
            Tensor told = (Of($"global_features.3.{ways[way]}_embedding", row) * match.ge(0).unsqueeze(2)).sum(1);
            joined = joined is null ? told : joined + told;
        }

        int parts = _world.PartCount;
        List<Tensor> inputs =
        [
            batch.Unused.to(ScalarType.BFloat16),
            _settings.narrow(1, 0, 1).expand(maps, 1), // the temperature, told twice
            _settings.expand(maps, -1),
            joined!,
            batch.Known.to(ScalarType.BFloat16),
            Of("global_features.4.embedding.weight", batch.Crossed + 1),
            places,
        ];
        // The farthest, and the nearest save, refill and open end, each to and from; and the four that are final.
        (int Feature, int Rows)[] distances = [(6, 2), (7, 2), (8, 2), (9, 2), (10, 4)];
        int first = 0;
        foreach ((int feature, int count) in distances)
        {
            inputs.Add(Of($"global_features.{feature}.embedding.weight", batch.Distances.narrow(1, first * parts, count * parts)).flatten(1));
            first += count;
        }

        inputs.Add(batch.Areas.to(ScalarType.BFloat16) / _areaScale);
        inputs.Add(batch.Area.unsqueeze(2).eq(arange(areas, ScalarType.Int64, batch.Device)).to(ScalarType.BFloat16).flatten(1));
        inputs.Add(stack([batch.NoItem.eq(0), batch.NoItem.eq(1)], 1).to(ScalarType.BFloat16));
        return cat(inputs, 1);
    }

    private Tensor OfEnds(Batch batch)
    {
        Tensor undecided = batch.NoItem.index_select(0, batch.MapOfRow).lt(0).unsqueeze(1);
        return Linear("frontier_node_mlp", cat(
        [
            batch.CellsAbout.to(ScalarType.BFloat16),
            Of("frontier_node_features.1.embedding_x", batch.RowX) * Of("frontier_node_features.1.embedding_y", batch.RowY),
            Of("frontier_node_features.2.embedding.weight", batch.RowUpright),
            Of("frontier_node_features.3.embedding.weight", batch.RowKind),
            Of("frontier_node_features.4.embedding.weight", batch.RowEnd),
            Of("frontier_node_features.5.embedding.weight", batch.RowArea),
            cat([OneOf(batch.RowReach.div(3, RoundingMode.trunc)), OneOf(batch.RowReach.remainder(3))], 1) * undecided,
        ], 1));

        Tensor OneOf(Tensor value) => value.unsqueeze(1).eq(arange(3, ScalarType.Int64, batch.Device)).to(ScalarType.BFloat16);
    }

    private Tensor OfPairs(Batch batch, Tensor nearRow)
    {
        Tensor x = batch.RowX.index_select(0, nearRow.flatten()).reshape(nearRow.shape) - batch.RowX.unsqueeze(1) + Middle;
        Tensor y = batch.RowY.index_select(0, nearRow.flatten()).reshape(nearRow.shape) - batch.RowY.unsqueeze(1) + Middle;
        Tensor ways = batch.NearWays;
        Tensor flags = stack([ways.bitwise_and(1).ne(0), ways.bitwise_and(2).ne(0), ways.bitwise_and(4).ne(0)], 2).to(ScalarType.BFloat16);
        return cat([flags, Of("frontier_pair_features.1.embedding_x", x) + Of("frontier_pair_features.1.embedding_y", y)], 2);
    }

    // ---------------------------------------------------------------- what it says

    private Tensor Pooled(Batch batch, Tensor ends, Tensor state, Tensor whole)
    {
        Tensor count = batch.RowCount.to(ScalarType.Float32).unsqueeze(1).clamp(min: 1);
        Tensor mean = zeros([batch.Maps, ends.shape[1]], ScalarType.Float32, batch.Device).index_add_(0, batch.MapOfRow, state, 1);
        mean = (mean / count).to(ScalarType.BFloat16);
        Tensor most = Most(batch, state, batch.MapOfRow, batch.Maps);
        Tensor all = cat([whole, mean, most.to(ScalarType.BFloat16)], 1).to(ScalarType.Float32);
        return Linear("pooled_mlp.2", nn.functional.gelu(Linear("pooled_mlp.0", all)));
    }

    /// <summary>The greatest of the rows of each group, number by number; none of a group with no rows.</summary>
    private static Tensor Most(Batch batch, Tensor rows, Tensor group, long groups)
    {
        // Each group's rows side by side, where no two of a map's share a place.
        (long places, long width) = (Math.Max(1, batch.MostRows), rows.shape[1]);
        Tensor most = full([groups * places, width], float.NegativeInfinity, rows.dtype, rows.device)
            .index_copy_(0, group * places + batch.PlaceOfRow, rows).reshape(groups, places, width).amax([1L]);
        return torch.where(isfinite(most), most, zeros_like(most));
    }

    /// <summary>
    /// How good each map is: how likely nothing of it is to turn out invalid, and how much is got of what is asked, less what
    /// it is priced (compute_expected_reward, compute_candidate_values). What is known of it already is worth nothing more.
    /// </summary>
    private Tensor Value(Batch batch, Tensor ends, Tensor whole, Tensor x)
    {
        int areas = World.Areas.Length, missing = _world.Missing.Length, pairs = areas * (areas - 1) / 2;
        Tensor unjoined = batch.Match.lt(0);

        // A door, and what its joining will cost, is judged by its own open end where it is one.
        Tensor place = batch.MapOfRow * _world.Ends.Length + batch.RowEnd;
        Tensor door = Over(Linear("door_output", x), place, Linear("frontier_door_invalid_output", ends));
        Tensor doorPrice = Over(Linear("balance_score_output", x), place, Linear("frontier_balance_score_output", ends)) * ModelSettings.DoorBalance;
        Tensor known = _prices.Doors.unsqueeze(0).expand(batch.Maps, -1, -1).gather(2, batch.MatchEnd.clamp(min: 0).unsqueeze(2)).squeeze(2);
        doorPrice = torch.where(unjoined, doorPrice, known);

        (Tensor way, Tensor wayWorth) = (Linear("connection_output", x), Linear("missing_connect_utility_output", x));
        (way, wayWorth) = OfWays(batch, ends, way, wayWorth);
        Tensor wayOpen = batch.Known.narrow(1, pairs, 2 * missing).reshape(batch.Maps, missing, 2).select(2, 0).eq(0);
        Tensor nearOpen = batch.Known.narrow(1, pairs + 2 * missing, 2 * missing).reshape(batch.Maps, missing, 2).select(2, 0).eq(0);
        Tensor[] near = OfNears(batch, ends,
            [Linear("save_to_room_utility_output", x), Linear("save_from_room_utility_output", x), Linear("refill_to_room_utility_output", x), Linear("refill_from_room_utility_output", x)]);

        Tensor undecided = batch.Undecided.to(ScalarType.Float32);
        Tensor landmarks = (Right(Linear("vanilla_area_output", x)) * undecided.narrow(1, 2, areas)).sum(1);
        Tensor size = nn.functional.log_softmax(Linear("area_size_output", x).reshape(batch.Maps, areas, 3), -1).select(2, 1).sum(1);
        Tensor stations = nn.functional.log_softmax(Linear("area_map_station_count_output", x).reshape(batch.Maps, areas, 3), -1).select(2, 1).sum(1);
        Tensor areaJoined = torch.where(batch.Known.narrow(1, 0, pairs).ne(0), ones(1, ScalarType.Float32, batch.Device), sigmoid(Linear("area_connection_output", x))).sum(1);

        Tensor noItem = OfItem(batch, ends, whole);
        Tensor item = torch.where(batch.NoItem.lt(0), noItem, torch.where(batch.NoItem.eq(0), -Sure * ones_like(noItem), Sure * ones_like(noItem)));

        Tensor reward = ModelSettings.RewardDoor * (Right(door) * unjoined).sum(1)
            + ModelSettings.RewardInitialItem * Right(item)
            + ModelSettings.RewardConnection * ((Right(way) * wayOpen).sum(1) + (Right(Linear("return_distance_output", x)) * nearOpen).sum(1)
                + Right(One("graph_diameter_invalid_output")) + Right(One("nearby_save_invalid_output")) + Right(One("nearby_refill_invalid_output")))
            + ModelSettings.RewardToilet * Right(One("toilet_output"))
            + ModelSettings.RewardPhantoonPair * Right(One("phantoon_pair_output")) * undecided.select(1, 0)
            + ModelSettings.RewardPhantoonArea * Right(One("phantoon_area_output")) * undecided.select(1, 1)
            + ModelSettings.RewardLandmark * landmarks
            - ModelSettings.RewardDiameter * One("graph_diameter_output")
            + ModelSettings.RewardSave * (near[0].sum(1) + near[1].sum(1))
            + ModelSettings.RewardRefill * (near[2].sum(1) + near[3].sum(1))
            + ModelSettings.RewardMissingWay * wayWorth.sum(1)
            + ModelSettings.RewardAreasJoined * areaJoined
            + ModelSettings.RewardAreaSize * size
            + ModelSettings.RewardMapStation * stations
            - ModelSettings.RewardAreaX * (Linear("area_x_output", x) - _areaX).square().sum(1)
            - ModelSettings.RewardAreaY * (Linear("area_y_output", x) - _areaY).square().sum(1);

        Tensor unlaid = batch.Unused.ne(0).logical_and(_prices.Kept.logical_not());
        Tensor price = batch.Price + One("order_balance_score_output") * batch.AreasToCome + One("step_balance_score_output") * batch.RoomsToCome
            + doorPrice.sum(1) + (Linear("area_balance_score_output", x) * unlaid).sum(1) + One("toilet_balance_score_output");
        return reward - price;

        Tensor One(string name) => Linear(name, x).squeeze(1);
    }

    /// <summary>How likely a thing is to turn out right, as a logarithm, the model saying how likely it is not to.</summary>
    private static Tensor Right(Tensor invalid) => nn.functional.logsigmoid(-invalid);

    /// <summary>What is said of each end of each map, with what its own open end says in its place.</summary>
    private static Tensor Over(Tensor all, Tensor place, Tensor own) => all.flatten().scatter(0, place, own.squeeze(1)).reshape(all.shape);

    private Tensor OfItem(Batch batch, Tensor ends, Tensor whole)
    {
        const string head = "initial_item_query_output";
        const int groups = 6, told = 5;
        Tensor projected = nn.functional.gelu(Linear($"{head}.frontier_projection", ends));
        // Of the ends got to and come back from, those by way of an item apart; the rest are told of no further.
        Tensor group = tensor([5L, 2, 3, 0, 4, 5, 1, 5, 5]).to(batch.Device).index_select(0, batch.RowReach) + batch.MapOfRow * groups;
        long size = batch.Maps * groups;
        Tensor count = zeros(size, ScalarType.Float32, batch.Device).index_add_(0, group, ones(group.shape[0], ScalarType.Float32, batch.Device), 1);
        Tensor mean = zeros([size, projected.shape[1]], ScalarType.Float32, batch.Device).index_add_(0, group, projected, 1) / count.clamp(min: 1).unsqueeze(1);
        Tensor all = cat([mean, Most(batch, projected, group, size), count.log1p().unsqueeze(1)], 1).reshape(batch.Maps, groups, -1).narrow(1, 0, told).flatten(1);
        return Linear($"{head}.output_layers.2", nn.functional.gelu(Linear($"{head}.output_layers.0", cat([all, whole.to(ScalarType.Float32)], 1)))).squeeze(1);
    }

    /// <summary>What is said of the ways the rooms lack, those that two open ends might give judged by the two.</summary>
    private (Tensor Invalid, Tensor Worth) OfWays(Batch batch, Tensor ends, Tensor invalid, Tensor worth)
    {
        const string head = "missing_connect_query_output";
        const int most = 510;
        if (batch.WayMap.shape[0] == 0)
            return (invalid, worth);
        Tensor first = batch.FirstRow.index_select(0, batch.WayMap), total = batch.WayToOut + batch.WayFromBack;
        Tensor none = batch.WayNow.eq(Distances.None);
        Tensor margin = torch.where(none, most * ones_like(total), (batch.WayNow - total + Distances.None).clamp(0, most - 1));
        Tensor said = Linear($"{head}.output_layers.2", nn.functional.gelu(Linear($"{head}.output_layers.0", cat(
        [
            Linear($"{head}.frontier_projection", ends.index_select(0, first + batch.WayOut)),
            Linear($"{head}.frontier_projection", ends.index_select(0, first + batch.WayBack)),
            Of($"{head}.total_distance_embedding.weight", total.clamp(0, most)),
            Of($"{head}.margin_embedding.weight", margin),
        ], 1))));
        Tensor place = batch.WayMap * _world.Missing.Length + batch.WayMissing, flat = invalid.flatten();
        // Whether it will be given is asked only of a way not given yet; what it will be worth, of every one that may be nearer.
        Tensor kept = torch.where(none, said.select(1, 0), flat.index_select(0, place));
        return (flat.scatter(0, place, kept).reshape(invalid.shape), worth.flatten().scatter(0, place, said.select(1, 1)).reshape(worth.shape));
    }

    /// <summary>What is said of how near each part will be to a save and a refill, to and from, those an open end may bring nearer judged by it.</summary>
    private Tensor[] OfNears(Batch batch, Tensor ends, Tensor[] worths)
    {
        const string head = "save_refill_utility_query_output";
        const int most = 510;
        if (batch.NearMap.shape[0] == 0)
            return worths;
        Tensor row = batch.FirstRow.index_select(0, batch.NearMap) + batch.NearRow;
        Tensor projected = Linear($"{head}.frontier_projection", ends).index_select(0, row);
        Tensor distance = batch.NearDistance.unsqueeze(1), now = batch.NearNow, finite = now.ne(Distances.None);
        Tensor asked = batch.NearTargets.unsqueeze(1).bitwise_and(tensor([1L, 2, 4, 8]).to(batch.Device)).ne(0);
        Tensor margin = torch.where(finite, (now - distance + Distances.None).clamp(0, most - 1), most * ones_like(now));
        Tensor nowTold = torch.where(finite, now.to(ScalarType.Float32).log1p() / MathF.Log(256), zeros(1, ScalarType.Float32, batch.Device));
        Tensor targets = cat(
        [
            asked.to(ScalarType.Float32).unsqueeze(2),
            finite.to(ScalarType.Float32).unsqueeze(2),
            nowTold.unsqueeze(2),
            Of($"{head}.margin_embedding.weight", margin),
        ], 2).flatten(1);
        Tensor said = Linear($"{head}.output_layers.2", nn.functional.gelu(Linear($"{head}.output_layers.0",
            cat([projected, Of($"{head}.distance_embedding.weight", batch.NearDistance.clamp(0, most)), targets], 1))));
        Tensor place = batch.NearMap * _world.PartCount + batch.NearPart;
        return [.. worths.Select((worth, target) =>
        {
            Tensor which = asked.select(1, target).nonzero().squeeze(1);
            return worth.flatten().scatter(0, place.index_select(0, which), said.select(1, target).index_select(0, which)).reshape(worth.shape);
        })];
    }

    // ---------------------------------------------------------------- its numbers

    private Tensor Linear(string name, Tensor x)
    {
        Tensor weight = _weights[$"{name}.weight"];
        return nn.functional.linear(x.dtype == weight.dtype ? x : x.to(weight.dtype), weight, _weights.GetValueOrDefault($"{name}.bias"));
    }

    /// <summary>The numbers kept for each thing numbered so in <paramref name="which"/>.</summary>
    private Tensor Of(string name, Tensor which)
    {
        Tensor table = _weights[name];
        long width = table.shape[^1];
        return table.reshape(-1, width).index_select(0, which.flatten()).reshape([.. which.shape, width]);
    }

    private static IEnumerable<string> Names()
    {
        for (int layer = 0; layer < Layers; layer++)
        {
            foreach (string part in (string[])[$"source_message_layers.{layer}", $"pair_message_layers.{layer}", $"message_output_layers.{layer}.1", $"update_layers.{layer}.0", $"update_layers.{layer}.2"])
                yield return $"{part}.weight";
        }

        foreach (string part in (string[])["frontier_node_mlp", "global_mlp", "pooled_mlp.0", "pooled_mlp.2", "proposal_output.layers.0", "proposal_output.layers.2",
            "missing_connect_query_output.frontier_projection", "missing_connect_query_output.output_layers.0", "missing_connect_query_output.output_layers.2",
            "missing_connect_query_output.total_distance_embedding", "missing_connect_query_output.margin_embedding",
            "save_refill_utility_query_output.frontier_projection", "save_refill_utility_query_output.output_layers.0", "save_refill_utility_query_output.output_layers.2",
            "save_refill_utility_query_output.distance_embedding", "save_refill_utility_query_output.margin_embedding",
            "frontier_node_features.2.embedding", "frontier_node_features.3.embedding", "frontier_node_features.4.embedding", "frontier_node_features.5.embedding",
            "global_features.4.embedding", "global_features.6.embedding", "global_features.7.embedding", "global_features.8.embedding", "global_features.9.embedding", "global_features.10.embedding"])
            yield return $"{part}.weight";
        foreach (string part in (string[])["frontier_node_features.1.embedding_x", "frontier_node_features.1.embedding_y", "frontier_pair_features.1.embedding_x", "frontier_pair_features.1.embedding_y",
            "global_features.3.left_embedding", "global_features.3.right_embedding", "global_features.3.up_embedding", "global_features.3.down_embedding", "global_features.5.embedding_x", "global_features.5.embedding_y"])
            yield return part;
        foreach (string part in (string[])["door_output", "frontier_door_invalid_output", "balance_score_output", "frontier_balance_score_output", "connection_output", "missing_connect_utility_output",
            "return_distance_output", "save_to_room_utility_output", "save_from_room_utility_output", "refill_to_room_utility_output", "refill_from_room_utility_output", "vanilla_area_output",
            "area_size_output", "area_map_station_count_output", "area_connection_output", "graph_diameter_invalid_output", "nearby_save_invalid_output", "nearby_refill_invalid_output",
            "toilet_output", "phantoon_pair_output", "phantoon_area_output", "graph_diameter_output", "area_x_output", "area_y_output", "order_balance_score_output", "step_balance_score_output",
            "area_balance_score_output", "toilet_balance_score_output", "initial_item_query_output.frontier_projection", "initial_item_query_output.output_layers.0", "initial_item_query_output.output_layers.2"])
        {
            yield return $"{part}.weight";
            yield return $"{part}.bias";
        }
    }
}
