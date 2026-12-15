using Engine.Shared;
using Engine.Tests;
using Engine.World;
using Engine.World.Objects;
using Game.Randomizer;

namespace Game.Tests.Randomizer;

/// <summary>
/// Checks of the grey doors of the rooms a boss or a room's enemies hold shut, as a randomizer game has them (#5007):
/// Map Rando's, which stand open until the fight begins.
/// </summary>
public sealed class GreyDoorChecks
{
    /// <summary>
    /// Come in by any door of a room whose fight has not begun, Samus finds each of its grey doors standing open, and
    /// the two that are grey in a randomizer game alone among them.
    /// </summary>
    [Check]
    public void EveryGreyDoorStandsOpenUntilTheFightBegins()
    {
        var found = new List<string>();
        foreach ((string name, int doors) in new[]
        {
            ("brinstar/kraid", 2), ("brinstar/mini_kraid", 2), ("brinstar/spore_spawn", 1), ("crateria/bomb_torizo", 1), ("maridia/botwoon", 1),
            ("maridia/draygon", 2), ("maridia/plasma", 1), ("norfair/crocomire", 1), ("norfair/golden_torizo", 1), ("norfair/metal_pirates", 2),
            ("norfair/ridley", 2), ("wrecked_ship/phantoon", 1),
        })
        {
            using Glitches.GlitchPlay play = Begun(name, randomized: true);
            foreach (Barrier door in GreyDoors(play.Room))
            {
                play.RestartThrough(door.ClosesBehindEntry, Facing.Right);
                play.Steps(50);
                // One in the floor she comes up through lets her fall back out, which it does only open.
                if (play.Session.Mode is not Engine.Core.PlayingMode)
                    break;
                List<Barrier> grey = GreyDoors(play.Room);
                if (grey.Count != doors || grey.Any(each => !each.IsOpen))
                    found.Add($"{name} from {play.Room.Entry!.EntryPoint}: {string.Join(", ", grey.Select(each => $"{each.ClosesBehindEntry} {(each.IsOpen ? "open" : "shut")}"))}");
            }
        }

        Expect.Equal("", string.Join("; ", found));
    }

    /// <summary>Kraid first hurt, his room's doors shut and are held shut, but not on Samus while she stands in one.</summary>
    [Check]
    public void TheDoorsShutOnceTheBossIsHurtAndSamusIsClearOfThem()
    {
        using Glitches.GlitchPlay play = Begun("brinstar/kraid", randomized: true);
        play.RestartThrough("ToKraidEyeDoor", Facing.Right);
        play.Steps(10);
        Barrier behind = GreyDoors(play.Room).Single(door => door.ClosesBehindEntry == "ToKraidEyeDoor");
        PixelPosition clear = play.Samus.Position;
        PixelPosition inDoorway = new(Pixels.FromWhole(34), clear.Y);
        play.Samus.Position = inDoorway;
        play.Room.MarkHurt("Kraid");
        play.Steps(60);
        Expect.True(behind.IsOpen, "it waits for Samus, who stands in it");
        play.Samus.Position = clear;
        play.Steps(60);
        Expect.True(GreyDoors(play.Room).All(door => door.IsSealed), "the doors are held shut");
    }

    /// <summary>In a game without the randomizer the doors are the cartridge's, which shut behind her.</summary>
    [Check]
    public void WithoutTheRandomizerTheDoorsShutBehindSamus()
    {
        using Glitches.GlitchPlay play = Begun("brinstar/kraid", randomized: false);
        play.RestartThrough("ToKraidEyeDoor", Facing.Right);
        play.Steps(90);
        Expect.True(GreyDoors(play.Room).All(door => door.IsSealed), "the doors are held shut");
        using Glitches.GlitchPlay spores = Begun("brinstar/spore_spawn", randomized: false);
        Expect.Equal(0, GreyDoors(spores.Room).Count);
    }

    private static Glitches.GlitchPlay Begun(string name, bool randomized)
    {
        var play = new Glitches.GlitchPlay(PoolMap.SceneOf(name), PixelPosition.FromWhole(128, 128), Facing.Right);
        if (randomized)
        {
            play.Session.Progress.Record(Data.StoryEvents.AllItemsSpawn);
            play.Restart(PixelPosition.FromWhole(128, 128), Facing.Right);
        }

        return play;
    }

    private static List<Barrier> GreyDoors(Room room) =>
        [.. room.GetChildren().OfType<Barrier>().Where(barrier => barrier.DataFile.StartsWith("objects/door_cap_grey", StringComparison.Ordinal))];
}
