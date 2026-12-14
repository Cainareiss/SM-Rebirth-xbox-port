using Engine.World;

namespace Game.Randomizer;

/// <summary>
/// The ways into a room through sand from above that a world of MAP clamps Samus's place across, as Map Rando does
/// (#4948): a sand fall joined to another room's than the cartridge's lets her through at her place within her screen,
/// which may lie in the rock beside the shaft she falls into. Map Rando's <c>clamp_samus_position</c>
/// (<c>rust/maprando/src/patch.rs</c>) gives each of its ten sand entries the least and most X Samus may arrive at, and its
/// door ASM (<c>patches/src/sand_clamp.asm</c>, <c>clamp_sand</c>) clamps the low byte of her X, her place within her
/// screen, into them; neither touches her subpixels. The doors are Map Rando's, named by the room geometry's door
/// pointers (<c>room_geometry.json</c>), and the ranges its own.
/// </summary>
public static class SandEntries
{
    private const string Maridia = "res://game/rooms/maridia/";

    /// <summary>Each sand entry, with the least and most X Map Rando lets Samus arrive at through it, in its room's pixels.</summary>
    private static readonly Dictionary<ExitRef, (int Least, int Most)> Ranges = new()
    {
        [Entry("east_sand_hole", "FromEastAqueductQuicksandToEastSandHole")] = (0x65, 0x9B),
        [Entry("west_sand_hole", "FromWestAqueductQuicksandToWestSandHole")] = (0x165, 0x19B),
        [Entry("west_sand_hall", "FromWestSandHoleToWestSandHall")] = (0x265, 0x29B),
        [Entry("east_sand_hall", "FromEastSandHoleToEastSandHall")] = (0x165, 0x19B),
        [Entry("plasma_beach_quicksand", "FromBugSandHoleToPlasmaBeachQuicksand")] = (0x45, 0xBB),
        [Entry("butterfly", "FromPlasmaBeachQuicksandToButterfly")] = (0x65, 0x9B),
        [Entry("botwoon_quicksand", "FromBotwoonEnergyTankToBotwoonQuicksandLeft")] = (0x85, 0xDB),
        [Entry("botwoon_quicksand", "FromBotwoonEnergyTankToBotwoonQuicksandRight")] = (0x125, 0x19B),
        [Entry("below_botwoon_energy_tank", "FromBotwoonQuicksandToBelowBotwoonEnergyTankLeft")] = (0x265, 0x2BB),
        [Entry("below_botwoon_energy_tank", "FromBotwoonQuicksandToBelowBotwoonEnergyTankRight")] = (0x345, 0x3BB),
    };

    private static ExitRef Entry(string room, string exit) => new($"{Maridia}{room}.tscn", exit);

    /// <summary>
    /// The range Samus's place within her screen is clamped into, arriving through <paramref name="entry"/>: the low
    /// bytes of its least and most X, as <c>clamp_sand</c> compares them; none for a way in that is no sand entry.
    /// </summary>
    public static (int Least, int Most)? WithinScreen(ExitRef entry) =>
        Ranges.TryGetValue(entry, out (int Least, int Most) range) ? (range.Least & 0xFF, range.Most & 0xFF) : null;
}
