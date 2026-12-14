using SuperMetroid.AssetExtraction.Artwork;
using SuperMetroid.Core.Assets;
using SuperMetroid.Core.Spatial;

namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>
/// The enemies whose pictures give off light (the experiment of #3999): an emission map beside each of their pictures
/// (<see cref="EngineAssetTree.EmissionPath"/>), which the game's glow of the enemy (a surface emission that glows only
/// by its pictures' maps) shines and lights by. An enemy that is fire all through glows all over; one with a flame or a
/// light on it glows in that part's colours alone, found once by looking at its pictures and kept here, each glowing in
/// its own colour as brightly as it is bright against the part's brightest, squared: a pirate's eye glows full in its
/// middle and dimly at its darker rim, so it keeps its shading and its size.
/// </summary>
public sealed partial class EngineAssetWriter
{
    /// <summary>The colours of a space pirate's eye, its rim to its middle. Set before the table that names it, which is made in order.</summary>
    private static readonly int[] PirateEyes = [0x9c4200, 0xb58400, 0xdece00];

    /// <summary>A mellow's eyes: its three reds, glowing as a space pirate's eyes do (the owner's, 2026-11-30).</summary>
    private static readonly int[] MellowEyes = [0x520010, 0xa50021, 0xff0831];

    /// <summary>
    /// A glowing enemy: its folder of pictures, and the colours of its pictures that glow (null for all of it). Its
    /// pictures are those in the folder itself, not those of what it throws (a folder within it); or, for one drawn in
    /// the room's graphics (<paramref name="InSets"/>), those in each set's folder within it. Where its glowing colours
    /// are also those of a part that does not glow, <paramref name="Only"/> names the pictures that glow and where in
    /// each its glowing part lies, its left, top, right and bottom pixels, as many such boxes for a picture as it has
    /// parts: Kraid's eyes are the red of his maw; a save station's rim has its lights at its top and its bottom. A map
    /// is graded (each colour as bright as it is against the brightest, squared) unless <paramref name="Graded"/> is
    /// false, when it keeps the picture's own colours for the game to colour as the enemy's are shown: Kraid's eyes,
    /// whose colours his fight changes.
    /// </summary>
    /// <param name="InRegions">Colours that glow only in one region of a picture, as its map of regions numbers it: the
    /// gunship's band of lights is pictured black in its own region, the hull's outline black in another.</param>
    /// <param name="Map">The map written (<see cref="EngineAssetTree.MapPath"/>): the emission map, or one of its own for
    /// a part glowing apart from another, as a jet ripper's eye, which lights nothing, beside its flame, which does.</param>
    /// <param name="AlsoColours">More colours that glow, graded against the brightest of their own rather than of
    /// <paramref name="Colours"/>: a part shown in one set of colours or another, as a beetom's gem, green as it hops and
    /// red as it drains, each as bright in its own colours.</param>
    /// <param name="Below">Whether its pictures are any beneath its folder, however deep, rather than those in the folder
    /// itself: a power bomb, pictured in the folder of every set of beams.</param>
    /// <param name="Named">How the names of its pictures begin, where its folder holds others' pictures too; null for any.</param>
    /// <param name="NotInSets">The sets of colours, for one drawn in the room's graphics, whose pictures do not glow:
    /// those it is drawn in while it is unpowered, as a station in the Wrecked Ship before its power is back.</param>
    private sealed partial record GlowingEnemy(
        string Folder, int[]? Colours, bool InSets = false, (string Picture, int Left, int Top, int Right, int Bottom)[]? Only = null, bool Graded = true,
        (int Colour, int Region)[]? InRegions = null, string Map = "emission", int[]? AlsoColours = null, bool Below = false, string? Named = null,
        string[]? NotInSets = null)
    {
        /// <summary>Whether <paramref name="picture"/> is one of the enemy's pictures.</summary>
        public bool Shows(WrittenPicture picture) =>
            (Below ? picture.Slashed.StartsWith(Folder + "/", StringComparison.Ordinal) : (InSets ? picture.SetsFolder : picture.Folder) == Folder)
            && (Named is null || picture.Name.StartsWith(Named, StringComparison.Ordinal))
            && (NotInSets is null || !NotInSets.Contains(picture.FolderName))
            && (Only is null || Only.Any(part => part.Picture == picture.Stem));
    }

    /// <summary>A Chozo statue's ear, its yellow light, dark to bright: no other part of either statue is in these colours.</summary>
    private static readonly int[] ChozoStatueEar = [0x313100, 0x737318, 0xbdbd31, 0xffff4a];

    /// <summary>The colours of an eye door's eye, the same in every set that draws it.</summary>
    private static readonly int[] EyeDoorEye = [0x632900, 0xbd7300, 0xffb500, 0xffffff];

    /// <summary>The colours of a fireflea's light, the glowing ball of its body, dim to bright.</summary>
    private static readonly int[] FirefleaLight = [0x8c0000, 0xd62900, 0xde4200, 0xff6b00, 0xffbd00, 0xd6d6ff];

    /// <summary>
    /// The colours of the red ripper's jet of flame, its yellow heart to its dark red edge: its shell's highlight and its
    /// body share them, so where the flame lies in each picture is kept (<see cref="JetRipperFlameAt"/>).
    /// </summary>
    private static readonly int[] JetRipperFlame = [0xf7ef29, 0xffa531, 0x9c1018, 0x5a1010];

    /// <summary>Where the red ripper's flame lies in each picture of it flying, found once by looking at them; frozen, it has none.</summary>
    private static readonly (string Picture, int Left, int Top, int Right, int Bottom)[] JetRipperFlameAt =
    [
        ("grapple_ripper_flying_left_flame_long", 43, 7, 55, 14), ("grapple_ripper_flying_left_flame_medium", 40, 8, 50, 13),
        ("grapple_ripper_flying_left_flame_short", 40, 9, 47, 11), ("grapple_ripper_flying_right_flame_long", 0, 7, 12, 14),
        ("grapple_ripper_flying_right_flame_medium", 5, 8, 15, 13), ("grapple_ripper_flying_right_flame_short", 8, 9, 15, 11),
    ];

    /// <summary>
    /// The red ripper's blue eye, dark to bright: no other part of it is in these colours. It glows as a space pirate's
    /// eyes do, by a map of its own that lights nothing about it (the owner's, 2026-11-30), beside its flame's.
    /// </summary>
    private static readonly int[] JetRipperEye = [0x0039ad, 0x007bde];

    /// <summary>
    /// The brown ripper's green eye, dark to bright as it glints: no other part of it is in these colours. It glows by the
    /// rippers' map of their eyes, lighting nothing about it (the owner's, 2026-12-02, #4319).
    /// </summary>
    private static readonly int[] RipperEye = [0x006329, 0x00a54a, 0x00ff73];

    /// <summary>
    /// A beetom's gem, its eye, dark to bright: green as it hops and crawls, red while it holds Samus and drains her. No
    /// other part of it is in these colours. Each glows lighting nothing, kept as pictured for its glow to show in the
    /// colours the beetom shows them in, his own (the owner's, 2026-11-30).
    /// </summary>
    private static readonly int[] BeetomGemGreen = [0x008c52, 0x00ce73, 0x00ff9c], BeetomGemRed = [0x730808, 0xbd2121, 0xff3139];

    /// <summary>
    /// A power bomb's purple, pulsing bright, dimming and dark, one in each picture: no other part of it is in these
    /// colours. It glows as pictured, lighting nothing (the owner's, 2026-11-30).
    /// </summary>
    private static readonly int[] PowerBombPurple = [0xef00ff, 0xa500b5, 0x520063];

    /// <summary>
    /// A power bomb's pale bands across it, the same in each picture: they glow as its purple upright bands do (the
    /// owner's, 2026-12-01). No other part of it is in this colour.
    /// </summary>
    private static readonly int[] PowerBombBands = [0xd6d6ff];

    /// <summary>The colours of Kraid's eyes, which are those of his maw too, and the white of the glints in them.</summary>
    private static readonly int[] KraidEyeColours = [0x6b0021, 0xb50031, 0xef63ad, 0xffffff];

    /// <summary>Where Kraid's eyes lie in each picture of his head, found once by looking at them.</summary>
    private static readonly (string Picture, int Left, int Top, int Right, int Bottom)[] KraidEyesAt =
    [
        ("resting_head", 72, 45, 84, 55), ("head_mouth_closed", 72, 45, 84, 55), ("head_mouth_opening", 74, 39, 86, 49),
        ("head_mouth_open", 88, 30, 97, 43), ("head_mouth_wider", 80, 32, 90, 44),
    ];

    /// <summary>
    /// A sova's flames, its orange body of fire, and its green eyes: its legs, white and yellow, are in none of these
    /// colours, and do not glow (the owner's, 2026-12-01).
    /// </summary>
    private static readonly int[] SovaFireAndEyes = [0x8c0000, 0xd62900, 0xde4200, 0xff6b00, 0xffbd00, 0x006329, 0x00a54a, 0x00ff73];

    /// <summary>The yellow sections of an orb a Torizo spits, dark to bright.</summary>
    private static readonly int[] TorizoOrb = [0x9c4200, 0xb58400, 0xdece00, 0xffff00];

    /// <summary>A dragon's eye, the lava horse's: no other part of it is in these colours (the owner's, 2026-12-01).</summary>
    private static readonly int[] DragonEye = [0xb55a84, 0xe7b584, 0xffff84];

    /// <summary>The same eye of the lava horse of Crocomire's escape, which is drawn in colours of its own.</summary>
    private static readonly int[] EscapeDragonEye = [0x8c3100, 0xbd8c00, 0xffff00];

    /// <summary>
    /// Mini Kraid's eye: the colours of Kraid's eyes, which are those of his maw too, so where it lies in each picture is
    /// kept, found once by looking at them.
    /// </summary>
    private static readonly (string Picture, int Left, int Top, int Right, int Bottom)[] FakeKraidEyeAt =
    [
        ("fake_kraid_facing_left_mouth_closed", 24, 11, 30, 13), ("fake_kraid_facing_left_mouth_opening", 28, 4, 34, 9),
        ("fake_kraid_facing_left_mouth_wide", 31, 4, 37, 9), ("fake_kraid_facing_right_mouth_closed", 45, 11, 51, 13),
        ("fake_kraid_facing_right_mouth_opening", 42, 4, 48, 9), ("fake_kraid_facing_right_mouth_wide", 39, 4, 45, 9),
        ("fake_kraid_stepping_facing_left_feet_planted", 24, 9, 30, 11), ("fake_kraid_stepping_facing_left_feet_together", 24, 11, 30, 13),
        ("fake_kraid_stepping_facing_left_front_foot_forward", 24, 9, 30, 11), ("fake_kraid_stepping_facing_left_front_foot_lifting", 24, 10, 30, 12),
        ("fake_kraid_stepping_facing_right_feet_planted", 45, 9, 51, 11), ("fake_kraid_stepping_facing_right_feet_together", 45, 11, 51, 13),
        ("fake_kraid_stepping_facing_right_front_foot_forward", 45, 9, 51, 11), ("fake_kraid_stepping_facing_right_front_foot_lifting", 45, 10, 51, 12),
    ];

    /// <summary>The sets of colours the Wrecked Ship's rooms are drawn in while it has no power.</summary>
    private static readonly string[] UnpoweredShip = ["wrecked_ship_map_power_off", "wrecked_ship_power_off"];

    /// <summary>
    /// Draygon's stomach in each look of his health, its colours dark to bright: yellow while he is whole, reddening as
    /// he is hurt. No other part of him is in them (#4332).
    /// </summary>
    private static readonly (string Folder, int[] Colours)[] DraygonStomachs =
    [
        ("bosses/draygon", [0x523100, 0x7b6300, 0xa59400, 0xcec600]), ("bosses/draygon_health_0", [0x523100, 0x7b6300, 0xa59400, 0xcec600]),
        ("bosses/draygon_health_1", [0x522900, 0x7b5200, 0xa57b00, 0xd6ad00]), ("bosses/draygon_health_2", [0x4a2100, 0x7b4a00, 0xad6b00, 0xde8c00]),
        ("bosses/draygon_health_3", [0x4a1800, 0x7b3900, 0xad5200, 0xe77300]), ("bosses/draygon_health_4", [0x4a1800, 0x842900, 0xb54200, 0xe75200]),
        ("bosses/draygon_health_5", [0x4a1000, 0x841800, 0xb52900, 0xef3900]), ("bosses/draygon_health_6", [0x420800, 0x841000, 0xbd1800, 0xf71800]),
        ("bosses/draygon_health_7", [0x420000, 0x840000, 0xbd0000, 0xff0000]),
    ];

    /// <summary>The glowing enemies. Set after the colours it names, as it is made in order.</summary>
    private static readonly GlowingEnemy[] GlowingEnemies =
    [
        // The face balls, red and blue: fire all through. The crawler of fire: its flaming spines and its eyes.
        new("enemies/multiviola", null), new("enemies/viola", null), new("enemies/sova", SovaFireAndEyes, Graded: false),
        // The hand of lava: lava all through, and the lava it throws. The lava horse: its eye alone, and the
        // fireballs it spits, fire all through.
        new("enemies/magdollite", null), new("enemies/magdollite/lava_left", null), new("enemies/magdollite/lava_right", null),
        new("enemies/dragon_crocomire_escape", EscapeDragonEye), new("enemies/dragon_main_hall", DragonEye), new("enemies/dragon", null, Below: true),
        // The walking lava horse: its yellow eye, in each set of colours it is drawn in, lighting nothing; and its fireball,
        // fire all through.
        new("enemies/alcoon_single_chamber", [0x8c3100, 0xbd8c00, 0xffff00]), new("enemies/alcoon_crateria_power_bombs", [0x7b0000, 0xc60000, 0xffb57b]),
        new("enemies/alcoon/fireball", null),
        // The Wrecked Ship's falling sparks, their electricity all through.
        new("enemies/spark/falling_spark", null), new("enemies/spark/falling_spark_skitter", null),
        // The tripper, the platform with a jet: its jet's blue and the yellow of its little side thrusters.
        new("enemies/tripper", [0x00b5ff, 0xd6d6ff], AlsoColours: [0xbd8c00, 0xffff00], Graded: false),
        // The lava jumper's flame, drawn apart from it: fire all through.
        new("enemies/squeept", null, Named: "norfair_lava_jumper_flame_"),
        // The fire fly: its fiery body, not its green legs nor its purple belly, by a map of its own beside the mellow's
        // eyes, which share its scene and light nothing.
        new("enemies/mella", [0x8c0000, 0xd62900, 0xff8400, 0xffe700], Map: "fire"),
        // The platforms with a pulsing light (the kamer, and the suspensor's of Tourian): its greens, dark to bright, and the
        // white of its brightest, lighting nothing.
        // The throbbing lights in Spore Spawn's mouth: no other part of him is in their colours (#4401).
        new("bosses/spore_spawn", [0x842900, 0xb58400, 0xffff00]),
        new("enemies/kamer", [0x004a10, 0x00a54a, 0x00ff73]), new("enemies/suspensor_platform", [0x004a10, 0x00a54a, 0x00ff73]),
        // Red eyes, lighting nothing: Mini Kraid's (where it lies, its colours his maw's), the holtz's, Shaktool's.
        new("enemies/fake_kraid", KraidEyeColours, Only: FakeKraidEyeAt, Graded: false),
        new("enemies/holtz", [0x520010, 0xa50021, 0xff8400], Named: "lower_norfair_rio_wings_", Graded: false),
        new("enemies/shaktool", [0x730000, 0xc60000, 0xff0000], Named: "shaktool_head_"),
        // An active work robot's red eyes, lighting nothing: its pictures walking, not those of it standing unpowered,
        // which show the same eyes.
        new("enemies/work_robot", [0x420000, 0x520000, 0x7b0000, 0xc60000, 0xff0000], Named: "work_robot_walking_", Graded: false),
        // Ridley's eye, in Ceres and on Zebes, lighting nothing; kept as pictured for its glow to show the colours his
        // body is shown in, his hits' flashes too.
        new("bosses/ridley", [0xad3900, 0xd67300, 0xffc600], Graded: false, Named: "ridley_body_"),
        new("bosses/ceres_ridley", [0xad3900, 0xd67300, 0xffc600], Graded: false, Named: "ridley_body_"),
        // A Metroid's dome, its shell drawn apart from it, all through, and its red brain; a Mochtroid's dome, its greens,
        // and its red heart, not its legs, ungraded: graded, its dark greens glowed too faintly to be seen.
        new("enemies/metroid/shell", null),
        new("enemies/metroid", [0x210008, 0x520010, 0xa50021, 0xff0831], Named: "metroid_nuclei_", Graded: false),
        new("enemies/mochtroid", [0x105200, 0x216310, 0x317321, 0x6bad5a, 0x84c673, 0xbdef7b, 0xce294a, 0xff315a, 0xffbde7], Graded: false),
        // The baby Metroid, all through and ungraded so its glow is plain, in every shade it is drawn in and as it comes to
        // Mother Brain, by the map it shines by, lighting nothing (#4277).
        new("enemies/baby_metroid", null, Graded: false, Map: "shine"), .. Enumerable.Range(0, 8).Select(shade => new GlowingEnemy($"enemies/baby_metroid_{shade}", null, Graded: false, Map: "shine")),
        new("bosses/mother_brain_baby", null, Graded: false, Map: "shine"),
        // The baby Metroid in its capsule on Ceres, all through as it glows elsewhere, its own pixels alone: the glass's rim
        // and corners share its darkest red and a green, and its dome reaches into the rim's rows (#4671).
        new("bosses/ceres_ridley_baby", null, Graded: false, Map: "shine", Only:
            [("encounter_ceres_baby_vertical", 1, 10, 14, 21), ("encounter_ceres_baby_round", 6, 9, 9, 9),
             ("encounter_ceres_baby_round", 1, 10, 14, 21), ("encounter_ceres_baby_horizontal", 7, 8, 8, 8),
             ("encounter_ceres_baby_horizontal", 2, 9, 13, 22)]),
        // Mother Brain's red gates: their reds and the white of their middle, not their grey frame, in every stage of
        // their draining.
        new("enemies/zebetite", [0xbd0800, 0xff1000, 0xfff7de], Graded: false),
        // The stations, in every set they are drawn in but the Wrecked Ship's while it has no power, where they are dark.
        // A map station's screen, wherever its colours (they differ from set to set), lighting
        // the room; an energy station's yellow and a missile station's pink, lighting it; a save station's yellow
        // lights about its rim, top and bottom, lighting nothing.
        new("objects/station", null, InSets: true, Named: "map_", NotInSets: UnpoweredShip,
            Only: [("map_bright", 10, 1, 21, 11), ("map_dim", 10, 1, 21, 11), ("map_lit", 10, 1, 21, 11)]),
        new("objects/station", [0x632900, 0xbd7300, 0xffb500], InSets: true, Named: "energy_", NotInSets: UnpoweredShip, Graded: false),
        new("objects/station", [0xb50031, 0xde3994, 0xe7ade7], InSets: true, Named: "missile_", NotInSets: UnpoweredShip, Graded: false),
        new("objects/station", [0xbd7300, 0xffb500], InSets: true, Named: "save_", NotInSets: UnpoweredShip, Map: "shine",
            Only: [("save_dark", 0, 5, 31, 10), ("save_dark", 0, 85, 31, 90), ("save_idle", 0, 5, 31, 10), ("save_idle", 0, 85, 31, 90),
                ("save_lit", 0, 5, 31, 10), ("save_lit", 0, 85, 31, 90)]),
        // A save station's tube while it saves: the red and yellow lights down its sides, lighting the room about it (the
        // owner's, 2026-12-05, #4557). It is lit only while it saves.
        new("objects/station", [0xbd7300, 0xde3994, 0xffb500], InSets: true, Named: "save_", NotInSets: UnpoweredShip, Graded: false,
            Only: [("save_lit", 0, 11, 31, 84)]),
        // The energy tank and the power bomb tank waiting to be taken, their yellows and oranges, lighting the room; the
        // item orb a Chozo statue holds, its yellow sections pulsing.
        new("items", [0xbd7300, 0xffb500], InSets: true, Named: "energy_tank_"),
        new("items", [0x632900, 0xbd7300, 0xffb500], InSets: true, Named: "power_bomb_tank_"),
        // Draygon's brood, the mini Draygons that dance before him and bury him: each one's eye, its red and purple, and
        // its stomach, the yellows of his, by the map they shine by, lighting nothing (#4414).
        new("bosses/draygon/evir_facing_left", [0x942131, 0xde00b5], AlsoColours: [0x523100, 0x7b6300, 0xa59400, 0xcec600], Map: "shine"),
        new("bosses/draygon/evir_facing_right", [0x942131, 0xde00b5], AlsoColours: [0x523100, 0x7b6300, 0xa59400, 0xcec600], Map: "shine"),
        // A Chozo statue's ear, its yellow light, in the Wrecked Ship and in Lower Norfair: glowing, lighting nothing (#4410).
        new("enemies/chozo_statue_wrecked_ship_own", ChozoStatueEar), new("enemies/chozo_statue_lower_norfair_own", ChozoStatueEar),
        // The Space Jump, as the power bomb tank (#4415): its oranges and yellows as they flash, not its purple.
        new("items", [0x632900, 0xbd7300, 0xde3994, 0xffb500], InSets: true, Named: "space_jump_"),
        new("objects/item_shell", [0x632900, 0xbd7300, 0xffb500], InSets: true, Named: "chozo_orb_"),
        // The Spring Ball, as the power bomb tank (#4607): the orb on its top, its oranges and yellows and its white
        // middle, lighting the room; not the white of its springs below, nor the purple of its sides.
        new("items", [0x632900, 0xbd7300, 0xffb500, 0xffffff], InSets: true, Named: "spring_ball_",
            Only: [("spring_ball_primary", 3, 0, 11, 7), ("spring_ball_primary", 4, 8, 10, 8),
                ("spring_ball_alternate", 3, 0, 11, 7), ("spring_ball_alternate", 4, 8, 10, 8)]),
        // The Varia Suit waiting to be taken, all through by the map it shines by, lighting nothing (#4272).
        new("items", null, InSets: true, Named: "varia_suit_", Map: "shine"),
        // The bombs Mother Brain spits, lit as the orb a statue holds is: their glowing sections, red to yellow, lighting
        // the room (#4278); the fire they leave, fire all through (#4279); and her purple breath, all through by the map
        // it shines by, lighting nothing (#4282).
        new("bosses/mother_brain/bomb", [0xff0000, 0xff5200, 0xffad00, 0xffff00]), new("bosses/mother_brain/bomb_fire", null),
        new("bosses/mother_brain/breath_big", null, Map: "shine"), new("bosses/mother_brain/breath_small", null, Map: "shine"),
        // The orbs the Torizos spit, lit as the orb a statue holds is (the owner's, 2026-12-01): their yellow sections,
        // in their own yellows, lighting the room.
        new("bosses/bomb_torizo/orb_left", TorizoOrb), new("bosses/bomb_torizo/orb_right", TorizoOrb),
        new("bosses/golden_torizo/orb_left", TorizoOrb), new("bosses/golden_torizo/orb_right", TorizoOrb),
        // The Golden Torizo's whole body, by a map of its own its glow follows his colours by, glowing as he shows gold
        // and lighting nothing; the Bomb Torizo's throbbing chest, by its own map, its colours followed as they throb
        // (the owner's, 2026-12-01).
        new("bosses/golden_torizo", null, Named: "torizo_", Map: "gold", Graded: false),
        new("bosses/bomb_torizo", [0x73425a, 0xad4abd, 0xd684bd], Named: "torizo_", Map: "chest", Graded: false),
        // The blasts the orbs make where they burst, on the floor and on a wall: fire all through, lighting the room (the
        // owner's, 2026-12-01).
        new("bosses/bomb_torizo/orb_floor_impact", null), new("bosses/bomb_torizo/orb_wall_impact", null),
        new("bosses/golden_torizo/orb_floor_impact", null), new("bosses/golden_torizo/orb_wall_impact", null),
        // The weapon pickups enemies drop: all through on the updates they flash, by the map they shine by, lighting
        // nothing. Their pictures not flashing have none.
        new("pickups/missile_timeline", null, Map: "shine", Only: [("projectile_enemy_pickup_missile_flashing", 0, 0, 255, 255)]),
        // The chain of fireballs flying through Lower Norfair's air: its head and every link, fire all through.
        new("enemies/nuclear_waffle", null), new("enemies/nuclear_waffle/link", null),
        // What the red kihunters spit, the fire of the Three Musketeers' room, and its splash: fire all through.
        // The Hibashi, the columns of fire that burst up out of Lower Norfair's lava (the Three Musketeers' room's): fire
        // all through.
        new("enemies/hibashi", null),
        new("enemies/ki_hunter_red/acid_left", null), new("enemies/ki_hunter_red/acid_right", null), new("enemies/ki_hunter_red/acid_splash", null),
        // Crocomire's skin, its reds alone, not its pale bones nor the skull it leaves; and its tongue, all through.
        new("bosses/crocomire", [0x391008, 0x631810, 0xad2110, 0xff2910, 0xff7b18], Named: "crocomire_", Graded: false),
        new("bosses/crocomire", null, Named: "crocomire_tongue_"),
        new("pickups/super_missile_timeline", null, Map: "shine", Only: [("projectile_enemy_pickup_super_missile_flashing", 0, 0, 255, 255)]),
        new("pickups/power_bomb_timeline", null, Map: "shine", Only: [("projectile_enemy_pickup_power_bomb_flashing", 0, 0, 255, 255)]),
        // The Torizos' crescents they throw: all through, by a map of their own, lighting nothing.
        new("bosses/bomb_torizo/sonic_boom_left", null, Map: "shine"), new("bosses/bomb_torizo/sonic_boom_right", null, Map: "shine"),
        new("bosses/golden_torizo/sonic_boom_left", null, Map: "shine"), new("bosses/golden_torizo/sonic_boom_right", null, Map: "shine"),
        // The rippers with a jet: the flame of the jet alone, the red one's where its flame lies, to its dark edge, and the
        // green one's blue (its body's blue eye is the other's colours, so each has its own).
        new("enemies/jet_ripper", JetRipperFlame, Only: JetRipperFlameAt, Graded: false),
        new("enemies/jet_ripper", JetRipperEye, Map: "eye"),
        // The brown ripper's eye, by the same map, lighting nothing (#4319).
        new("enemies/ripper", RipperEye, Map: "eye"),
        // A beetom's gem, in both its colours.
        new("enemies/beetom", BeetomGemGreen, Graded: false, AlsoColours: BeetomGemRed),
        // Samus's power bomb, in the pictures of each set of beams: its purple.
        new("samus/shots", [.. PowerBombPurple, .. PowerBombBands], Graded: false, Below: true, Named: "power_bomb_"),
        // The sparks each statue guardian's eyes burst into as it is let go, and the tails they leave, shining by their
        // maps, lighting nothing (#4421).
        .. new[] { "kraid", "phantoon", "draygon", "ridley" }.SelectMany(guardian => new GlowingEnemy[]
        {
            new($"rooms/tourian_statue_hall/{guardian}/particle", null, Map: "shine"),
            new($"rooms/tourian_statue_hall/{guardian}/tail", null, Map: "shine"),
        }),
        // Her fired Missiles' and Super Missiles' coloured heads, in the pictures of each set of beams, by the map they
        // shine by, lighting nothing (#4425): the Missile's two bright pinks (its darkest is also its explosions'), the
        // Super Missile's greens.
        new("samus/shots", [0xa500b5, 0xef00ff], Graded: false, Below: true, Named: "missile_", Map: "shine"),
        new("samus/shots", [0x006329, 0x00a54a, 0x00ff73], Graded: false, Below: true, Named: "super_missile_", Map: "shine"),
        new("enemies/grapple_ripper", [0x0039ad, 0x007bde, 0x00b5ff, 0xd6d6ff]),
        // The grapple ripper's red eye, by its own map, lighting nothing, as the red ripper's blue one.
        new("enemies/grapple_ripper", [0x520000, 0xa50000], Map: "eye"),
        // The space pirates: their yellow eyes alone, the same colours in every pirate.
        new("enemies/mellow", MellowEyes),
        new("enemies/walking_pirate_gold", PirateEyes), new("enemies/walking_pirate_green", PirateEyes), new("enemies/walking_pirate_grey", PirateEyes),
        new("enemies/walking_pirate_magenta", PirateEyes), new("enemies/walking_pirate_red", PirateEyes), new("enemies/walking_pirate_silver", PirateEyes),
        new("enemies/wall_pirate_gold", PirateEyes), new("enemies/wall_pirate_grey", PirateEyes), new("enemies/wall_pirate_magenta", PirateEyes),
        new("enemies/wall_pirate_silver", PirateEyes), new("enemies/ninja_pirate_gold", PirateEyes), new("enemies/ninja_pirate_silver", PirateEyes),
        // The gold pirates' whole bodies, by a map of their own their glow follows their colours by, glowing as they show
        // gold and not as they flash white or freeze, and lighting nothing (the owner's, 2026-12-01). The ninja pirates,
        // gold and silver, show gold only as their dive-kick flashes in the gold wall pirates' colours (#4244).
        new("enemies/ninja_pirate_gold", null, Map: "gold", Graded: false), new("enemies/ninja_pirate_silver", null, Map: "gold", Graded: false),
        new("enemies/walking_pirate_gold", null, Map: "gold", Graded: false), new("enemies/wall_pirate_gold", null, Map: "gold", Graded: false),
        // A broken Draygon cannon's exposed electricity, its blues (its cyan in Draygon's own set), in every set, lighting the room.
        new("bosses/draygon_cannon", [0x00299c, 0x0052f7, 0x008cff, 0x00ffff], InSets: true, Named: "left_sparks_", Graded: false),
        new("bosses/draygon_cannon", [0x00299c, 0x0052f7, 0x008cff, 0x00ffff], InSets: true, Named: "right_sparks_", Graded: false),
        // An eye door's eye, in each set that draws it; a fireflea's glowing body; Kraid's eyes.
        new("enemies/eye_door_eye", EyeDoorEye, InSets: true), new("enemies/fireflea", FirefleaLight),
        new("bosses/kraid/body", KraidEyeColours, Only: KraidEyesAt, Graded: false),
        // The gunship: its visor's greens, and its band of lights, pictured black in their own region, which its glow
        // turns red; kept as pictured, for the game to show each as its visual's colours have it.
        new("objects/gunship", [0x00ff73, 0x00a54a, 0x006329], Graded: false, InRegions: [(0x000000, 1)]),
        // The screens in the Wrecked Ship's backdrop that show metroids, in every look they step through, and the little
        // lights about them: their greens, blues, red, orange and white, glowing and lighting nothing (the owner's,
        // 2026-12-01).
        new("backdrops", [0x003100, 0x295200, 0x319421, 0x080842, 0x292963, 0x5a5a94, 0x8c8cc6, 0xad0000, 0xde9400, 0xffffff],
            InSets: true, Named: "wrecked_ship_experiment_room_wrecked_ship_screen_", Graded: false),
        // The red bug nest, its reds and orange, not its pale shell, in each of its three pictures, lighting the room (#4318).
        new("enemies/kago", [0x520000, 0xc60000, 0xff0000, 0xff7300], Named: "kago_hive_"),
        // Eyes that glow lighting nothing: the skull head's large red eye (#4335); the fish's eyes, the bony fish's in each
        // look it swims in and the pipe fish's green (#4333).
        new("enemies/namihe", [0x520000, 0xa50000, 0xef0000]),
        new("enemies/skultera_red_fish", [0x006329, 0x00a54a, 0x00ff73]), new("enemies/skultera_west_ocean", [0x8c3100, 0xbd8c00, 0xffff00]),
        new("enemies/zoa", [0x006329, 0x00a54a, 0x00ff73]),
        // Draygon's stomach, its four yellows to reds in each of his health's looks, lighting nothing (#4332).
        .. DraygonStomachs.Select(look => new GlowingEnemy(look.Folder, look.Colours, Named: "draygon_body_")),
        // The Missile and Super Missile tanks' tips, pink and green, by the map an item shines by, lighting nothing (#4325).
        new("items", [0xde3994, 0xbd7300, 0xffb500], InSets: true, Named: "missile_tank_", Map: "shine", Graded: false),
        new("items", [0x8cef10], InSets: true, Named: "super_missile_tank_", Map: "shine", Graded: false),
        // The flames that race along the floor from Mother Brain's bombs, as from Ridley's fireballs: fire all through,
        // lighting the room (#4340).
        new("bosses/ridley/flame", null), new("bosses/ridley/flame_final", null),
    ];

    /// <summary>
    /// Each glowing enemy's colours that glow, with how strongly: as bright as each is against the brightest of its set,
    /// squared, or all alike for one not graded; null for one that glows all through. In the order of <see cref="GlowingEnemies"/>.
    /// </summary>
    private static readonly Dictionary<int, float>?[] GlowingColours = [.. GlowingEnemies.Select(ColoursThatGlow)];

    /// <summary>Whether a picture of each glowing enemy has a pixel that glows, in the order of <see cref="GlowingEnemies"/>.</summary>
    private readonly bool[] _enemyGlowed = new bool[GlowingEnemies.Length];

    /// <summary>The colours of <paramref name="enemy"/> that glow, with how strongly (<see cref="GlowingColours"/>).</summary>
    private static Dictionary<int, float>? ColoursThatGlow(GlowingEnemy enemy)
    {
        (_, int[]? colours, _, _, bool graded, _, _, int[]? alsoColours, _, _, _) = enemy;
        if (colours is null)
            return null;
        static float Brightness(int colour) => (0.2126f * (colour >> 16 & 0xff) + 0.7152f * (colour >> 8 & 0xff) + 0.0722f * (colour & 0xff)) / 255f;
        var glowing = new Dictionary<int, float>();
        foreach (int[] set in alsoColours is null ? [colours] : new[] { colours, alsoColours })
        {
            float brightest = set.Max(Brightness);
            foreach (int colour in set)
                glowing.Add(colour, graded ? MathF.Pow(Brightness(colour) / brightest, 2) : 1f);
        }

        return glowing;
    }

    /// <summary>
    /// Writes, as the picture at <paramref name="path"/> is given, the emission map beside it of each glowing enemy it is
    /// a picture of, but those that glow by their maps of regions, which are given after their pictures
    /// (<see cref="WriteEnemyGlows"/>).
    /// </summary>
    private void GiveEnemyGlows(string path, Extent16<ImagePixels> size, ReadOnlySpan<RgbaPixel> pixels)
    {
        WrittenPicture picture = WrittenPicture.Of(path);
        for (int enemy = 0; enemy < GlowingEnemies.Length; enemy++)
        {
            if (GlowingEnemies[enemy].InRegions is null && GlowingEnemies[enemy].Shows(picture)
                && WriteEnemyGlow(GlowingEnemies[enemy], GlowingColours[enemy], path, size, pixels, null))
                Volatile.Write(ref _enemyGlowed[enemy], true);
        }
    }

    /// <summary>
    /// Writes the emission map beside every picture of the glowing enemies that glow by their maps of regions, from the
    /// pictures as they were given and their maps, and checks every glowing enemy's pictures: those of the rest had their
    /// maps written as they were given (<see cref="GiveEnemyGlows"/>).
    /// </summary>
    /// <exception cref="InvalidDataException">A glowing enemy has no pictures, or none of its pictures has a pixel that glows.</exception>
    private void WriteEnemyGlows()
    {
        // Every picture written, its folders and names found once: each glowing enemy looks through them all.
        WrittenPicture[] written = [.. _tree.WrittenPaths.Where(IsOnePicture).Select(WrittenPicture.Of)];
        // Each glowing enemy's pictures, found and checked in turn; then the map of each picture of those that glow by
        // their maps of regions, read and written on its own, on every core.
        var pictures = new List<(int Enemy, string Picture)>();
        for (int enemy = 0; enemy < GlowingEnemies.Length; enemy++)
        {
            (string folder, _, _, var only, _, var inRegions, _, _, _, _, _) = GlowingEnemies[enemy];
            string[] found = [.. written.Where(GlowingEnemies[enemy].Shows).Select(each => each.Path)];
            if (found.Length == 0)
                throw new InvalidDataException($"The glowing enemy's folder {folder} has no pictures.");
            if (only?.FirstOrDefault(part => !found.Any(path => Path.GetFileNameWithoutExtension(path) == part.Picture)) is { Picture: { } missing })
                throw new InvalidDataException($"The glowing enemy's folder {folder} has no picture {missing}.");
            if (inRegions is not null)
            {
                foreach (string picture in found)
                    pictures.Add((enemy, picture));
            }
        }

        ExtractionWork.For(0, pictures.Count, index =>
        {
            (int enemy, string picture) = pictures[index];
            RgbaPixel[] pixels = _tree.ReadPicture(picture, out Extent16<ImagePixels> size);
            // The region each pixel lies in, by the picture's map of regions; the first for a picture with none.
            string regionMap = EngineAssetTree.RegionMapPath(picture);
            int[]? regions = _tree.Holds(regionMap) ? [.. _tree.ReadRegionMap(regionMap).Select(grey => EngineAssetTree.MostRegions - 1 - grey)] : null;
            if (WriteEnemyGlow(GlowingEnemies[enemy], GlowingColours[enemy], picture, size, pixels, regions))
                Volatile.Write(ref _enemyGlowed[enemy], true);
        });
        for (int enemy = 0; enemy < GlowingEnemies.Length; enemy++)
        {
            if (!_enemyGlowed[enemy])
                throw new InvalidDataException($"None of the pictures of the glowing enemy {GlowingEnemies[enemy].Folder} has a pixel in the colours that glow.");
        }
    }

    /// <summary>Whether <paramref name="path"/> is a picture itself, not a map beside one.</summary>
    private static bool IsOnePicture(string path) => path.EndsWith(".png", StringComparison.Ordinal) && Path.GetFileName(path).Count(c => c == '.') == 1;

    /// <summary>Whether <paramref name="path"/> is a picture of a glowing enemy that glows by its map of regions.</summary>
    private static bool IsPictureGlowingInRegions(string path)
    {
        if (!IsOnePicture(path))
            return false;
        WrittenPicture picture = WrittenPicture.Of(path);
        return GlowingEnemies.Any(enemy => enemy.InRegions is not null && enemy.Shows(picture));
    }

    /// <summary>A picture written, with what the glowing enemies find it by.</summary>
    /// <param name="Path">Its path in the tree.</param>
    /// <param name="Slashed">Its path with forward slashes alone.</param>
    /// <param name="Folder">Its folder.</param>
    /// <param name="SetsFolder">The folder its folder is in, for a picture in a folder of each set of colours.</param>
    /// <param name="FolderName">Its folder's own name.</param>
    /// <param name="Name">Its file's name.</param>
    /// <param name="Stem">Its file's name without the extension.</param>
    private sealed partial record WrittenPicture(string Path, string Slashed, string? Folder, string? SetsFolder, string? FolderName, string Name, string Stem)
    {
        /// <summary>The picture written at <paramref name="path"/>.</summary>
        public static WrittenPicture Of(string path)
        {
            static string? FolderOf(string? path) => System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            string? folder = FolderOf(path);
            return new WrittenPicture(path, path.Replace('\\', '/'), folder, FolderOf(folder), System.IO.Path.GetFileName(folder),
                System.IO.Path.GetFileName(path), System.IO.Path.GetFileNameWithoutExtension(path));
        }
    }

    /// <summary>
    /// Writes the emission map beside the picture at <paramref name="picture"/> of a glowing enemy, of
    /// <paramref name="size"/> with <paramref name="pixels"/>, whose colours that glow are <paramref name="glowing"/>,
    /// where anything in it glows: whether anything does. <paramref name="regions"/> is the region each pixel lies in,
    /// for an enemy that glows by its map of regions; null for one that does not, or a picture with no map, all in the first.
    /// </summary>
    private bool WriteEnemyGlow(GlowingEnemy enemy, Dictionary<int, float>? glowing, string picture, Extent16<ImagePixels> size,
        ReadOnlySpan<RgbaPixel> pixels, int[]? regions)
    {
        (_, _, _, var only, _, var inRegions, string map, _, _, _, _) = enemy;
        var emission = new RgbaPixel[pixels.Length];
        bool glows = false;
        var parts = only?.Where(each => each.Picture == Path.GetFileNameWithoutExtension(picture)).ToArray();
        for (int i = 0; i < pixels.Length; i++)
        {
            RgbaPixel pixel = pixels[i];
            if (pixel.A == 0)
                continue;
            if (parts is not null && !parts.Any(within => i % size.X >= within.Left && i % size.X <= within.Right && i / size.X >= within.Top && i / size.X <= within.Bottom))
                continue;
            int colourOf = (pixel.R << 16) | (pixel.G << 8) | pixel.B;
            if (inRegions is not null && inRegions.Contains((colourOf, regions?[i] ?? 0)))
            {
                emission[i] = pixel;
                glows = true;
            }
            else if (glowing is null)
            {
                emission[i] = pixel;
                glows = true;
            }
            else if (glowing.TryGetValue((pixel.R << 16) | (pixel.G << 8) | pixel.B, out float strength))
            {
                static byte Dimmed(byte value, float by) => (byte)MathF.Round(value * by);
                emission[i] = new RgbaPixel(Dimmed(pixel.R, strength), Dimmed(pixel.G, strength), Dimmed(pixel.B, strength), pixel.A);
                glows = true;
            }
        }

        // A picture with nothing in it that glows has no map: its enemy gives off nothing while it shows it (a dragon's
        // wing; a frozen ripper).
        if (!glows)
            return false;
        _tree.WriteMap(EngineAssetTree.MapPath(picture, map), size.X, size.Y, emission, PictureSource.Made($"the {map} map of a glowing enemy's picture, from its pixels"));
        return true;
    }
}
