using Engine.Content;
using Engine.Tests;
using Engine.World;
using Engine.World.Objects;
using Game.Randomizer;
using Godot;

namespace Game.Tests.Randomizer;

/// <summary>
/// Checks of the randomizer, with the repository's Randomizer mod laid over the game's assets: its logic reads, the
/// authored world can be finished by it, and the worlds it makes are finishable and keep the world's own items.
/// </summary>
public sealed class RandomizerChecks
{
    private static readonly string ModFolder = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "Mods", "randomizer", "1.0.0"));

    [Check]
    public void TheModGivesTheRandomizerAndTheGameAloneDoesNot()
    {
        var content = new ContentLibrary(ContentLibrary.ProjectFolder);
        Expect.False(RandomizerSettings.AreIn(content));
        content.LayOver([ModFolder]);
        Expect.True(RandomizerSettings.AreIn(content));
    }

    /// <summary>
    /// Holding every item, a player the settings judge reaches every room of the logic and what finishes the game: the
    /// ground an assumed fill stands on. (Holding nothing, the authored world is not finishable by the logic's
    /// techniques, as Map Rando's Basic counts on none that beat Spore Spawn with missiles.)
    /// </summary>
    [Check]
    public void HoldingEveryItemThePlayerReachesEveryRoomAndTheEnd()
    {
        (RandomizerSettings settings, Logic logic, WorldIndex index, Func<string, ItemType> typeOf) = Randomizer();
        Holdings everything = Holdings.Starting(settings.Starting).With(index.ItemTypes.Values.Select(typeOf));
        Reached reached = Traversal.Of(logic, exit => index.Authored.LeadsTo(exit), everything, settings);
        Expect.True(reached.Finishes, "the end is reached");
        Expect.Equal(logic.Rooms.Count, reached.Rooms.Count);
    }

    [Check]
    public void AWorldOfItemsPlacedAnewIsFinishableAndHoldsTheWorldsOwnItems()
    {
        (RandomizerSettings settings, Logic logic, WorldIndex index, Func<string, ItemType> typeOf) = Randomizer();
        Generation made = WorldRandomizer.Generate(new Features(Items: true, Areas: false), settings, logic, index, typeOf, seed: 1);
        WorldLayout layout = made.Layout ?? throw new CheckFailedException("No world of items placed anew was made.");
        Expect.Equal(string.Join(",", index.ItemTypes.Values.Order(StringComparer.Ordinal)), string.Join(",", layout.Items.Values.Order(StringComparer.Ordinal)));
        Expect.True(layout.Items.Any(item => index.ItemTypes[item.Key] != item.Value), "some item lies elsewhere");
        Expect.True(index.Exits.All(exit => layout.LeadsTo(exit.Ref) == exit.LeadsTo), "every door leads as authored");
        Expect.True(Solver.Rounds(logic, layout.LeadsTo, layout.Items, typeOf, settings) is not null, "the world is finishable");
    }

    /// <summary>
    /// The doors between areas shuffled, with the items placed anew: each door between areas leads both ways to another
    /// of its kind facing the other way, none of an area kept as it is, and the world is finishable. (With the items as
    /// authored, the logic's techniques cannot finish the world, as above.)
    /// </summary>
    [Check]
    public void AWorldOfAreasJoinsEachDoorBetweenAreasToAnotherOfItsKindBothWays()
    {
        (RandomizerSettings settings, Logic logic, WorldIndex index, Func<string, ItemType> typeOf) = Randomizer();
        Generation made = WorldRandomizer.Generate(new Features(Items: true, Areas: true), settings, logic, index, typeOf, seed: 2);
        WorldLayout layout = made.Layout ?? throw new CheckFailedException("No world of shuffled areas was made.");
        List<AuthoredDoor> moved = [.. index.Exits.OfType<AuthoredDoor>().Where(door => layout.LeadsTo(door.Ref) != door.LeadsTo && door.LeadsTo is { } to && index.Exit(to).LeadsTo == door.Ref)];
        Expect.True(moved.Count > 0, "some door between areas leads elsewhere");
        foreach (AuthoredDoor door in moved)
        {
            var to = (AuthoredDoor)index.Exit(layout.LeadsTo(door.Ref) ?? throw new CheckFailedException($"{door.Ref} leads nowhere."));
            Expect.Equal<ExitRef?>(door.Ref, layout.LeadsTo(to.Ref));
            Expect.True(Opposite(door.Travel) == to.Travel, $"{door.Ref} meets {to.Ref}, which faces the other way");
            Expect.False(settings.KeptAreas.Contains(index.AreaOf(door.Ref.Room)), $"{door.Ref} is of an area kept as it is");
        }

        Expect.True(Solver.Rounds(logic, layout.LeadsTo, layout.Items, typeOf, settings) is not null, "the world is finishable");
    }

    private static Door.Way Opposite(Door.Way way) => way switch
    {
        Door.Way.Right => Door.Way.Left,
        Door.Way.Left => Door.Way.Right,
        Door.Way.Down => Door.Way.Up,
        _ => Door.Way.Down,
    };

    private static (RandomizerSettings Settings, Logic Logic, WorldIndex Index, Func<string, ItemType> TypeOf) Randomizer()
    {
        var content = new ContentLibrary(ContentLibrary.ProjectFolder);
        content.LayOver([ModFolder]);
        WorldIndex index = WorldIndex.Of(ProjectDefinition.Loaded, content);
        Dictionary<string, ItemType> types = index.ItemTypes.Values.Distinct(StringComparer.Ordinal)
            .ToDictionary(file => file, file => ItemType.Read(content, file), StringComparer.Ordinal);
        return (RandomizerSettings.In(content), Logic.In(content), index, file => types[file]);
    }
}
