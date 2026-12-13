using Engine.Core;
using Engine.Input;
using Engine.Tests.Input;

namespace Engine.Tests.Core;

/// <summary>Checks that the loop plays whole updates in order, hands control between modes and keeps the session's state.</summary>
public sealed class GameLoopChecks
{
    [Check]
    public void EachStepRunsTheModeOnceAndMovesTheClockOn()
    {
        var loop = new GameLoop();
        loop.StartStandIn(new StandInDefinition { UpdatesBeforeHandOver = 0 }, new ScriptedInputSource());
        var mode = (StandInMode)loop.Session.Mode;

        loop.Step();
        loop.Step();
        loop.Step();

        Expect.Equal(1, mode.TimesEntered);
        Expect.Equal(3, mode.UpdatesRun);
        Expect.True(mode.ClockAtEachUpdate.SequenceEqual([0L, 1L, 2L]));
        Expect.Equal(3L, loop.Session.Clock.Updates);
        loop.Free();
    }

    [Check]
    public void AModeHandsOverToTheModeItNames()
    {
        var loop = new GameLoop();
        loop.StartStandIn(new StandInDefinition { UpdatesBeforeHandOver = 2 }, new ScriptedInputSource());
        GameMode first = loop.Session.Mode;

        loop.Step();
        Expect.True(ReferenceEquals(first, loop.Session.Mode));
        loop.Step();

        var second = (StandInMode)loop.Session.Mode;
        Expect.False(ReferenceEquals(first, second));
        Expect.Equal(1, second.TimesEntered);
        Expect.Equal(0, second.UpdatesRun);
        Expect.Equal(1, loop.Picture.GetChildren().OfType<GameMode>().Count());
        Expect.True(ReferenceEquals(second, loop.Picture.GetChildren().OfType<GameMode>().Single()));

        loop.Step();
        Expect.Equal(1, second.UpdatesRun);
        loop.Free();
    }

    /// <summary>A first mode laid over another brings it on screen with it: the one beneath enters first, and both stay.</summary>
    [Check]
    public void AFirstModeLaidOverAnotherBringsItOnScreen()
    {
        var loop = new GameLoop();
        loop.StartStandIn(new StandInDefinition { FirstLaidOverAnother = true }, new ScriptedInputSource());
        var first = (StandInMode)loop.Session.Mode;
        var beneath = (StandInMode)(first.Keeps ?? throw new CheckFailedException("The first mode keeps no other."));

        Expect.Equal(1, first.TimesEntered);
        Expect.Equal(1, beneath.TimesEntered);
        Expect.True(beneath.EnteredAs < first.EnteredAs, "the mode beneath enters before the one laid over it");
        Expect.True(loop.Picture.GetChildren().OfType<GameMode>().SequenceEqual([beneath, first]), "both are on screen, the one beneath first");
        loop.Free();
    }

    /// <summary>
    /// The rumble an update asks for is felt on the source of the player's actions as that update ends. One asked for while
    /// another is felt takes its place if it is harder, or as hard and longer than what is left; otherwise it is not felt.
    /// </summary>
    [Check]
    public void ARumbleIsFeltOnTheSourceAndAHarderOrLongerOneTakesThePlaceOfTheOneFelt()
    {
        Rumble light10 = new(RumbleStrength.Light, 10), heavy5 = new(RumbleStrength.Heavy, 5), light20 = new(RumbleStrength.Light, 20);
        Rumble light3 = new(RumbleStrength.Light, 3), light9 = new(RumbleStrength.Light, 9), light1 = new(RumbleStrength.Light, 1);
        var source = new ScriptedInputSource();
        var loop = new GameLoop();
        loop.StartStandIn(
            new StandInDefinition
            {
                UpdatesBeforeHandOver = 0,
                // The heavy one, asked for on the 3rd update, is felt through the 7th: the light one on the 4th is not
                // felt, the one on the 8th is. On the 9th, 2 updates are left of that one: 9 is longer, and 1 is not.
                RumblesAsked = new Dictionary<int, Rumble> { [1] = light10, [3] = heavy5, [4] = light20, [8] = light3, [9] = light9, [10] = light1 },
            },
            source);
        source.Session = loop.Session;

        for (int update = 0; update < 12; update++)
            loop.Step();

        Expect.True(
            source.Felt.SequenceEqual([(1L, light10), (3L, heavy5), (8L, light3), (9L, light9)]),
            $"felt {string.Join(", ", source.Felt)}");
        loop.Free();
    }

    /// <summary>With the game's rumbles off, a rumble asked for is not felt, nor felt later once they are on again.</summary>
    [Check]
    public void ARumbleIsNotFeltWhileTheGameHasRumblesOff()
    {
        Rumble heavy5 = new(RumbleStrength.Heavy, 5), light3 = new(RumbleStrength.Light, 3);
        var source = new ScriptedInputSource();
        var definition = new StandInDefinition
        {
            UpdatesBeforeHandOver = 0, Rumbles = false, RumblesAsked = new Dictionary<int, Rumble> { [1] = heavy5, [7] = light3 },
        };
        var loop = new GameLoop();
        loop.StartStandIn(definition, source);
        source.Session = loop.Session;

        for (int update = 0; update < 3; update++)
            loop.Step();
        definition.Rumbles = true;
        for (int update = 3; update < 8; update++)
            loop.Step();

        Expect.True(source.Felt.SequenceEqual([(7L, light3)]), $"felt {string.Join(", ", source.Felt)}");
        loop.Free();
    }

    [Check]
    public void TheModeSeesTheUpdatesInput()
    {
        var loop = new GameLoop();
        loop.StartStandIn(
            new StandInDefinition { UpdatesBeforeHandOver = 0 },
            new ScriptedInputSource([GameAction.Jump], [GameAction.Jump], [], [GameAction.Jump]));
        var mode = (StandInMode)loop.Session.Mode;

        for (int update = 0; update < 4; update++)
            loop.Step();

        Expect.Equal(2, mode.JumpPresses);
        loop.Free();
    }

    [Check]
    public void ASessionKeepsItsOwnProgressAndRandomSequence()
    {
        var first = new GameLoop();
        var second = new GameLoop();
        first.StartStandIn(new StandInDefinition { RandomSeed = 7 }, new ScriptedInputSource());
        second.StartStandIn(new StandInDefinition { RandomSeed = 7 }, new ScriptedInputSource());

        first.Session.Progress.Record("example fact");
        Expect.True(first.Session.Progress.Has("example fact"));
        Expect.False(second.Session.Progress.Has("example fact"));
        Expect.Equal(first.Session.Random.Next(), second.Session.Random.Next());
        first.Free();
        second.Free();
    }

    [Check]
    public void ALoopThatWasNotStartedRefusesToStep()
    {
        var loop = new GameLoop();
        Expect.Throws<InvalidOperationException>(loop.Step);
        loop.Free();
    }
}
