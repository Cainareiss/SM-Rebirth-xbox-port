using Engine.Tests;
using Game.Data;
using Game.Enemies;
using Godot;

namespace Game.Tests;

/// <summary>Checks of the music the scenes give a boss's fight to change to, as the cartridge's requests name it.</summary>
public sealed class BossMusicChecks
{
    /// <summary>Ridley's death asks for the elevator's music, as every other boss's does (#4909).</summary>
    [Check]
    public void RidleysDeathChangesToTheElevatorsMusic()
    {
        Ridley ridley = Placed<Ridley>("res://game/rooms/norfair/ridley.tscn", out Node room);
        Expect.Equal(Music.Elevator, ridley.VictoryMusic);
        room.Free();
    }

    /// <summary>The Tourian baby Metroid's set's track 7 is the silent song: the music stops as it lets Samus go (#4910).</summary>
    [Check]
    public void TheBabyMetroidLettingSamusGoStopsTheMusic()
    {
        BabyMetroid baby = Placed<BabyMetroid>("res://game/rooms/tourian/big_boy.tscn", out Node room);
        Expect.Equal(Music.KraidAndPhantoonBattle, baby.AttackMusic);
        Expect.Equal(Music.SilentSong, baby.AfterwardMusic);
        room.Free();
    }

    /// <summary>Samus's theme plays once the baby Metroid dies in Mother Brain's fight (#4911).</summary>
    [Check]
    public void TheBabyMetroidsDeathPlaysSamussTheme()
    {
        MotherBrainBaby baby = ResourceLoader.Load<PackedScene>("res://game/bosses/mother_brain/mother_brain_baby.tscn").Instantiate<MotherBrainBaby>();
        Expect.Equal(Music.SamusTheme, baby.SamusThemeMusic);
        baby.Free();
    }

    /// <summary>The one <typeparamref name="T"/> of the room scene at <paramref name="scene"/>.</summary>
    private static T Placed<T>(string scene, out Node room) where T : Node
    {
        room = ResourceLoader.Load<PackedScene>(scene).Instantiate();
        foreach (Node child in room.GetChildren())
        {
            if (child is T placed)
                return placed;
        }

        throw new InvalidOperationException($"{scene} places no {typeof(T).Name}.");
    }
}
