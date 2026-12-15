namespace Game.Randomizer;

/// <summary>A colour a door's cap is dealt: what opens it.</summary>
public enum DoorColour
{
    /// <summary>Any shot opens it.</summary>
    Blue,

    /// <summary>Five missiles, or a super missile.</summary>
    Red,

    /// <summary>A super missile.</summary>
    Green,

    /// <summary>A power bomb.</summary>
    Yellow,
}

/// <summary>The colours by the names the randomizer's files give them.</summary>
public static class DoorColours
{
    /// <summary>The colour a file names <paramref name="name"/>, in small letters.</summary>
    /// <exception cref="InvalidDataException">It names no colour.</exception>
    public static DoorColour Named(string name) => name switch
    {
        "red" => DoorColour.Red,
        "green" => DoorColour.Green,
        "yellow" => DoorColour.Yellow,
        _ => throw new InvalidDataException($"\"{name}\" is no colour a door is dealt: red, green and yellow are."),
    };
}

/// <summary>
/// What becomes of each door's cap in a world of MAP, by Map Rando's rules (<c>get_randomizable_doors</c> and
/// <c>randomize_doors</c> of its <c>randomize.rs</c>, <c>remove_non_blue_doors</c> of its <c>patch.rs</c>): the cartridge's
/// caps go, all but the grey ones its bosses' rooms and a few more are held shut by, and the colours are dealt anew among
/// the doors of the map as it is laid, both doors of a pair the same, so that no door is another colour from within than it
/// was from without (#4956). Each door is written as the pool's maps write theirs, its room's name and its own.
/// </summary>
public sealed class DoorRules
{
    /// <summary>The doors whose own cap stays, held shut as the room holds it: the bosses', and the rooms' whose enemies hold them shut.</summary>
    private static readonly HashSet<ExitRef> Kept = Doors(
    [
        "brinstar/kraid|ToKraidEyeDoor",
        "brinstar/kraid|ToVariaSuit",
        "brinstar/mini_kraid|ToKraidEyeDoor",
        "brinstar/mini_kraid|ToWarehouseKihunter",
        "brinstar/spore_spawn|ToSporeSpawnKihunters",
        "crateria/bomb_torizo|ToFlyway",
        "crateria/pit|ToClimb",
        "crateria/pit|ToElevatorToBlueBrinstar",
        "maridia/botwoon|ToBotwoonHallway",
        "maridia/draygon|ToSpaceJump",
        "maridia/draygon|ToThePrecious",
        "maridia/plasma|ToPlasmaTutorial",
        "norfair/crocomire|ToCrocomireSpeedway",
        "norfair/golden_torizo|ToScrewAttack",
        "norfair/metal_pirates|ToPlowerhouse",
        "norfair/metal_pirates|ToWasteland",
        "norfair/ridley|ToLowerNorfairFarming",
        "norfair/ridley|ToRidleyEnergyTank",
        "tourian/mother_brain|ToRinkaShaft",
        "tourian/mother_brain|ToTourianEscape1",
        "wrecked_ship/phantoon|ToBasement",
    ]);

    /// <summary>
    /// The doors always blue: those of the stations, those beside an item, the Metroids' rooms' grey ones that Map Rando
    /// takes away, and the doors within the Pants Room, whose halves are rooms of their own here.
    /// </summary>
    private static readonly HashSet<ExitRef> Plain = Doors(
    [
        "brinstar/big_pink_save_room|ToBigPink",
        "brinstar/billy_mays|ToBlueBrinstarBoulders",
        "brinstar/brinstar_reserve_tank|ToEarlySupers",
        "brinstar/dachora_energy_refill|ToDachora",
        "brinstar/etecoon_energy_tank|ToEtecoonSuper",
        "brinstar/etecoon_save|ToEtecoonEnergyTank",
        "brinstar/etecoon_super|ToEtecoonEnergyTank",
        "brinstar/first_missile|ToConstructionZone",
        "brinstar/green_brinstar_map|ToBrinstarPreMap",
        "brinstar/green_brinstar_missile_refill|ToGreenBrinstarFirefleas",
        "brinstar/green_brinstar_save|ToGreenBrinstarMainShaft",
        "brinstar/hopper_energy_tank|ToPinkBrinstarHoppers",
        "brinstar/kraid_refill|ToKraidEyeDoor",
        "brinstar/red_brinstar_save|ToCaterpillar",
        "brinstar/red_tower_refill|ToRedTower",
        "brinstar/spazer|ToBelowSpazer",
        "brinstar/varia_suit|ToKraid",
        "brinstar/warehouse_energy_tank|ToWarehouseZeela",
        "brinstar/warehouse_save|ToWarehouseKihunter",
        "crateria/crateria_map|ToPreMapFlyway",
        "crateria/crateria_save|ToParlor",
        "crateria/final_missile|ToFinalMissileBombway",
        "crateria/gauntlet_energy_tank|ToGauntletEntrance",
        "crateria/moat|ToCrateriaKihunter",
        "crateria/terminator|ToGreenPiratesShaft",
        "maridia/aqueduct_save|ToAqueduct",
        "maridia/draygon_save|ToColosseum",
        "maridia/draygon_save|ToMaridiaEnergyRefill",
        "maridia/east_pants|ToPants",
        "maridia/east_pants|ToShaktool",
        "maridia/forgotten_highway_save|ToMaridiaElevator",
        "maridia/glass_tunnel_save|ToGlassTunnel",
        "maridia/maridia_energy_refill|ToDraygonSave",
        "maridia/maridia_map|ToCrabHole",
        "maridia/maridia_missile_refill|ToHalfieClimb",
        "maridia/pants|ToEastPants",
        "maridia/pants|ToPants",
        "maridia/space_jump|ToDraygon",
        "norfair/bubble_mountain_save|ToBubbleMountain",
        "norfair/cathedral|ToRisingTide",
        "norfair/crocomire_escape|ToBusinessCenter",
        "norfair/crocomire_save|ToCrocomireSpeedway",
        "norfair/crumble_shaft|ToIceBeamGate",
        "norfair/frog_save|ToBusinessCenter",
        "norfair/frog_save|ToFrogSpeedway",
        "norfair/golden_torizo_energy_refill|ToScrewAttack",
        "norfair/golden_torizo|ToAcidStatue",
        "norfair/grapple_beam|ToPostCrocomireJump",
        "norfair/green_bubbles_missiles|ToBubbleMountain",
        "norfair/hi_jump_boots|ToHiJumpEnergyTank",
        "norfair/hi_jump_energy_tank|ToBusinessCenter",
        "norfair/ice_beam|ToIceBeamSnake",
        "norfair/lower_norfair_elevator_save|ToLowerNorfairElevator",
        "norfair/lower_norfair_escape_power_bombs|ToLowerNorfairFireflea",
        "norfair/lower_norfair_escape_power_bombs|ToLowerNorfairSpringBallMaze",
        "norfair/lower_norfair_save|ToRedKihunterShaft",
        "norfair/norfair_map|ToBusinessCenter",
        "norfair/post_crocomire_power_bombs|ToPostCrocomireFarming",
        "norfair/post_crocomire_save|ToPostCrocomireFarming",
        "norfair/ridley_energy_tank|ToRidley",
        "norfair/screw_attack|ToGoldenTorizo",
        "norfair/speed_booster_hall|ToSpeedBooster",
        "norfair/speed_booster|ToSpeedBoosterHall",
        "norfair/upper_norfair_refill|ToAcidSnakesTunnel",
        "norfair/upper_norfair_refill|ToSpikyAcidSnakesTunnel",
        "norfair/wave_beam|ToDoubleChamber",
        "tourian/mother_brain_save|ToRinkaShaft",
        "tourian/tourian_recharge|ToSeaweed",
        "tourian/upper_tourian_save|ToTourianFirst",
        "wrecked_ship/gravity_suit|ToBowlingAlley",
        "wrecked_ship/gravity_suit|ToWestOcean",
        "wrecked_ship/wrecked_ship_map|ToBasement",
        "wrecked_ship/wrecked_ship_save|ToWreckedShipMainShaft",
        "wrecked_ship/wrecked_ship_west_super|ToWreckedShipMainShaft",
    ]);

    /// <summary>The doors that are another's over again, as the bridge through the West Ocean has the doors at its ends once more, each with the door whose cap it has.</summary>
    private static readonly Dictionary<ExitRef, ExitRef> Follows = new()
    {
        [PoolMap.ExitOf("crateria/west_ocean|ToMoatAt80x38")] = PoolMap.ExitOf("crateria/west_ocean|ToMoat"),
        [PoolMap.ExitOf("crateria/west_ocean|ToWreckedShipEntranceAt95x38")] = PoolMap.ExitOf("crateria/west_ocean|ToWreckedShipEntrance"),
    };

    private readonly List<ExitRef> _plain;
    private readonly Dictionary<ExitRef, (int X, int Y)> _dealt;

    /// <summary>The rules for the world whose doors that have a cap are <paramref name="capped"/>, each with the cell of its room's map it stands in.</summary>
    /// <exception cref="InvalidOperationException">A door the rules name has no cap in the world.</exception>
    public DoorRules(IReadOnlyDictionary<ExitRef, (int X, int Y)> capped)
    {
        ArgumentNullException.ThrowIfNull(capped);
        List<ExitRef> missing = [.. Kept.Concat(Plain).Concat(Follows.Keys).Concat(Follows.Values).Where(door => !capped.ContainsKey(door))];
        if (missing.Count > 0)
            throw new InvalidOperationException($"No cap stands at the doors {string.Join(", ", missing)}, which the rules of doors name.");
        _plain = [.. Plain];
        _dealt = capped.Where(door => !Kept.Contains(door.Key) && !Plain.Contains(door.Key) && !Follows.ContainsKey(door.Key)).ToDictionary();
    }

    /// <summary>
    /// The doors of those that are grey in a randomizer game alone, as Map Rando's patches make them (#5007), each with what
    /// its opening is remembered by: green on the cartridge, Spore Spawn's, and blue, the Metal Pirates'.
    /// </summary>
    public static IReadOnlyDictionary<ExitRef, string> MadeGrey { get; } = new Dictionary<ExitRef, string>
    {
        [PoolMap.ExitOf("brinstar/spore_spawn|ToSporeSpawnKihunters")] = "spore_spawn_grey_door_facing_up",
        [PoolMap.ExitOf("norfair/metal_pirates|ToWasteland")] = "metal_pirates_grey_door_facing_left",
    };

    /// <summary>Whether <paramref name="door"/> keeps its own cap.</summary>
    public static bool Keeps(ExitRef door) => Kept.Contains(door);

    /// <summary>
    /// The caps of the world whose exits lead as <paramref name="leadsTo"/> says: so many pairs of doors dealt each
    /// colour as <paramref name="counts"/> gives, drawn by <paramref name="random"/> from the pairs that lead to each
    /// other and may both be dealt one, and every other door blue. A pair drawn one of whose doors stands in a cell of its
    /// room another colour was dealt in stays blue, as Map Rando leaves it, so that the map shows one colour a cell.
    /// </summary>
    public DealtDoors Deal(Func<ExitRef, ExitRef?> leadsTo, IReadOnlyDictionary<DoorColour, int> counts, Random random)
    {
        ArgumentNullException.ThrowIfNull(leadsTo);
        ArgumentNullException.ThrowIfNull(counts);
        ArgumentNullException.ThrowIfNull(random);
        var caps = new Dictionary<ExitRef, DealtCap>();
        foreach (ExitRef door in _plain.Concat(_dealt.Keys).Where(door => leadsTo(door) is not null))
            caps.Add(door, DealtCap.Blue);

        var pairs = new List<(ExitRef One, ExitRef Other)>();
        foreach (ExitRef one in _dealt.Keys.OrderBy(door => door.Written, StringComparer.Ordinal))
        {
            if (leadsTo(one) is { } other && _dealt.ContainsKey(other) && leadsTo(other) == one && string.CompareOrdinal(one.Written, other.Written) < 0)
                pairs.Add((one, other));
        }

        DoorColour[] colours = [.. counts.OrderBy(count => count.Key).SelectMany(count => Enumerable.Repeat(count.Key, count.Value))];
        if (colours.Length > pairs.Count)
        {
            random.Shuffle(colours);
            colours = colours[..pairs.Count];
        }

        (ExitRef One, ExitRef Other)[] drawn = [.. pairs];
        random.Shuffle(drawn);
        var coloured = new HashSet<(string Room, (int X, int Y) Cell)>();
        for (int at = 0; at < colours.Length; at++)
        {
            (ExitRef one, ExitRef other) = drawn[at];
            (string, (int, int)) here = (one.Room, _dealt[one]), there = (other.Room, _dealt[other]);
            if (coloured.Contains(here) || coloured.Contains(there))
                continue;
            coloured.Add(here);
            coloured.Add(there);
            var cap = new DealtCap(colours[at], $"door opened: {one.Written}");
            (caps[one], caps[other]) = (cap, cap);
        }

        foreach ((ExitRef door, ExitRef main) in Follows)
        {
            if (caps.TryGetValue(main, out DealtCap? cap))
                caps.Add(door, cap);
        }

        return new DealtDoors(caps);
    }

    private static HashSet<ExitRef> Doors(string[] written) => [.. written.Select(PoolMap.ExitOf)];
}

/// <summary>The cap a door was dealt.</summary>
/// <param name="Colour">Its colour.</param>
/// <param name="RememberedAs">What its opening is remembered by, the same for both doors of a pair, so that one opened is open from its other side too; empty for a blue one.</param>
public sealed record DealtCap(DoorColour Colour, string RememberedAs)
{
    /// <summary>A blue cap.</summary>
    public static DealtCap Blue { get; } = new(DoorColour.Blue, "");
}

/// <summary>The caps dealt to the doors of one world (<see cref="DoorRules.Deal"/>).</summary>
/// <param name="caps">The cap of every door that leads anywhere, has one and does not keep its own.</param>
public sealed class DealtDoors(IReadOnlyDictionary<ExitRef, DealtCap> caps)
{
    /// <summary>The cap of every door that leads anywhere, has one and does not keep its own.</summary>
    public IReadOnlyDictionary<ExitRef, DealtCap> Caps { get; } = caps;
}
