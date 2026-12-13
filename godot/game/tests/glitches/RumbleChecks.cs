using Engine.Actors;
using Engine.Input;
using Engine.Shared;
using Engine.Tests;
using Game.Data;

namespace Game.Tests.Glitches;

/// <summary>The explosions the player feels: what each asks to be felt, how hard and for how long.</summary>
public sealed class RumbleChecks
{
    /// <summary>A room of one screen with a floor along row 16 and a wall at column 14.</summary>
    private static GlitchRoom Room { get; } = GlitchRoom.Open("rumble", 16, 32, (column, row) => row == 16 || column == 14);

    /// <summary>A missile's explosion against a wall is felt light, for as long as its burst shows.</summary>
    [Check]
    public void AMissilesExplosionIsFeltLightForAsLongAsItsBurstShows()
    {
        using var play = new GlitchPlay(Room, PixelPosition.FromWhole(128, 235), Facing.Right);
        Rumble felt = FirstFelt(play, Amounts.Missiles);
        Expect.Equal(new Rumble(RumbleStrength.Light, FrameTimeline.Read(play.Room.Content, "samus/shots/missile_burst.json").Updates), felt);
    }

    /// <summary>A super missile's explosion against a wall is felt heavy, for as long as it shakes the room.</summary>
    [Check]
    public void ASuperMissilesExplosionIsFeltHeavyForAsLongAsItShakesTheRoom()
    {
        using var play = new GlitchPlay(Room, PixelPosition.FromWhole(128, 235), Facing.Right);
        Rumble felt = FirstFelt(play, Amounts.SuperMissiles);
        Expect.Equal(new Rumble(RumbleStrength.Heavy, 30), felt);
    }

    /// <summary>A Power Bomb's blast is felt heavy, from the fuse's end, for as long as the blast reaches out.</summary>
    [Check]
    public void APowerBombsBlastIsFeltHeavyForAsLongAsItReachesOut()
    {
        using var play = new GlitchPlay(Room, PixelPosition.FromWhole(128, 235), Facing.Right);
        Samus samus = play.Samus;
        samus.Inventory.Grant(Equipment.MorphBall);
        samus.ChangeState(new CrawlingState());
        samus.Inventory.SetCapacity(Amounts.PowerBombs, 5);
        samus.Inventory.Fill(Amounts.PowerBombs);
        samus.Select(Amounts.PowerBombs);
        play.Step(GameAction.Attack);
        PowerBomb bomb = Descendants(play.Room).OfType<PowerBomb>().Single();
        int laid = 0;
        Rumble? felt = play.Session.Sounds.TakeRumble();
        while (felt is null && laid < 600)
        {
            play.Step();
            laid++;
            felt = play.Session.Sounds.TakeRumble();
        }

        Expect.True(bomb.IsExploding, "the blast is under way as it is felt");
        Expect.Equal(new Rumble(RumbleStrength.Heavy, bomb.Values.BlastReaches.Length), felt);
    }

    /// <summary>Gives her <paramref name="ammunition"/>, chosen, fires it at the wall, and gives the first rumble its explosion asks for.</summary>
    private static Rumble FirstFelt(GlitchPlay play, string ammunition)
    {
        Samus samus = play.Samus;
        samus.Inventory.SetCapacity(ammunition, 10);
        samus.Inventory.Fill(ammunition);
        samus.Select(ammunition);
        play.Step(GameAction.Attack);
        for (int update = 0; update < 120; update++)
        {
            if (play.Session.Sounds.TakeRumble() is { } felt)
                return felt;
            play.Step();
        }

        throw new CheckFailedException($"Nothing was felt within 120 updates of firing {ammunition}.");
    }

    /// <summary>Every node beneath <paramref name="node"/>.</summary>
    private static IEnumerable<Godot.Node> Descendants(Godot.Node node)
    {
        foreach (Godot.Node child in node.GetChildren())
        {
            yield return child;
            foreach (Godot.Node descendant in Descendants(child))
                yield return descendant;
        }
    }
}
