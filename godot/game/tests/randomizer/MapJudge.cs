using Engine.Content;
using Engine.World;
using Engine.World.Objects;
using Game.Randomizer;
using Godot;

namespace Game.Tests.Randomizer;

/// <summary>
/// Judges maps for <c>tools/randomizer/make_maps.py</c> (#4886) by the randomizer's own logic, as the game will, and as
/// Map Rando's randomizer judges its maps: a map passes when a player holding every item, as the Randomizer mod's
/// settings judge them, reaches what finishes the game; when its ship is reached from Mother Brain's room, so that its
/// escape is timed (<see cref="EscapeTimes"/>); and when the randomizer's own fill places the items on
/// it in a world proven finishable, within <see cref="Fills"/> tries. Run headless with the file of candidate maps (as
/// <see cref="MapPool"/> reads them) and the file to write the numbers of those that pass to, after <c>--</c>.
/// </summary>
public partial class MapJudge : Node
{
    /// <summary>The most fills tried on a map for one that gives a finishable world.</summary>
    private const int Fills = 3;

    private static readonly string ModFolder = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "Mods", "randomizer", "1.1.0"));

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
            EscapeTimes escape = EscapeTimes.In(content);
            var candidates = new MapPool();
            candidates.Deserialize(File.ReadAllText(arguments[0]));
            var passed = new List<int>();
            for (int at = 0; at < candidates.Maps.Count; at++)
            {
                // A map whose areas cannot be joined into one, as the pause screen shows a world of MAP (#4928), fails loudly.
                IReadOnlyDictionary<ExitRef, ExitRef?> leads = candidates.Maps[at].LeadsIn(index);
                IReadOnlyDictionary<string, RoomPlace> places = candidates.Maps[at].PlacesOf();
                WorldLayout laid = index.Laid(leads, index.Authored.Items, places, JoinedMap.Offsets(index, leads, places));
                Reached reached = Traversal.Of(logic, laid.LeadsTo, everything, settings);
                int? escapeTime = escape.Hundredths(laid.LeadsTo, settings);
                if (reached.Finishes && escapeTime is not null)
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
                GD.Print($"[map judge] map {at} fails: finishes {reached.Finishes}; escape {(escapeTime is null ? "none" : "timed")}");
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
