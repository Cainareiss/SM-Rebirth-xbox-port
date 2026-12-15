using Engine.Content;
using Engine.Shared;
using Engine.Tests;
using Game.Randomizer;
using Godot;

namespace Game.Tests.Randomizer;

/// <summary>
/// Checks that the randomizer's logic carries what a player has spent along a way, there and back, as Map Rando's does
/// (#5008): on a room made up for it, with 99 energy to begin with, at EASY, where each update of heat takes one.
/// </summary>
public sealed class TraversalChecks
{
    /// <summary>One hot way is crossed, and two that each take less than she has but together more are not.</summary>
    [Check]
    public void HazardsOnAWayAddUp()
    {
        Expect.Equal("kept", Item("""{ "heat": 60 }""", "\"free\"", "\"free\""));
        Expect.Equal("none", Item("""{ "heat": 60 }""", """{ "heat": 60 }""", "\"free\""));
        Expect.Equal("kept", Item("""{ "heat": 49 }""", """{ "heat": 49 }""", "\"free\""));
        Expect.Equal("none", Item("""{ "heat": 49 }""", """{ "heat": 50 }""", "\"free\""));
    }

    /// <summary>The way back is paid from what the way there leaves: an item she can take and not come back with lies where she is trapped.</summary>
    [Check]
    public void TheWayBackIsPaidFromWhatTheWayThereLeaves()
    {
        Expect.Equal("kept", Item("""{ "heat": 49 }""", "\"free\"", """{ "heat": 49 }"""));
        Expect.Equal("trapped", Item("""{ "heat": 49 }""", "\"free\"", """{ "heat": 50 }"""));
    }

    /// <summary>What refills her on the way is hers to spend again, there and back.</summary>
    [Check]
    public void ARefillOnTheWayIsSpentAgain()
    {
        const string hotThenFull = """{ "and": [{ "heat": 90 }, { "refill": ["energy", 9999] }] }""";
        Expect.Equal("kept", Item(hotThenFull, """{ "heat": 45 }""", """{ "heat": 45 }"""));
        Expect.Equal("trapped", Item(hotThenFull, """{ "heat": 60 }""", """{ "heat": 60 }"""));
    }

    /// <summary>Farming in the room an item lies in gives back what the way there took.</summary>
    [Check]
    public void FarmingGivesBackWhatTheWayTook() =>
        Expect.Equal("kept", Item("""{ "heat": 90 }""", "\"free\"", """{ "heat": 90 }""", """, { "from": "2", "to": "2", "requires": { "cycle_plain": 120 }, "drops": [[1, 0, 1, 0, 0, 0, 0]] }"""));

    /// <summary>What becomes of the item at the end of a way through the made-up room: "kept", "trapped", or "none" for one not come to.</summary>
    private static string Item(string there, string on, string back, string more = "")
    {
        const string room = "res://game/rooms/crateria/landing_site.tscn";
        Logic logic = Logic.Read($$"""
            { "start": { "room": "{{room}}", "node": "1" }, "goal": "never", "rooms": { "{{room}}": {
              "name": "Made up", "doors": {}, "items": { "3": "it" }, "obstacles": [], "links": [
                { "from": "1", "to": "2", "requires": {{there}} }, { "from": "2", "to": "3", "requires": {{on}} },
                { "from": "3", "to": "1", "requires": {{back}} }{{more}} ] } } }
            """);
        var content = new ContentLibrary(ContentLibrary.ProjectFolder);
        content.LayOver([Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "Mods", "randomizer", "1.5.0"))]);
        RandomizerSettings settings = RandomizerFiles.Settings(content);
        Reached reached = Traversal.Of(new LogicWorld(logic, static _ => (ExitRef?)null), Holdings.Starting(settings), settings);
        return reached.Places.Contains("it") ? "kept" : reached.Trapped.Contains("it") ? "trapped" : "none";
    }
}
