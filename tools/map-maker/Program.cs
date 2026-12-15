using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Game.Randomizer;
using TorchSharp;
using static TorchSharp.torch;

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
/// <para>Map Rando's own trained model chooses each room (<see cref="Generator"/>), on the graphics card. The rules are its
/// generator's (<see cref="Layout"/>), no more and no fewer, and a map is kept as its
/// generator keeps one: every room laid on a map of 72 cells by 72, every door joined to one of its kind facing it, every
/// way through sand among them, every way that a room of several parts lacks given by the map round it, the Toilet crossing one
/// room, the six areas each joined together, of 80 to 400 cells, with its landmark and one map station. Ceres, which is no
/// part of Map Rando's maps, stays as it is. Whether a world on a map can be finished is judged as the world is made, its
/// doors dealt and its items placed, as Map Rando's randomizer judges it, and not here.</para>
/// <para>The pool only grows within a version of the mod, since the maps already shipped stay in it: a run adds --count
/// new maps after those the file holds, never one it holds already. A run makes the pool in a file of its own, making/maps.json
/// beside this, which Git ignores, and puts it in the mod whole as it ends; one stopped part way leaves it there, and the next
/// goes on from it. Its seed is by default the number of maps held, so each run makes new ones. A new version of the mod may
/// begin its pool anew, with its file taken away and a --seed no version's pool was begun with: 1.2.0 did, 1.4.0 (0) and
/// 1.5.0 (5004).</para>
/// <code>dotnet run --project tools/map-maker -c Release -- [--count 50] [--seed N] [--device cuda|cpu]</code>
/// </remarks>
internal static partial class Program
{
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
        int count = 50;
        int? seed = null;
        Device device = CUDA;
        for (int at = 0; at < args.Length; at += 2)
        {
            if (at + 1 >= args.Length)
                throw new ArgumentException($"{args[at]} is given no value.");
            switch (args[at])
            {
                case "--count":
                    count = int.Parse(args[at + 1], CultureInfo.InvariantCulture);
                    break;
                case "--seed":
                    seed = int.Parse(args[at + 1], CultureInfo.InvariantCulture);
                    break;
                case "--device":
                    device = torch.device(args[at + 1]);
                    break;
                default:
                    throw new ArgumentException($"{args[at]} is no option: --count, --seed and --device are.");
            }
        }

        string root = Root();
        string godot = Path.Combine(root, "godot");
        string modFolder = NewestMod(Path.Combine(root, "Mods", "randomizer"));
        string output = Path.Combine(modFolder, RandomizerSettings.MapsFile), making = Path.Combine(root, "tools", "map-maker", "making", "maps.json");
        var watch = Stopwatch.StartNew();
        ModelFiles files = ModelFiles.In(Path.Combine(root, "tools", "map-maker", "model"));
        Scenes scenes = Scenes.Read(godot, Path.Combine(godot, "game", "game_definition.tres"), Path.Combine(root, "tools", "godot-rooms", "legacy-definitions.json"));
        var world = new World(scenes, files.Rooms, LogicNames(Path.Combine(modFolder, "randomizer", "logic.json")));
        var graph = new StartGraph(files.StartWays, world, files.Rooms);
        string held = File.Exists(making) ? making : output;
        List<PoolMap> pool = File.Exists(held) ? MapPool.Read(File.ReadAllText(held)).Maps : [];
        var seen = new HashSet<string>(pool.Select(Key), StringComparer.Ordinal);
        int first = seed ?? pool.Count;
        set_grad_enabled(false);
        Generator generator;
        using (var weights = new Weights(files.Weights, device))
            generator = new Generator(world, graph, weights, device, AtOnce, first);
        Console.WriteLine($"{world.Pieces.Length} rooms with {world.Ends.Length} ends to join, {world.Missing.Length} ways to give round them; "
            + $"{pool.Count} maps held in {Path.GetRelativePath(root, held)}, seed {first}, {AtOnce} maps at once on {device}; read in {watch.Elapsed.TotalSeconds:F1} s");

        // The pool is written with each map as it is made, so that a run stopped part way keeps those it made and the next goes
        // on from them. It is made apart from the mod, whose file others read meanwhile, and put there whole at the end.
        var maps = new List<PoolMap>();
        long tries = 0, laid = 0, open = 0, steps = 0;
        while (maps.Count < count)
        {
            steps++;
            foreach ((int rooms, int ends, PoolMap? map) in generator.Step())
            {
                (tries, laid, open) = (tries + 1, laid + rooms, open + ends);
                if (map is null || maps.Count >= count || !seen.Add(Key(map)))
                    continue;
                maps.Add(map);
                Write(making, [.. pool, .. maps]);
                Console.WriteLine($"{maps.Count} of {count} maps made, of {tries} tries; {watch.Elapsed.TotalSeconds:F0} s");
            }

            if (steps % 50 == 0)
            {
                string ended = tries == 0 ? "none ended yet" : $"{tries} tries ended, with {laid / (double)tries:F1} of {world.Pieces.Length} rooms laid and {open / (double)tries:F1} ends open on average";
                Console.WriteLine($"{steps} rooms laid of each; {ended}; {maps.Count} maps; {watch.Elapsed.TotalSeconds:F0} s");
            }
        }

        File.Move(making, output, overwrite: true);
        Console.WriteLine($"{maps.Count} maps added to the {pool.Count} held: {pool.Count + maps.Count} in "
            + $"{Path.GetRelativePath(root, output)} ({new FileInfo(output).Length / 1024} KiB), in {watch.Elapsed.TotalSeconds:F0} s");
        return 0;
    }

    /// <summary>How many maps are laid at once, as many as Map Rando's own server lays (configs/zebes_serving_gpu.json).</summary>
    private const int AtOnce = 128;

    /// <summary>Each room's name in the randomizer's logic, by its scene.</summary>
    private static Dictionary<string, string> LogicNames(string logicFile)
    {
        using JsonDocument logic = JsonDocument.Parse(File.ReadAllText(logicFile));
        return logic.RootElement.GetProperty("rooms").EnumerateObject().ToDictionary(room => room.Name, room => room.Value.GetProperty("name").GetString()!, StringComparer.Ordinal);
    }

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
                writer.WriteStartObject("shapes");
                foreach ((string room, string written) in RoomShapes.Written())
                    writer.WriteString(room, written);
                writer.WriteEndObject();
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
