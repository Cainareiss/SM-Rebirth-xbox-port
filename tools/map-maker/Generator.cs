using Game.Randomizer;
using TorchSharp;
using static TorchSharp.torch;

namespace MapMaker;

/// <summary>
/// Lays many maps at once, Map Rando's model choosing each room (map-gen's python/generate.py). For each map it draws a
/// shortlist of proposals, the better the likelier; of those the map finds which it can take (<see cref="Layout"/>); and of
/// those it lays one, the better the likelier. A map whole, or given up, is begun anew, so that there are always as many.
/// </summary>
internal sealed class Generator
{
    private readonly World _world;
    private readonly Prices _prices;
    private readonly Network _network;
    private readonly Device _device;
    private readonly Layout[] _layouts;
    private readonly Random[] _rngs;
    private readonly Tensor _compatible, _roomOfEnd;

    /// <summary>Of each map, the open ends as the model last told of them, the first its rows begin at and how many they are.</summary>
    private readonly (int First, int Count)[] _rows;
    private Tensor? _proposing;

    public Generator(World world, StartGraph graph, Weights weights, Device device, int maps, int seed)
    {
        (_world, _device) = (world, device);
        _ = manual_seed(seed);
        var rng = new Random(seed);
        // Each map has its own luck, so that which worker lays it changes nothing.
        _rngs = [.. Enumerable.Range(0, maps).Select(_ => new Random(rng.Next()))];
        float[] told = [.. ModelSettings.Told(), .. Enumerable.Range(0, graph.NodeCount + 1).Select(node => node == graph.Start + 1 ? 1f : 0),
            .. Enumerable.Range(0, graph.GraphCount).Select(each => each == graph.Graph ? 1f : 0)];
        Tensor settings = tensor(told, [1, told.Length]).to(device);
        _prices = new Prices(world, weights, settings, device);
        _network = new Network(world, weights, _prices, settings, device);
        _layouts = [.. Enumerable.Range(0, maps).Select(_ => new Layout(world, graph, _prices))];
        _rows = new (int, int)[maps];

        int ends = world.Ends.Length;
        bool[] compatible = new bool[ends * ends];
        foreach (End end in world.Ends)
        {
            foreach (End other in end.Compatible)
                compatible[end.Id * ends + other.Id] = true;
        }

        _compatible = tensor(compatible, [ends, ends]).to(device);
        _roomOfEnd = tensor(world.Ends.Select(end => (long)end.Piece.Id).ToArray()).to(device);
    }

    /// <summary>Lays one room more of each map; what became of those whole or given up, with how many rooms they had and ends open, and the map where it is valid.</summary>
    public List<(int Laid, int Open, PoolMap? Map)> Step()
    {
        var done = new List<(int, int, PoolMap?)>();
        using var scope = NewDisposeScope();
        (short[] opens, short[] proposals) = Draw();
        var ended = new (int Laid, int Open, PoolMap? Map)?[_layouts.Length];
        _ = Parallel.For(0, _layouts.Length, at =>
        {
            Layout layout = _layouts[at];
            bool goesOn = layout.Laid > 0 && layout.Laid < _world.Pieces.Length
                && layout.Offer(opens.AsSpan(at * ModelSettings.Shortlist, ModelSettings.Shortlist), proposals.AsSpan(at * ModelSettings.Shortlist, ModelSettings.Shortlist));
            if (goesOn)
                return;
            if (layout.Laid > 0)
                ended[at] = (layout.Laid, layout.Open, layout.Laid == _world.Pieces.Length && layout.IsValid ? layout.Written() : null);
            layout.Begin(_rngs[at]);
        });
        Choose();
        done.AddRange(ended.Where(each => each is not null).Select(each => each!.Value));
        return done;
    }

    /// <summary>The shortlist of each map: its open ends and what is proposed for them, the first to be tried first (sample_proposal_shortlist); -1 where there are no more.</summary>
    private (short[] Opens, short[] Proposals) Draw()
    {
        const int shortlist = ModelSettings.Shortlist;
        (int maps, int areas, int ends) = (_layouts.Length, World.Areas.Length, _world.Ends.Length);
        (short[] opens, short[] proposals) = (new short[maps * shortlist], new short[maps * shortlist]);
        Array.Fill(opens, (short)-1);
        Array.Fill(proposals, (short)-1);
        int most = _layouts.Max(layout => layout.Open);
        if (most == 0)
            return (opens, proposals);

        // The open ends of the maps as they are, one map's after another's, and each map's rooms unlaid, areas begun and step.
        var row = new List<long>();
        (var map, var place, var end) = (new List<long>(), new List<long>(), new List<long>());
        bool[] unlaid = new bool[maps * ends], price = new bool[maps * areas];
        long[] step = new long[maps], begun = new long[maps];
        for (int at = 0; at < maps; at++)
        {
            Layout layout = _layouts[at];
            if (layout.OpenEnds.Length != _rows[at].Count)
                throw new InvalidOperationException($"The model was told of {_rows[at].Count} open ends of a map with {layout.OpenEnds.Length}.");
            for (int open = 0; open < layout.OpenEnds.Length; open++)
            {
                row.Add(_rows[at].First + open);
                map.Add(at);
                place.Add(open);
                end.Add(layout.OpenEnds[open].Id);
            }

            foreach (End each in _world.Ends)
                unlaid[at * ends + each.Id] = !layout.IsLaid(each.Piece);
            for (int area = 0; area < areas; area++)
                price[at * areas + area] = !layout.IsBegun(area);
            step[at] = Math.Min(layout.Laid, _world.Pieces.Length - 1);
            begun[at] = Math.Min(Enumerable.Range(0, areas).Count(layout.IsBegun), areas - 1);
        }

        (Tensor rows, Tensor mapOf, Tensor places, Tensor endOf) = (Send(row), Send(map), Send(place), Send(end));
        Tensor scores = _network.Propose(_proposing!.index_select(0, rows)) - _prices.Proposals.index_select(0, endOf);
        Tensor orderPrice = _prices.AreaOrder.index_select(0, tensor(begun).to(_device)) * tensor(price, [maps, areas]).to(_device);
        Tensor stepPrice = _prices.RoomStep.index_select(1, tensor(step).to(_device)).transpose(0, 1);
        scores = scores.reshape(-1, ends, areas) - orderPrice.index_select(0, mapOf).unsqueeze(1) - stepPrice.index_select(0, mapOf).unsqueeze(2);
        scores /= ModelSettings.ProposalTemperature;
        Tensor may = _compatible.index_select(0, endOf).logical_and(tensor(unlaid, [maps, ends]).to(_device).index_select(0, mapOf));
        scores = scores.masked_fill(may.logical_not().unsqueeze(2), float.NegativeInfinity).flatten(1);

        // To each is added its luck, and the best of all are drawn: so each is drawn as likely as its score has it, none twice.
        Tensor keys = scores - empty_like(scores).exponential_().log_();
        int each_ = Math.Min(shortlist, ends * areas);
        (Tensor best, Tensor which) = keys.topk(each_, 1, true, false);
        Tensor all = full([maps, most * each_], float.NegativeInfinity, ScalarType.Float32, _device);
        Tensor at_ = (mapOf * most + places).unsqueeze(1) * each_ + arange(each_, ScalarType.Int64, _device).unsqueeze(0);
        all = all.flatten().scatter(0, at_.flatten(), best.flatten()).reshape(maps, -1);
        int drawn = Math.Min(shortlist, most * each_);
        (Tensor chosen, Tensor index) = all.topk(drawn, 1, true, true);
        Tensor whichOf = zeros([maps * most * each_], ScalarType.Int64, _device).scatter(0, at_.flatten(), which.flatten()).reshape(maps, -1);
        Tensor real = isfinite(chosen), none = -ones_like(index);
        long[] openOf = torch.where(real, index.div(each_, RoundingMode.trunc), none).cpu().data<long>().ToArray();
        long[] proposalOf = torch.where(real, whichOf.gather(1, index), none).cpu().data<long>().ToArray();
        for (int at = 0; at < maps; at++)
        {
            for (int rank = 0; rank < drawn; rank++)
                (opens[at * shortlist + rank], proposals[at * shortlist + rank]) = ((short)openOf[at * drawn + rank], (short)proposalOf[at * drawn + rank]);
        }

        return (opens, proposals);

        Tensor Send(List<long> values) => tensor(values.ToArray()).to(_device);
    }

    /// <summary>Has the model judge every candidate of every map, and lays one of each map's (select_candidate_actions).</summary>
    private void Choose()
    {
        var candidates = new List<Snapshot>();
        foreach (Layout layout in _layouts)
            candidates.AddRange(layout.Candidates);
        using var batch = new Batch(_world, candidates, _device);
        (Tensor value, Tensor proposing) = _network.Judge(batch);
        _proposing?.Dispose();
        _proposing = proposing.DetachFromDisposeScope();
        float[] values = value.cpu().data<float>().ToArray();

        (int first, int firstRow) = (0, 0);
        for (int at = 0; at < _layouts.Length; at++)
        {
            Layout layout = _layouts[at];
            int chosen = Pick(values.AsSpan(first, layout.Candidates.Length), _rngs[at]);
            for (int candidate = 0; candidate < layout.Candidates.Length; candidate++)
            {
                int count = layout.Candidates[candidate].Rows.Count;
                if (candidate == chosen)
                    _rows[at] = (firstRow, count);
                firstRow += count;
            }

            first += layout.Candidates.Length;
            layout.Take(chosen);
        }
    }

    /// <summary>One of some values, each as likely as the model's temperature has it.</summary>
    private static int Pick(ReadOnlySpan<float> values, Random rng)
    {
        float best = float.NegativeInfinity;
        foreach (float value in values)
            best = Math.Max(best, value);
        if (!float.IsFinite(best))
            throw new InvalidOperationException($"The model values the candidates {string.Join(", ", values.ToArray())}.");
        Span<double> likely = stackalloc double[values.Length];
        double sum = 0;
        for (int at = 0; at < values.Length; at++)
            sum += likely[at] = Math.Exp((values[at] - best) / (double)ModelSettings.Temperature);
        double drawn = rng.NextDouble() * sum;
        for (int at = 0; at < values.Length; at++)
        {
            drawn -= likely[at];
            if (drawn < 0)
                return at;
        }

        return values.IndexOf(best);
    }
}
