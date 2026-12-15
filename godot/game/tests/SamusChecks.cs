using Engine.Shared;
using Engine.Tests;
using Game.Data;
using Game.Tests.Glitches;

namespace Game.Tests;

/// <summary>Checks of Samus as her scene and her data file set her up on the engine's player controller.</summary>
public sealed class SamusChecks
{
    [Check]
    public void TheMorphBallSwitchesOnTheLowFormAndTheSpringBallItsJump()
    {
        using GlitchPlay play = InPlay();
        Samus samus = play.Samus;
        Expect.False(samus.MayCrawl);
        Expect.False(samus.MayJumpWhileCrawling);

        samus.Inventory.Grant(Equipment.MorphBall);
        Expect.True(samus.MayCrawl);
        Expect.False(samus.MayJumpWhileCrawling);

        samus.Inventory.Grant(Equipment.SpringBall);
        Expect.True(samus.MayJumpWhileCrawling);

        samus.Inventory.Switch(Equipment.MorphBall, false);
        Expect.False(samus.MayCrawl);
    }

    [Check]
    public void TheEquipmentHerDataNamesIsEquipmentTheGameHas()
    {
        using GlitchPlay play = InPlay();
        foreach (string needed in new[] { play.Samus.Values.CrawlNeeds, play.Samus.Values.JumpWhileCrawlingNeeds })
            Expect.True(needed.Length == 0 || Equipment.All.Contains(needed), needed);
    }

    /// <summary>Samus in play with nothing, her data file read as she entered the room.</summary>
    private static GlitchPlay InPlay() =>
        new(GlitchRoom.Open("samus", 16, 16, (_, row) => row == 14), PixelPosition.FromWhole(128, 203), Facing.Right);
}
