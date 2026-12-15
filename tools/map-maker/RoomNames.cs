using Game.Randomizer;

namespace MapMaker;

/// <summary>
/// Which of Map Rando's rooms each room of this game is, by the name its map generator gives it. The randomizer's logic
/// names the rooms as sm-json-data does, and so do most of the generator's; those it names otherwise are here.
/// </summary>
internal static class RoomNames
{
    /// <summary>The rooms of this game that are parts of one room of Map Rando's, with the room of this game it begins at.</summary>
    public static readonly IReadOnlyDictionary<string, string> Merged = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["maridia/east_pants"] = "maridia/pants",
        ["crateria/pre_bowling"] = "crateria/west_ocean",
    };

    private static readonly Dictionary<string, string> Otherwise = new(StringComparer.Ordinal)
    {
        ["brinstar/green_brinstar_save"] = "Green Brinstar Main Shaft Save Room",
        ["brinstar/pink_brinstar_power_bombs"] = "Pink Brinstar Power Bomb Room",
        ["brinstar/pink_brinstar_hoppers"] = "Pink Brinstar Hopper Room",
        ["brinstar/hopper_energy_tank"] = "Hopper Energy Tank Room",
        ["brinstar/skree_boost"] = "Bat Room",
        ["crateria/final_missile"] = "The Final Missile",
        ["crateria/crateria_super"] = "Crateria Super Room",
        ["crateria/parlor"] = "Parlor And Alcatraz",
        ["crateria/bowling_alley_path"] = "Bowling Alley Path",
        ["norfair/lower_norfair_spring_ball_maze"] = "Lower Norfair Spring Ball Maze Room",
        ["norfair/lower_norfair_escape_power_bombs"] = "Lower Norfair Escape Power Bomb Room",
        ["maridia/west_sand_hall_tunnel"] = "West Sand Hall Tunnel",
        ["maridia/east_cactus_alley"] = "East Cactus Alley Room",
        ["maridia/east_sand_hole"] = "East Sand Hole",
        ["maridia/toilet"] = "Toilet",
        ["maridia/west_cactus_alley"] = "West Cactus Alley Room",
        ["maridia/west_sand_hole"] = "West Sand Hole",
        ["maridia/northwest_maridia_bug"] = "Northwest Maridia Bug Room",
        ["maridia/pseudo_plasma_spark"] = "Pseudo Plasma Spark Room",
        ["maridia/bug_sand_hole"] = "Bug Sand Hole",
        ["maridia/crab_tunnel"] = "Crab Tunnel",
        ["maridia/glass_tunnel_save"] = "Glass Tunnel Save Room",
        ["maridia/glass_tunnel"] = "Glass Tunnel",
        ["maridia/west_tunnel"] = "West Glass Tube Tunnel",
        ["norfair/post_crocomire_missile"] = "Post Crocomire Missile Room",
        ["norfair/post_crocomire_jump"] = "Post Crocomire Jump Room",
        ["norfair/green_bubbles_missiles"] = "Green Bubbles Missile Room",
        ["norfair/acid_snakes_tunnel"] = "Acid Snakes Tunnel",
        ["norfair/spiky_acid_snakes_tunnel"] = "Spiky Acid Snakes Tunnel",
        ["norfair/ice_beam_acid"] = "Ice Beam Acid Room",
        ["tourian/blue_hopper"] = "Blue Hopper Room",
        ["wrecked_ship/assembly_line"] = "Assembly Line",
    };

    /// <summary>The generator's name of the room of the scene <paramref name="scene"/>, which the logic names <paramref name="logicName"/>.</summary>
    public static string Of(string scene, string logicName) => Otherwise.GetValueOrDefault(PoolMap.NameOf(scene), logicName);
}
