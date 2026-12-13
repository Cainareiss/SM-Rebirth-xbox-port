using Engine.Content;
using Engine.World;
using Engine.World.Objects;
using Game.Randomizer;
using Godot;

namespace Game.Tests.Randomizer;

/// <summary>
/// Judges maps for <c>tools/randomizer/make_maps.py</c> (#4886) by the randomizer's own logic, as the game will: a map
/// passes when a player holding every item, as the Randomizer mod's settings judge them, reaches every room of the
/// logic, every place an item lies that they reach in the authored world, and what finishes the game, as
/// <see cref="WorldRandomizer"/> asks of a world laid out anew; and when the randomizer's own fill places the items on
/// it in a world proven finishable, within <see cref="Fills"/> tries. Run headless with the file of candidate maps (as
/// <see cref="MapPool"/> reads them) and the file to write the numbers of those that pass to, after <c>--</c>.
/// </summary>
public partial class MapJudge : Node
{
    /// <summary>The most fills tried on a map for one that gives a finishable world.</summary>
    private const int Fills = 3;

    private static readonly string ModFolder = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "Mods", "randomizer", "1.0.0"));

    /// <summary>Whether a fill of the items on the world <paramref name="laid"/>, of <see cref="Fills"/> tries, gives one proven finishable.</summary>
    private static bool Fillable(Logic logic, WorldLayout laid, WorldIndex index, Func<string, ItemType> typeOf, RandomizerSettings settings, int seed)
    {
        var random = new Random(seed);
        for (int fill = 0; fill < Fills; fill++)
        {
            Dictionary<string, string>? items = ItemFiller.Fill(logic, laid.LeadsTo, index.ItemTypes, typeOf, settings, random, new Budget(settings.Seconds));
            if (items is null)
                continue;
            var all = new Dictionary<string, string>(index.ItemTypes, StringComparer.Ordinal);
            foreach ((string place, string type) in items)
                all[place] = type;
            if (Solver.Rounds(logic, laid.LeadsTo, all, typeOf, settings) is not null)
                return true;
        }

        return false;
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        try
        {
            string[] arguments = OS.GetCmdlineUserArgs();
            if (arguments.Length != 2)
                throw new ArgumentException("The map judge is given the file of candidate maps and the file to write its verdict to.");
            var content = new ContentLibrary(ContentLibrary.ProjectFolder);
            content.LayOver([ModFolder]);
            WorldIndex index = WorldIndex.Of(ProjectDefinition.Loaded, content);
            RandomizerSettings settings = RandomizerSettings.In(content);
            Logic logic = Logic.In(content);
            Dictionary<string, ItemType> types = index.ItemTypes.Values.Distinct(StringComparer.Ordinal)
                .ToDictionary(file => file, file => ItemType.Read(content, file), StringComparer.Ordinal);
            Holdings everything = Holdings.Starting(settings.Starting).With(index.ItemTypes.Values.Select(file => types[file]));
            IReadOnlySet<string> reachedAuthored = Traversal.Of(logic, index.Authored.LeadsTo, everything, settings).Places;
            var candidates = new MapPool();
            candidates.Deserialize(File.ReadAllText(arguments[0]));
            var passed = new List<int>();
            for (int at = 0; at < candidates.Maps.Count; at++)
            {
                WorldLayout laid = index.Laid(candidates.Maps[at].LeadsIn(index), index.Authored.Items, candidates.Maps[at].PlacesOf());
                Reached reached = Traversal.Of(logic, laid.LeadsTo, everything, settings);
                if (reached.Finishes && reached.Rooms.Count == logic.Rooms.Count && reachedAuthored.IsSubsetOf(reached.Places))
                {
                    if (Fillable(logic, laid, index, file => types[file], settings, at))
                    {
                        passed.Add(at);
                    }
                    else
                    {
                        Reached bare = Traversal.Of(logic, laid.LeadsTo, Holdings.Starting(settings.Starting), settings);
                        GD.Print($"[map judge] map {at} fails: no fill of {Fills} gives a finishable world; holding nothing reaches "
                            + $"{bare.Places.Count} places in {bare.Rooms.Count} rooms ({string.Join(", ", bare.Rooms.Select(room => logic.Rooms[room].Scene.Split('/')[^1]))})");
                    }

                    continue;
                }

                // What a map fails by is said, so that the generator's own judgement can be brought nearer the game's.
                IEnumerable<string> rooms = Enumerable.Range(0, logic.Rooms.Count).Where(room => !reached.Rooms.Contains(room)).Select(room => logic.Rooms[room].Scene);
                GD.Print($"[map judge] map {at} fails: finishes {reached.Finishes}; rooms not reached: {string.Join(", ", rooms)}; "
                    + $"places not reached: {string.Join(", ", reachedAuthored.Except(reached.Places))}");
            }

            File.WriteAllText(arguments[1], "[" + string.Join(",", passed) + "]\n");
            GD.Print($"[map judge] {passed.Count} of {candidates.Maps.Count} maps pass");
            GetTree().Quit(0);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.ToString());
            GetTree().Quit(1);
        }
    }
}
