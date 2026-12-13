using Engine.World;

namespace Game.Randomizer;

/// <summary>
/// Shuffles the doors between areas, as VARIA's area randomizer does: every pair of doors that joins two areas and
/// leads both ways is parted, and each door is joined anew to another of its kind, a door Samus leaves by going right
/// to one she leaves by going left, one up to one down, an elevator to an elevator. The doors of the areas the
/// settings keep as they are (<see cref="RandomizerSettings.KeptAreas"/>), and every door within an area, stay as
/// authored; a further block of a door's own doorway follows the door.
/// </summary>
public static class AreaShuffle
{
    /// <summary>Where every exit of the world leads once the doors between its areas are shuffled by <paramref name="random"/>.</summary>
    public static Dictionary<ExitRef, ExitRef?> Leads(Logic logic, WorldIndex index, RandomizerSettings settings, Random random)
    {
        ArgumentNullException.ThrowIfNull(logic);
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);
        var leads = new Dictionary<ExitRef, ExitRef?>(index.Authored.Leads);
        List<AuthoredDoor> shuffled = [.. index.Exits.OfType<AuthoredDoor>().Where(door => IsShuffled(door, logic, index, settings)).OrderBy(door => door.Ref.Written, StringComparer.Ordinal)];
        foreach (IGrouping<string, AuthoredDoor> kind in shuffled.GroupBy(door => KindOf(door, index)))
        {
            List<AuthoredDoor> leaving = [.. kind.Where(door => door.Travel is Door.Way.Right or Door.Way.Down)];
            List<AuthoredDoor> meeting = [.. kind.Where(door => door.Travel is Door.Way.Left or Door.Way.Up).OrderBy(_ => random.Next())];
            if (leaving.Count != meeting.Count)
                throw new InvalidOperationException($"The doors between areas of the kind {kind.Key} do not pair: {leaving.Count} one way, {meeting.Count} the other.");
            for (int pair = 0; pair < leaving.Count; pair++)
            {
                leads[leaving[pair].Ref] = meeting[pair].Ref;
                leads[meeting[pair].Ref] = leaving[pair].Ref;
            }
        }

        // A further block of a door's own doorway leads where the door leads.
        HashSet<ExitRef> moved = [.. shuffled.Select(door => door.Ref)];
        foreach (AuthoredExit exit in index.Exits)
        {
            if (moved.Contains(exit.Ref) || exit.LeadsTo is not { } authored)
                continue;
            AuthoredDoor? main = shuffled.FirstOrDefault(door => door.Ref.Room == exit.Ref.Room && door.LeadsTo == authored);
            if (main is not null)
                leads[exit.Ref] = leads[main.Ref];
        }

        return leads;
    }

    /// <summary>Whether <paramref name="door"/> is one the shuffle joins anew: a door of the logic between two areas neither of them kept, which leads both ways.</summary>
    private static bool IsShuffled(AuthoredDoor door, Logic logic, WorldIndex index, RandomizerSettings settings)
    {
        if (door.LeadsTo is not { } to || !logic.TryNodeOf(door.Ref, out _) || !logic.TryNodeOf(to, out _))
            return false;
        if (index.Exit(to).LeadsTo != door.Ref)
            return false;
        string area = index.AreaOf(door.Ref.Room), other = index.AreaOf(to.Room);
        return area != other && !settings.KeptAreas.Contains(area) && !settings.KeptAreas.Contains(other);
    }

    /// <summary>The kind of door <paramref name="door"/> is: across, or up and down, by a ride of an elevator or not.</summary>
    private static string KindOf(AuthoredDoor door, WorldIndex index) => door.Travel switch
    {
        Door.Way.Right or Door.Way.Left => "across",
        // A door arrived through with no step of Samus's own is an elevator's, whose ride carries her.
        _ => door.SamusStep == 0 || ((AuthoredDoor)index.Exit(door.LeadsTo!.Value)).SamusStep == 0 ? "elevator" : "up and down",
    };
}
