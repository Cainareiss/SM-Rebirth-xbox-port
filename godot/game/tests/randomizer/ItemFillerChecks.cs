using Engine.Content;
using Engine.Shared;
using Engine.Tests;
using Engine.World;
using Game.Randomizer;
using Godot;

namespace Game.Tests.Randomizer;

/// <summary>Checks of how a randomized world's items are placed (#5009): by Map Rando's rules, with its default settings.</summary>
public sealed class ItemFillerChecks
{
    /// <summary>
    /// The first worlds made over the maps of the pool, each with its doors dealt, are whole: every item of the world placed
    /// once, and the game finished by a player taking what they come to. Most tries are thrown away, as Map Rando throws its own:
    /// some one in twenty is made.
    /// </summary>
    [Check]
    public void WorldsOfMapAreFilledWholeAndFinishable()
    {
        var content = new ContentLibrary(ContentLibrary.ProjectFolder);
        content.LayOver([Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "Mods", "randomizer", "1.5.0"))]);
        WorldIndex index = WorldIndex.Of(ProjectDefinition.Loaded, content);
        Dictionary<string, ItemGrant> types = RandomizerFiles.Grants(content, index);
        RandomizerSettings settings = RandomizerFiles.Settings(content);
        Logic logic = RandomizerFiles.Logic(content);
        DoorRules rules = DoorHeads.Rules(index);
        int made = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        List<PoolMap> maps = RandomizerFiles.Maps(content).Maps;
        const int wanted = 3;
        int tried = 0;
        for (int at = 0; at < maps.Count && made < wanted; at++, tried++)
        {
            var random = new Random(at);
            Dictionary<ExitRef, ExitRef?> leads = maps[at].LeadsIn(index.Exits.Select(exit => exit.Ref));
            ExitRef? LeadsTo(ExitRef exit) => leads.TryGetValue(exit, out ExitRef? to) ? to : null;
            var world = new LogicWorld(logic, LeadsTo, rules.Deal(LeadsTo, settings.DoorCounts(), random));
            if (ItemFiller.Fill(world, index.ItemTypes, file => types[file], settings, random, new Budget(settings.Seconds)) is not { } laid)
                continue;
            made++;
            Expect.Equal(string.Join(",", logic.ItemPlaces.Select(place => index.ItemTypes[place]).Order(StringComparer.Ordinal)), string.Join(",", laid.Values.Order(StringComparer.Ordinal)));
            Expect.True(Solver.Rounds(world, laid, file => types[file], settings) is not null, $"the world of map {at} is finishable");
        }

        GD.Print($"{made} of {tried} worlds filled, in {clock.Elapsed.TotalSeconds:F1} s");
        Expect.Equal(wanted, made);
    }
}
