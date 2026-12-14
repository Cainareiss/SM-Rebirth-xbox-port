using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Game.Randomizer;

namespace MapMaker;

/// <summary>
/// Makes the pool of maps the Randomizer's MAP draws from (#4886, #4929), ahead of time, by Map Rando's rules (its map
/// generator, https://github.com/blkerby/map-gen, and its randomizer, https://github.com/blkerby/MapRandomizer): every
/// room of Zebes is laid on one map, a door joined only to a door of its kind it meets there, and the map is then parted
/// into the six areas, each drawn on its own area's map. The maps are written in this game's rooms and exits, read from
/// the room scenes (godot/game/rooms), each room named by its scene's path within that folder (crateria/landing_site),
/// to the newest version of the Randomizer mod's randomizer/maps.json. None of Map Rando's maps is used.
/// </summary>
/// <remarks>
/// <para>As Map Rando's generator lays them: every room of Zebes is free, the Landing Site, Tourian and the escape's rooms
/// with the rest; Ceres, which is no part of Map Rando's maps, stays as it is. A room takes its own cells of the map (its
/// map cells), an elevator its shaft with them. A door is joined to one it meets that faces it, of its kind: across, up
/// and down, or an elevator's, met at the end of its shaft; a fall through sand to the way in below it that it meets; a
/// door that meets none leads nowhere, and the game walls it up. The rooms of this game that are parts of one room of Map
/// Rando's move with it; the Toilet crosses one other room, at a column of it Map Rando allows (toilet_crossings.json, its
/// toilet_crossing_x). The map is no more than 72 cells across and down, and is parted into the six areas by its doors,
/// each area grown from its landmark, each no more than its area's map holds and of 80 to 400 cells.</para>
/// <para>A map is kept as Map Rando's randomizer keeps one: a player holding nothing but what the settings begin with
/// reaches a place an item lies from the ship, and comes back to it (an initially bireachable item location); the
/// escape's way from Mother Brain's room to the ship is there (escape.json); and the randomizer's own logic judges it
/// (<see cref="Judge"/>). The map grows from the Landing Site and is judged as a whole for the item from the ship, as Map
/// Rando judges its maps: no room is laid beside the ship for its item (#4929).</para>
/// <para>A loose judgement of its own sets aside first what cannot pass (<see cref="LooseLogic"/>): it walks the logic as
/// the game does, the flags of the world reached on the way, the doors' locks and the obstacles each room's ways clear
/// with them, every requirement but a technique, a named strat, a runway, a flag, an obstacle or "never" taken as met.</para>
/// <para>The pool only grows within a version of the mod, since the maps already shipped stay in it: a run adds --count
/// new maps after those the file holds, never one it holds already. Its seed is by default the number of maps held, so
/// each run makes new ones. A new version of the mod may begin its pool anew: 1.2.0 did (#4929).</para>
/// <code>dotnet run --project tools/map-maker -c Release -- [--count 50] [--seed N] [--workers N]</code>
/// </remarks>
internal static partial class Program
{
    /// <summary>
    /// The most maps begun for each map asked for, before the run gives up: about 4800 are begun for each map made, with no
    /// room laid beside the ship first for its item.
    /// </summary>
    private const int Tries = 10000;

    /// <summary>The most maps a round of judging is made for.</summary>
    private const int Round = 25;

    /// <summary>Win32 SetErrorMode: keeps Windows from putting up a dialog over a failure.</summary>
    [LibraryImport("kernel32.dll")]
    private static partial uint SetErrorMode(uint errorMode);

    private static int Main(string[] args)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                _ = SetErrorMode(0x0001 | 0x0002 | 0x8000);
            Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;
            return Run(args);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.ToString());
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        int count = 50, workers = Math.Max(1, Environment.ProcessorCount - 4);
        int? seed = null;
        for (int at = 0; at < args.Length; at += 2)
        {
            if (at + 1 >= args.Length)
                throw new ArgumentException($"{args[at]} is given no value.");
            int value = int.Parse(args[at + 1], CultureInfo.InvariantCulture);
            switch (args[at])
            {
                case "--count":
                    count = value;
                    break;
                case "--seed":
                    seed = value;
                    break;
                case "--workers":
                    workers = value;
                    break;
                default:
                    throw new ArgumentException($"{args[at]} is no option: --count, --seed and --workers are.");
            }
        }

        string root = Root();
        string godot = Path.Combine(root, "godot");
        string modFolder = NewestMod(Path.Combine(root, "Mods", "randomizer"));
        string output = Path.Combine(modFolder, RandomizerSettings.MapsFile);
        var watch = Stopwatch.StartNew();
        Scenes scenes = Scenes.Read(godot, Path.Combine(godot, "game", "game_definition.tres"), Path.Combine(root, "tools", "godot-rooms", "legacy-definitions.json"));
        RandomizerSettings settings = RandomizerSettings.Read(File.ReadAllText(Path.Combine(modFolder, RandomizerSettings.File)));
        var logic = new LooseLogic(Path.Combine(modFolder, RandomizerSettings.LogicFile), settings, scenes);
        var escape = new Escape(Path.Combine(modFolder, RandomizerSettings.EscapeFile), settings, scenes);
        var world = new World(scenes, logic, escape, Path.Combine(root, "tools", "randomizer", "toilet_crossings.json"));
        var judge = new Judge(modFolder, Path.Combine(godot, "assets"), settings, scenes);
        List<PoolMap> pool = File.Exists(output) ? MapPool.Read(File.ReadAllText(output)).Maps : [];
        var seen = new HashSet<string>(pool.Select(Key), StringComparer.Ordinal);
        int first = seed ?? pool.Count;
        Console.WriteLine($"{world.Rooms.Count} rooms in {world.Clusters.Count} clusters, {world.Ends.Values.Sum(ends => ends.Count)} ends joined anew, "
            + $"{world.Kept.Count} kept, {world.Follows.Count} following their door; {pool.Count} maps held in {Path.GetRelativePath(root, output)}, "
            + $"seed {first}, {workers} workers; read in {watch.Elapsed.TotalSeconds:F1} s");
        var rng = new Random(first);
        var maps = new List<PoolMap>();
        int tries = 0;
        var failed = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var options = new ParallelOptions { MaxDegreeOfParallelism = workers };
        while (maps.Count < count)
        {
            var candidates = new List<PoolMap>();
            // Twice as many candidates as maps still wanted are judged at once, at most twice a round's, so that a run
            // stopped part way keeps the maps of the rounds it judged.
            while (candidates.Count < 2 * Math.Min(count - maps.Count, Round))
            {
                if (tries >= count * Tries)
                    throw new InvalidOperationException($"Only {maps.Count} maps could be made in {tries} tries ({Counts(failed)}); the pool holds those made before.");
                // Each map's seed is drawn in order, so that the maps made do not hang on which worker makes them.
                int[] seeds = [.. Enumerable.Range(0, workers * 4).Select(_ => rng.Next())];
                tries += seeds.Length;
                var outcomes = new (string Outcome, PoolMap? Map)[seeds.Length];
                Parallel.For(0, seeds.Length, options, at => outcomes[at] = Attempt(world, seeds[at]));
                foreach ((string outcome, PoolMap? map) in outcomes)
                {
                    failed[outcome] = failed.GetValueOrDefault(outcome) + 1;
                    if (map is not null && seen.Add(Key(map)))
                        candidates.Add(map);
                }

                Console.WriteLine($"{tries} tries: {Counts(failed)}; {candidates.Count} candidates; {watch.Elapsed.TotalSeconds:F0} s");
            }

            var verdicts = new ConcurrentDictionary<int, (bool Passes, string Verdict)>();
            Parallel.For(0, candidates.Count, options, at => verdicts[at] = judge.Passes(candidates[at], at));
            List<int> passed = [.. Enumerable.Range(0, candidates.Count).Where(at => verdicts[at].Passes)];
            foreach (int at in Enumerable.Range(0, candidates.Count).Where(at => !verdicts[at].Passes))
                Console.WriteLine($"[judge] candidate {at} fails: {verdicts[at].Verdict}");
            Console.WriteLine($"{passed.Count} of {candidates.Count} candidates pass the judge");
            maps.AddRange(passed.Take(count - maps.Count).Select(at => candidates[at]));
            // Written as each round is judged, so that a run stopped part way keeps the maps it made.
            Write(output, [.. pool, .. maps]);
            Console.WriteLine($"{maps.Count} of {count} maps made; {pool.Count + maps.Count} in the pool; {watch.Elapsed.TotalSeconds:F0} s");
        }

        Console.WriteLine($"{maps.Count} maps added in {tries} tries to the {pool.Count} held: {pool.Count + maps.Count} in "
            + $"{Path.GetRelativePath(root, output)} ({new FileInfo(output).Length / 1024} KiB), in {watch.Elapsed.TotalSeconds:F0} s");
        return 0;
    }

    /// <summary>One map begun from <paramref name="seed"/>: what it failed by, or "made" and the map written.</summary>
    private static (string Outcome, PoolMap? Map) Attempt(World world, int seed)
    {
        var layout = new Layout(world, new Random(seed));
        if (!layout.Grow())
            return ("grow", null);
        if (!layout.AreasLargeEnough())
            return ("areas", null);
        int[] leads = layout.Leads();
        if (!world.Logic.Reached(leads).Finishes)
            return ("unfinishable", null);
        if (!world.Logic.ReachesAnItemAndBack(leads))
            return ("item from the ship", null);
        if (!world.Escape.Reached(leads))
            return ("escape", null);
        return ("made", layout.Written());
    }

    private static string Counts(SortedDictionary<string, int> failed) => string.Join(", ", failed.Select(pair => $"{pair.Key} {pair.Value}"));

    /// <summary>What tells two maps apart: the map written, its places and leads each in order.</summary>
    private static string Key(PoolMap map)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
            WriteMap(writer, map, sorted: true);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Write(string output, List<PoolMap> maps)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        string temporary = output + ".writing";
        using (var stream = File.Create(temporary))
        {
            using (var writer = new Utf8JsonWriter(stream))
            {
                writer.WriteStartObject();
                writer.WriteStartArray("maps");
                foreach (PoolMap map in maps)
                    WriteMap(writer, map, sorted: false);
                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            stream.WriteByte((byte)'\n');
        }

        File.Move(temporary, output, overwrite: true);
    }

    private static void WriteMap(Utf8JsonWriter writer, PoolMap map, bool sorted)
    {
        writer.WriteStartObject();
        foreach ((string name, Dictionary<string, string> values) in new[] { ("places", map.Places), ("leads", map.Leads) })
        {
            writer.WriteStartObject(name);
            IEnumerable<KeyValuePair<string, string>> pairs = sorted ? values.OrderBy(pair => pair.Key, StringComparer.Ordinal) : values;
            foreach ((string key, string value) in pairs)
                writer.WriteString(key, value);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    /// <summary>The repository: the folder above this program that holds the game's definition.</summary>
    private static string Root()
    {
        for (string? folder = AppContext.BaseDirectory; folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (File.Exists(Path.Combine(folder, "godot", "game", "game_definition.tres")))
                return folder;
        }

        throw new InvalidOperationException($"No folder above {AppContext.BaseDirectory} holds godot/game/game_definition.tres.");
    }

    /// <summary>The newest version of the Randomizer mod in <paramref name="versions"/>, by its version number.</summary>
    private static string NewestMod(string versions) =>
        Directory.GetDirectories(versions).OrderByDescending(folder => Version.Parse(Path.GetFileName(folder))).First();
}
