using Engine.World;
using Godot;

namespace Game.Randomizer;

/// <summary>
/// Where each area of a world of MAP lies on the one map its rooms were laid on (#4928), for the pause screen and the HUD
/// to show the world as one map (<see cref="WorldLayout.JoinedAt"/>). The pool's maps (<see cref="MapPool"/>) lay every
/// room of Zebes on one map, part it into the six areas, and keep each area's rooms where they lie on its own area's map;
/// where each area lay on the whole is found again from the doors joined across areas, as the maps are made
/// (the map maker, <c>tools/map-maker</c>): two doors joined lead to each other, and each lies at the cell of the map one
/// step the way it leaves from the other's. A door's cell is the one its place in its room is in; an elevator's, the end
/// of its room's shaft. The maps laid with Map Rando's own cells for the rooms, which
/// say so (<see cref="MapPool.Shapes"/>), join a door at the cell it is left from (<see cref="AuthoredDoor.LeftFrom"/>); those
/// made before, at the one its place is in, which is another for one of Mt. Everest's. Doors that do not lead to each other (a fall through sand, a doorway's further blocks) join
/// nothing here.
/// </summary>
public static class JoinedMap
{
    /// <summary>Where the whole map's cells begin, as each area's own map leaves room for the HUD's map about its edges.</summary>
    private static readonly Vector2I FirstCell = new(2, 1);

    /// <summary>
    /// Where each area of Zebes lies on the one map of the world whose exits lead as <paramref name="leads"/> says and
    /// whose rooms lie as <paramref name="places"/> says, taking the cells <paramref name="shapes"/> says: how far its own map's cells are moved there. Ceres, laid apart,
    /// is not joined.
    /// </summary>
    /// <exception cref="InvalidDataException">Two doors joined across areas place an area apart, or an area of Zebes is joined to none.</exception>
    public static IReadOnlyDictionary<string, Vector2I> Offsets(
        WorldIndex index, IReadOnlyDictionary<ExitRef, ExitRef?> leads, IReadOnlyDictionary<string, RoomPlace> places,
        IReadOnlyDictionary<string, IReadOnlyList<Vector2I>> shapes)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(leads);
        ArgumentNullException.ThrowIfNull(places);
        Dictionary<ExitRef, AuthoredDoor> doors = index.Exits.OfType<AuthoredDoor>().ToDictionary(door => door.Ref);

        // Each pair of doors joined across areas says how far the one area lies from the other.
        var apart = new List<(string From, string To, Vector2I By, ExitRef Door)>();
        foreach ((ExitRef from, ExitRef? to) in leads)
        {
            if (to is not { } partner || !doors.TryGetValue(from, out AuthoredDoor? door) || !doors.TryGetValue(partner, out AuthoredDoor? other)
                || !leads.TryGetValue(partner, out ExitRef? back) || back != from)
                continue;
            RoomPlace here = places[from.Room], there = places[partner.Room];
            if (here.Area == there.Area || here.Area.Length == 0 || there.Area.Length == 0)
                continue;
            bool elevator = (door.Travel is Door.Way.Down or Door.Way.Up) && (door.SamusStep == 0 || other.SamusStep == 0);
            Vector2I by = here.MapCell + EndCell(index, shapes, door, elevator) + Step(door.Travel) - there.MapCell - EndCell(index, shapes, other, elevator);
            apart.Add((here.Area, there.Area, by, from));
        }

        string first = places[Data.Gunship.Room].Area;
        var offsets = new Dictionary<string, Vector2I>(StringComparer.Ordinal) { [first] = Vector2I.Zero };
        var reached = new Queue<string>([first]);
        while (reached.TryDequeue(out string? area))
        {
            foreach ((string _, string to, Vector2I by, ExitRef door) in apart.Where(each => each.From == area))
            {
                Vector2I at = offsets[area] + by;
                if (offsets.TryGetValue(to, out Vector2I placed))
                {
                    if (placed != at)
                        throw new InvalidDataException($"The door {door} places the area {to} at {at} on the one map, where another door joined to it placed it at {placed}.");
                    continue;
                }

                offsets[to] = at;
                reached.Enqueue(to);
            }
        }

        string[] zebes = [.. places.Values.Select(place => place.Area).Distinct().Where(area => area.Length > 0 && area != Data.Areas.Ceres).Order(StringComparer.Ordinal)];
        if (zebes.FirstOrDefault(area => !offsets.ContainsKey(area)) is { } apartArea)
            throw new InvalidDataException($"The area {apartArea} is joined by no door to the map of the area {first}.");

        // The whole begins where an area's own map's cells do.
        Vector2I least = places.Where(place => offsets.ContainsKey(place.Value.Area))
            .SelectMany(place => index.ShapeOf(place.Key, shapes).Select(cell => place.Value.MapCell + cell + offsets[place.Value.Area]))
            .Aggregate(new Vector2I(int.MaxValue, int.MaxValue), (low, cell) => new Vector2I(Math.Min(low.X, cell.X), Math.Min(low.Y, cell.Y)));
        Vector2I shift = FirstCell - least;
        return offsets.Where(offset => zebes.Contains(offset.Key)).ToDictionary(offset => offset.Key, offset => offset.Value + shift, StringComparer.Ordinal);
    }

    /// <summary>The cell of its room's map, from the room's top-left one, that <paramref name="door"/> joins the next room at.</summary>
    /// <exception cref="InvalidDataException">An elevator's room has no cell of its map in the elevator's column.</exception>
    private static Vector2I EndCell(WorldIndex index, IReadOnlyDictionary<string, IReadOnlyList<Vector2I>> shapes, AuthoredDoor door, bool elevator)
    {
        Vector2I size = index.CellSizeOf(door.Ref.Room);
        Vector2I cell = shapes.Count > 0 ? door.LeftFrom(size) : door.CellAt(size);
        if (!elevator)
            return cell;
        int[] column = [.. index.ShapeOf(door.Ref.Room, shapes).Where(own => own.X == cell.X).Select(own => own.Y)];
        if (column.Length == 0)
            throw new InvalidDataException($"The elevator {door.Ref}'s room has no cell of its map in its column {cell.X}.");
        return new Vector2I(cell.X, door.Travel == Door.Way.Down ? column.Max() : column.Min());
    }

    /// <summary>The step on the map the way <paramref name="travel"/> leaves by.</summary>
    private static Vector2I Step(Door.Way travel) => travel switch
    {
        Door.Way.Right => Vector2I.Right,
        Door.Way.Left => Vector2I.Left,
        Door.Way.Down => Vector2I.Down,
        Door.Way.Up => Vector2I.Up,
        _ => throw new InvalidOperationException($"A door leaves by {travel}, which is no way a door has."),
    };
}
