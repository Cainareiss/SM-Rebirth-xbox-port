using Engine.World;

namespace Game.Randomizer;

/// <summary>
/// Shuffles the doors between areas, as VARIA's area randomizer does: every pair of doors that joins two areas and
/// leads both ways is parted, and each door is joined anew to another of its kind, a door Samus leaves by going right
/// to one she leaves by going left, one up to one down, an elevator to an elevator. It shuffles the world it is given:
/// the authored one, or one MAP drew, whose areas are those its rooms are placed in. The doors of the areas the
/// settings keep as they are (<see cref="RandomizerSettings.KeptAreas"/>), and every door within an area, stay as
/// they were; a further block of a door's own doorway follows the door.
/// <para>
/// While a player holding everything does not reach every room, two pairs of a kind trade partners, a door reached
/// taking one that is not, as the maps of the pool are repaired as they are made: on a map MAP drew the doors between
/// areas are often all that hold the world together, many of them passable one way alone, and a pairing at random
/// almost never reaches it all.
/// </para>
/// </summary>
public static class AreaShuffle
{
    /// <summary>How many trades of partners are tried for each room more reached, before the shuffle is left as it is.</summary>
    private const int TradesTried = 40;

    /// <summary>
    /// Where every exit of the world leads once the doors between its areas are shuffled by <paramref name="random"/>:
    /// the world in which the exits lead as <paramref name="world"/> says and each room is in the area
    /// <paramref name="areaOf"/> gives, repaired toward a player holding <paramref name="everything"/> reaching every room.
    /// </summary>
    public static Dictionary<ExitRef, ExitRef?> Leads(
        Logic logic, WorldIndex index, IReadOnlyDictionary<ExitRef, ExitRef?> world, Func<string, string> areaOf, RandomizerSettings settings,
        Holdings everything, Random random)
    {
        ArgumentNullException.ThrowIfNull(logic);
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(areaOf);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(everything);
        ArgumentNullException.ThrowIfNull(random);
        var leads = new Dictionary<ExitRef, ExitRef?>(world);
        List<AuthoredDoor> shuffled = [.. index.Exits.OfType<AuthoredDoor>()
            .Where(door => IsShuffled(door, logic, world, areaOf, settings)).OrderBy(door => door.Ref.Written, StringComparer.Ordinal)];
        HashSet<ExitRef> moved = [.. shuffled.Select(door => door.Ref)];

        // Each pair is a door leaving right or down and the one it meets, of one kind.
        List<(string Kind, AuthoredDoor Leaving, AuthoredDoor Meeting)> pairs = [];
        foreach (IGrouping<string, AuthoredDoor> kind in shuffled.GroupBy(door => KindOf(door, index, world)))
        {
            List<AuthoredDoor> leaving = [.. kind.Where(door => door.Travel is Door.Way.Right or Door.Way.Down)];
            List<AuthoredDoor> meeting = [.. kind.Where(door => door.Travel is Door.Way.Left or Door.Way.Up).OrderBy(_ => random.Next())];
            if (leaving.Count != meeting.Count)
                throw new InvalidOperationException($"The doors between areas of the kind {kind.Key} do not pair: {leaving.Count} one way, {meeting.Count} the other.");
            for (int pair = 0; pair < leaving.Count; pair++)
                pairs.Add((kind.Key, leaving[pair], meeting[pair]));
        }

        // A further block of a door's own doorway leads where the door leads.
        List<(ExitRef Block, ExitRef Door)> follows = [];
        foreach (AuthoredExit exit in index.Exits)
        {
            if (moved.Contains(exit.Ref) || world[exit.Ref] is not { } was)
                continue;
            AuthoredDoor? main = shuffled.FirstOrDefault(door => door.Ref.Room == exit.Ref.Room && world[door.Ref] == was);
            if (main is not null)
                follows.Add((exit.Ref, main.Ref));
        }

        Dictionary<string, int> roomOf = Enumerable.Range(0, logic.Rooms.Count).ToDictionary(room => logic.Rooms[room].Scene, StringComparer.Ordinal);
        Lay();
        Reached reached = Reach();
        while (reached.Rooms.Count < logic.Rooms.Count)
        {
            // Two pairs of a kind trade partners where a door the player can leave by would take one of a room not reached.
            List<(int One, int Other)> trades = [];
            for (int one = 0; one < pairs.Count; one++)
            {
                for (int other = 0; other < pairs.Count; other++)
                {
                    if (one != other && pairs[one].Kind == pairs[other].Kind && ((CanLeave(pairs[one].Leaving) && !IsReached(pairs[other].Meeting)) || (CanLeave(pairs[one].Meeting) && !IsReached(pairs[other].Leaving))))
                        trades.Add((one, other));
                }
            }

            bool better = false;
            foreach ((int one, int other) in trades.OrderBy(_ => random.Next()).Take(TradesTried))
            {
                Trade(one, other);
                Lay();
                Reached after = Reach();
                if (after.Rooms.Count > reached.Rooms.Count)
                {
                    reached = after;
                    better = true;
                    break;
                }

                Trade(one, other);
            }

            if (!better)
                break;
        }

        Lay();
        return leads;

        void Lay()
        {
            foreach ((_, AuthoredDoor leaving, AuthoredDoor meeting) in pairs)
            {
                leads[leaving.Ref] = meeting.Ref;
                leads[meeting.Ref] = leaving.Ref;
            }

            foreach ((ExitRef block, ExitRef door) in follows)
                leads[block] = leads[door];
        }

        Reached Reach() => Traversal.Of(logic, exit => leads.TryGetValue(exit, out ExitRef? to) ? to : null, everything, settings);

        bool IsReached(AuthoredDoor door) => roomOf.TryGetValue(door.Ref.Room, out int room) && reached.Rooms.Contains(room);

        bool CanLeave(AuthoredDoor door) => reached.Left.Contains(door.Ref);

        void Trade(int one, int other) =>
            (pairs[one], pairs[other]) = ((pairs[one].Kind, pairs[one].Leaving, pairs[other].Meeting), (pairs[other].Kind, pairs[other].Leaving, pairs[one].Meeting));
    }

    /// <summary>Whether <paramref name="door"/> is one the shuffle joins anew: a door of the logic between two areas neither of them kept, which leads both ways.</summary>
    private static bool IsShuffled(
        AuthoredDoor door, Logic logic, IReadOnlyDictionary<ExitRef, ExitRef?> world, Func<string, string> areaOf, RandomizerSettings settings)
    {
        if (world[door.Ref] is not { } to || !logic.TryNodeOf(door.Ref, out _) || !logic.TryNodeOf(to, out _))
            return false;
        if (world[to] != door.Ref)
            return false;
        string area = areaOf(door.Ref.Room), other = areaOf(to.Room);
        return area != other && !settings.KeptAreas.Contains(area) && !settings.KeptAreas.Contains(other);
    }

    /// <summary>The kind of door <paramref name="door"/> is: across, or up and down, by a ride of an elevator or not.</summary>
    private static string KindOf(AuthoredDoor door, WorldIndex index, IReadOnlyDictionary<ExitRef, ExitRef?> world) => door.Travel switch
    {
        Door.Way.Right or Door.Way.Left => "across",
        // A door arrived through with no step of Samus's own is an elevator's, whose ride carries her.
        _ => door.SamusStep == 0 || ((AuthoredDoor)index.Exit(world[door.Ref]!.Value)).SamusStep == 0 ? "elevator" : "up and down",
    };
}
