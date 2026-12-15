using Engine.Actors;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Tests;
using Engine.World.Objects;
using Game.Data;
using Godot;

namespace Game.Tests.Glitches;

/// <summary>
/// The Super Metroid Redux mod's One-Shot Doors (#4891): a red door opens with one missile, as Redux's base patch has
/// it, where the cartridge's takes five; nothing of it but the red door caps' data.
/// </summary>
public sealed class ReduxDoorChecks
{
    /// <summary>
    /// One missile opens a red door, shot from either side, with One-Shot Doors on; without it, the door stays shut until
    /// the fifth.
    /// </summary>
    [Check]
    public void OneMissileOpensARedDoorWithOneShotDoorsOnAndFiveWithout()
    {
        foreach (Facing facing in (Facing[])[Facing.Right, Facing.Left])
        {
            Expect.Equal(1, MissilesToOpen(new ProjectMod("redux", "one_shot_doors"), facing), $"shot facing {facing}, One-Shot Doors on");
            Expect.Equal(5, MissilesToOpen(new ProjectMod("redux", "physics"), facing), $"shot facing {facing}, One-Shot Doors off");
        }
    }

    /// <summary>
    /// How many missiles, fired one at a time by Samus facing <paramref name="facing"/> at the red door cap that faces her,
    /// open it, with <paramref name="mod"/> laid.
    /// </summary>
    private static int MissilesToOpen(ProjectMod mod, Facing facing)
    {
        bool right = facing == Facing.Right;
        GlitchRoom room = GlitchRoom.Open("redux_red_door", 32, 16, (_, row) => row >= 12) with
        {
            Furnishing = () =>
            {
                var cap = ResourceLoader.Load<PackedScene>("res://game/objects/door_cap/door_cap.tscn").Instantiate<Barrier>();
                cap.Name = "Cap";
                cap.Set("DataFile", right ? "objects/door_cap_red_left.json" : "objects/door_cap_red_right.json");
                cap.Position = PixelPosition.FromWhole(240, 128);
                return [cap];
            },
        };
        using var play = new GlitchPlay(room, PixelPosition.FromWhole(right ? 100 : 380, 171), facing, projectMods: [mod], tasSync: false);
        Samus samus = play.Samus;
        samus.Inventory.SetCapacity(Amounts.Missiles, 10);
        samus.Inventory.Fill(Amounts.Missiles);
        play.Step(Actions.ItemSelect);
        play.Step();
        Expect.Equal("missiles", samus.Selected, "the missiles are selected");
        var door = play.Room.GetNode<Barrier>("Cap");
        for (int fired = 1; fired <= 6; fired++)
        {
            play.Step(GameAction.Attack);
            for (int update = 0; update < 40 && !door.IsOpen; update++)
                play.Step();
            if (door.IsOpen)
                return fired;
        }

        throw new CheckFailedException("Six missiles did not open the red door.");
    }
}
