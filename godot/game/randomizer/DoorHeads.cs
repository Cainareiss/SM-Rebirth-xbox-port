using Engine.World;
using Godot;

namespace Game.Randomizer;

/// <summary>
/// The caps a world of MAP's doors were dealt (<see cref="DoorRules"/>, #4956) as the world's layout says what stands at
/// its exits (<see cref="WorldLayout.Heads"/>), and as its maps draw them.
/// </summary>
public static class DoorHeads
{
    private const string CapFile = "objects/door_cap_", Blue = "blue";

    /// <summary>The doors shut behind an eye, which Map Rando takes away: the fact that each of them is beaten, recorded as a game of MAP begins.</summary>
    public static IReadOnlyList<string> EyesBeaten { get; } =
    [
        "lower_norfair_farming_eye_door_facing_right",
        "kraid_eye_door_eye_door_facing_left",
        "basement_eye_door_facing_left",
        "tourian_eye_door_eye_door_facing_left",
        "the_precious_eye_door_facing_right",
    ];

    /// <summary>The rules of doors for the world of <paramref name="index"/>.</summary>
    public static DoorRules Rules(WorldIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        return new DoorRules(index.Exits.OfType<AuthoredDoor>().Where(door => door.Caps.Any(file => file.StartsWith(CapFile, StringComparison.Ordinal))).ToDictionary(door => door.Ref, door =>
        {
            Vector2I cell = door.LeftFrom(index.CellSizeOf(door.Ref.Room));
            return (cell.X, cell.Y);
        }));
    }

    /// <summary>What stands at the doors dealt <paramref name="doors"/>: of those blue, only where a cap of another colour stands as authored.</summary>
    public static Dictionary<ExitRef, ExitHead> Of(WorldIndex index, DealtDoors doors)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(doors);
        var heads = new Dictionary<ExitRef, ExitHead>();
        foreach ((ExitRef exit, DealtCap cap) in doors.Caps)
        {
            var door = (AuthoredDoor)index.Exit(exit);
            if (cap.Colour == DoorColour.Blue && door.Caps.All(file => ColourOf(file) == Blue))
                continue;
            string way = door.Caps[0][(door.Caps[0].LastIndexOf('_') + 1)..];
            // In the escape, Map Rando's Hyper Beam opens a door of any colour.
            heads.Add(exit, new ExitHead($"{CapFile}{(cap.Colour == DoorColour.Blue ? Blue : cap.Colour.ToString().ToLowerInvariant())}_{way}", cap.RememberedAs, cap.Colour == DoorColour.Blue ? "" : Data.StoryEvents.EscapeStarted));
        }

        return heads;
    }

    /// <summary>The colour of the cap of the data file <paramref name="file"/>, as the file names it.</summary>
    /// <exception cref="InvalidOperationException">It is no door's cap.</exception>
    public static string ColourOf(string file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file.StartsWith(CapFile, StringComparison.Ordinal)
            ? file[CapFile.Length..file.LastIndexOf('_')]
            : throw new InvalidOperationException($"{file} is no door's cap.");
    }
}
