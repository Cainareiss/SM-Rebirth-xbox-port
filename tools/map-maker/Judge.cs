using Game.Randomizer;
using Rebirth.Values;

namespace MapMaker;

/// <summary>
/// Judges maps by the randomizer's own logic, as the game will, and as Map Rando's randomizer judges its maps: a map
/// passes when a player holding every item, as the Randomizer mod's settings judge them, reaches what finishes the game;
/// when its ship is reached from Mother Brain's room, so that its escape is timed; and when the randomizer's own fill
/// places the items on it in a world proven finishable, within <see cref="Fills"/> tries.
/// </summary>
internal sealed class Judge
{
    /// <summary>The most fills tried on a map for one that gives a finishable world.</summary>
    private const int Fills = 3;

    private readonly Logic _logic;
    private readonly RandomizerSettings _settings;
    private readonly EscapeTimes _escape;
    private readonly Dictionary<string, string> _items;
    private readonly Dictionary<string, ItemGrant> _grants;
    private readonly Holdings _everything;
    private readonly List<ExitRef> _exits;

    public Judge(string modFolder, string assets, RandomizerSettings settings, Scenes scenes)
    {
        _settings = settings;
        _logic = Logic.Read(File.ReadAllText(Path.Combine(modFolder, RandomizerSettings.LogicFile)));
        _escape = EscapeTimes.Read(File.ReadAllText(Path.Combine(modFolder, RandomizerSettings.EscapeFile)));
        _items = scenes.ItemTypes;
        List<string> missing = [.. _logic.ItemPlaces.Where(place => !_items.ContainsKey(place))];
        if (missing.Count > 0)
            throw new InvalidDataException($"No room holds the items the logic places at {string.Join(", ", missing)}.");
        _grants = _items.Values.Distinct(StringComparer.Ordinal).ToDictionary(file => file, file =>
        {
            var data = new ItemTypeData();
            data.Deserialize(File.ReadAllText(Path.Combine(assets, file)));
            return ItemGrant.Of(data);
        }, StringComparer.Ordinal);
        _everything = Holdings.Starting(settings.Starting).With(_items.Values.Select(file => _grants[file]));
        _exits = [.. scenes.Exits.Select(exit => exit.Ref)];
    }

    /// <summary>Whether <paramref name="map"/> passes, its fills drawn from <paramref name="seed"/>; and what it fails by.</summary>
    public (bool Passes, string Verdict) Passes(PoolMap map, int seed)
    {
        Dictionary<ExitRef, ExitRef?> leads = map.LeadsIn(_exits);
        ExitRef? LeadsTo(ExitRef exit) => leads.GetValueOrDefault(exit);
        bool finishes = Traversal.Of(_logic, LeadsTo, _everything, _settings).Finishes;
        int? escapeTime = _escape.Hundredths(LeadsTo, _settings);
        if (!finishes || escapeTime is null)
            return (false, $"finishes {finishes}; escape {(escapeTime is null ? "none" : "timed")}");
        var random = new Random(seed);
        for (int fill = 0; fill < Fills; fill++)
        {
            Dictionary<string, string>? placed = ItemFiller.Fill(_logic, LeadsTo, _items, file => _grants[file], _settings, random, new Budget(_settings.Seconds));
            if (placed is null)
                continue;
            var all = new Dictionary<string, string>(_items, StringComparer.Ordinal);
            foreach ((string place, string type) in placed)
                all[place] = type;
            if (Solver.Rounds(_logic, LeadsTo, all, file => _grants[file], _settings) is not null)
                return (true, "passes");
        }

        return (false, $"no fill of {Fills} gives a finishable world");
    }
}
