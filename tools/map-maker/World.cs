using System.Text.Json;
using Game.Randomizer;

namespace MapMaker;

/// <summary>
/// An end of a room that the map joins: a door, a fall through sand or the way in such a fall comes to. Map Rando's "door".
/// </summary>
internal sealed class End
{
    /// <summary>Its number among every end: those left to the left, then right, up and down, each in the order of their rooms ("door variant").</summary>
    public required int Id { get; init; }

    /// <summary>The way it is left by: 0 left, 1 right, 2 up, 3 down.</summary>
    public required int Way { get; init; }

    /// <summary>Its kind: 0 a door, 1 an elevator's, 2 sand's. An end is joined only to one of its kind.</summary>
    public required int Kind { get; init; }

    /// <summary>The piece it belongs to.</summary>
    public required Piece Piece { get; init; }

    /// <summary>The cell of its piece it lies in.</summary>
    public required (int X, int Y) At { get; init; }

    /// <summary>The number of its piece's part it is a door of, among every part of every piece.</summary>
    public required int Part { get; init; }

    /// <summary>The exit of this game's it is.</summary>
    public Exit Exit { get; set; } = null!;

    /// <summary>The cell beyond it.</summary>
    public (int X, int Y) Beyond => (At.X + Outward[Way].X, At.Y + Outward[Way].Y);

    /// <summary>The edge of a cell it lies on, the same for two ends that meet: the cell right of it or below it, and whether it is passed up or down ("door location").</summary>
    public (int X, int Y, int Upright) Edge => (At.X + (Way == 1 ? 1 : 0), At.Y + (Way == 3 ? 1 : 0), Way >> 1);

    /// <summary>The ends it may be joined to: those that meet it, of pieces that then do not clash with its own (door_variant_compatibility).</summary>
    public End[] Compatible { get; set; } = [];

    private static readonly (int X, int Y)[] Outward = [(-1, 0), (1, 0), (0, -1), (0, 1)];
}

/// <summary>
/// One room of Map Rando's, laid on the map as one: a room of this game, or two that are parts of one there. The Toilet
/// is one like any other.
/// </summary>
internal sealed class Piece
{
    /// <summary>Its number: its place among Map Rando's rooms.</summary>
    public required int Id { get; init; }

    /// <summary>Its name there.</summary>
    public required string Name { get; init; }

    /// <summary>Its cells, from its top-left one.</summary>
    public required (int X, int Y)[] Cells { get; init; }

    /// <summary>Whether it has a cell, by row and column.</summary>
    public required bool[,] Map { get; init; }

    /// <summary>The columns of it the Toilet may cross ("toilet_crossing_x").</summary>
    public required HashSet<int> ToiletColumns { get; init; }

    /// <summary>The first of its parts' numbers, and how many it has.</summary>
    public required int FirstPart { get; init; }

    public required int PartCount { get; init; }

    /// <summary>How far it is from each of its parts to each other within it: 0, or <see cref="Distances.None"/> where no way leads.</summary>
    public required byte[] PartDistances { get; init; }

    /// <summary>The area it must be in, as Map Rando's default landmarks have it, by its number; -1 for any.</summary>
    public required int Landmark { get; init; }

    /// <summary>Whether it is Phantoon's room or the Wrecked Ship's map or save room, which share an area.</summary>
    public required bool IsPhantoons { get; init; }

    public required bool HasMapStation { get; init; }

    public required bool HasSave { get; init; }

    /// <summary>Whether it refills Samus, the ship and the stations among what does.</summary>
    public required bool HasRefill { get; init; }

    public required bool HasRefillStation { get; init; }

    /// <summary>How much water and heat are in it, 0 to 3.</summary>
    public required int Water { get; init; }

    public required int Heat { get; init; }

    /// <summary>Its ends, in the order Map Rando's room has them.</summary>
    public List<End> Ends { get; } = [];

    /// <summary>Its rooms of this game, each with the cell of it that room's own first one is.</summary>
    public List<(Room Room, (int X, int Y) At)> Rooms { get; } = [];

    /// <summary>The box about its cells and those beyond its ends, its first cell among them.</summary>
    public (int X0, int Y0, int X1, int Y1) Box { get; set; }
}

/// <summary>A way a room of several parts lacks, which the map must give, by the numbers of the parts.</summary>
internal readonly record struct MissingWay(Piece Piece, int From, int To);

/// <summary>
/// The rooms as Map Rando's map generator has them, read from its own list of them (<see cref="ModelFiles.Rooms"/>) and
/// numbered as there, since its model knows each by its number; and the rooms and exits of this game each of them is.
/// </summary>
internal sealed class World
{
    /// <summary>The six areas the map is parted into, in Map Rando's order, each drawn on its own area's map.</summary>
    public static readonly string[] Areas = ["crateria", "brinstar", "norfair", "wrecked_ship", "maridia", "tourian"];

    /// <summary>The rooms Map Rando's default settings keep in an area (its "landmarks"), by their special type, with that area's number.</summary>
    private static readonly Dictionary<string, int> Landmarks = new(StringComparer.Ordinal)
    {
        ["ship"] = 0, ["kraid_boss"] = 1, ["ridley_boss"] = 2, ["phantoon_boss"] = 3, ["phantoon_map"] = 3, ["phantoon_save"] = 3,
        ["draygon_boss"] = 4, ["mother_brain"] = 5,
    };

    /// <summary>The area that stays as it is, being no part of Map Rando's maps.</summary>
    private const string KeptArea = "ceres";

    private const int Door = 0, Elevator = 1, Sand = 2;

    public World(Scenes scenes, string roomsFile, IReadOnlyDictionary<string, string> logicNames)
    {
        Scenes = scenes;
        Kept = [.. scenes.Rooms.Values.Where(room => room.Area == KeptArea)];
        var special = new Dictionary<string, Piece>(StringComparer.Ordinal);
        ReadRooms(roomsFile, special);
        Start = special["ship"];
        PhantoonBoss = special["phantoon_boss"];
        PhantoonMap = special["phantoon_map"];
        PhantoonSave = special["phantoon_save"];
        Toilet = special["toilet"];
        Dictionary<string, Piece> pieceOf = PlaceRooms(logicNames);
        ReadExits(pieceOf);
        foreach (End end in Ends)
        {
            end.Compatible = [.. Ends.Where(other => other.Piece != end.Piece && other.Way == (end.Way ^ 1) && other.Kind == end.Kind
                && !Clash(end.Piece, other.Piece, (end.Beyond.X - other.At.X, end.Beyond.Y - other.At.Y)))];
        }
    }

    public Scenes Scenes { get; }

    /// <summary>Every room of Map Rando's.</summary>
    public Piece[] Pieces { get; private set; } = [];

    /// <summary>Every end.</summary>
    public End[] Ends { get; private set; } = [];

    /// <summary>The number of the first end left each way.</summary>
    public int[] FirstEnd { get; } = new int[4];

    /// <summary>The room with the ship, which the map is begun with, as Map Rando begins one for a game that starts there.</summary>
    public Piece Start { get; }

    public Piece PhantoonBoss { get; }

    public Piece PhantoonMap { get; }

    public Piece PhantoonSave { get; }

    public Piece Toilet { get; }

    /// <summary>The rooms that stay as they are.</summary>
    public List<Room> Kept { get; }

    /// <summary>How many parts the pieces have, all together.</summary>
    public int PartCount { get; private set; }

    /// <summary>Every way a room of several parts lacks ("missing_connections").</summary>
    public MissingWay[] Missing { get; private set; } = [];

    /// <summary>Where each exit that the map does not join leads, -1 for one that it does, or that leads nowhere.</summary>
    public int[] Fixed { get; private set; } = [];

    /// <summary>The further blocks of a doorway, each with the door it follows.</summary>
    public List<(int Exit, int Main)> Follows { get; } = [];

    /// <summary>Whether the Toilet, at <paramref name="toilet"/>, crosses a piece at <paramref name="at"/> (room_crosses_toilet).</summary>
    public static bool Crosses(Piece piece, (int X, int Y) at, (int X, int Y) toilet)
    {
        // The Toilet's own cells are its first and last two; it passes through the six between.
        const int from = 2, to = 7;
        int column = toilet.X - at.X;
        if ((uint)column >= (uint)piece.Map.GetLength(1))
            return false;
        for (int open = from; open <= to; open++)
        {
            int row = toilet.Y + open - at.Y;
            if ((uint)row < (uint)piece.Map.GetLength(0) && piece.Map[row, column])
                return true;
        }

        return false;
    }

    private void ReadRooms(string roomsFile, Dictionary<string, Piece> special)
    {
        string[] ways = ["left", "right", "up", "down"];
        using JsonDocument rooms = JsonDocument.Parse(File.ReadAllText(roomsFile));
        int[] count = new int[ways.Length];
        foreach (JsonElement door in rooms.RootElement.EnumerateArray().SelectMany(room => room.GetProperty("doors").EnumerateArray()).SelectMany(part => part.EnumerateArray()))
            count[Array.IndexOf(ways, door.GetProperty("direction").GetString())]++;
        for (int way = 1; way < ways.Length; way++)
            FirstEnd[way] = FirstEnd[way - 1] + count[way - 1];
        Ends = new End[count.Sum()];
        int[] next = [.. FirstEnd];
        var pieces = new List<Piece>();
        var missing = new List<MissingWay>();
        foreach (JsonElement room in rooms.RootElement.EnumerateArray())
        {
            JsonElement[] rows = [.. room.GetProperty("map").EnumerateArray()];
            var map = new bool[rows.Length, rows[0].GetArrayLength()];
            var cells = new List<(int, int)>();
            for (int y = 0; y < rows.Length; y++)
            {
                for (int x = 0; x < map.GetLength(1); x++)
                {
                    map[y, x] = rows[y][x].GetInt32() != 0;
                    if (map[y, x])
                        cells.Add((x, y));
                }
            }

            JsonElement[] parts = [.. room.GetProperty("doors").EnumerateArray()];
            string? type = room.TryGetProperty("special_type", out JsonElement named) ? named.GetString() : null;
            bool Is(string property) => room.TryGetProperty(property, out JsonElement value) && value.GetBoolean();
            int Tier(string property) => room.TryGetProperty(property, out JsonElement value) ? value.GetInt32() : 0;
            var piece = new Piece
            {
                Id = pieces.Count,
                Name = room.GetProperty("name").GetString()!,
                Cells = [.. cells],
                Map = map,
                ToiletColumns = [.. room.GetProperty("toilet_crossing_x").EnumerateArray().Select(column => column.GetInt32())],
                FirstPart = PartCount,
                PartCount = parts.Length,
                PartDistances = PartDistances(parts.Length, Ways(room, "connections")),
                Landmark = type is not null ? Landmarks.GetValueOrDefault(type, -1) : -1,
                IsPhantoons = type is "phantoon_boss" or "phantoon_map" or "phantoon_save",
                HasMapStation = Is("map_station"),
                HasSave = Is("save"),
                HasRefill = Is("refill"),
                HasRefillStation = Is("refill_station"),
                Water = Tier("water"),
                Heat = Tier("heat"),
            };
            pieces.Add(piece);
            if (type is not null)
                special.Add(type, piece);
            for (int part = 0; part < parts.Length; part++)
            {
                foreach (JsonElement door in parts[part].EnumerateArray())
                {
                    int way = Array.IndexOf(ways, door.GetProperty("direction").GetString());
                    var end = new End
                    {
                        Id = next[way]++,
                        Way = way,
                        Kind = door.GetProperty("kind").GetInt32(),
                        Piece = piece,
                        At = (door.GetProperty("x").GetInt32(), door.GetProperty("y").GetInt32()),
                        Part = PartCount + part,
                    };
                    piece.Ends.Add(end);
                    Ends[end.Id] = end;
                }
            }

            (int X, int Y)[] spanned = [(0, 0), .. piece.Cells, .. piece.Ends.Select(end => end.Beyond)];
            piece.Box = (spanned.Min(cell => cell.X), spanned.Min(cell => cell.Y), spanned.Max(cell => cell.X), spanned.Max(cell => cell.Y));
            missing.AddRange(Ways(room, "missing_connections").Select(way => new MissingWay(piece, PartCount + way.From, PartCount + way.To)));
            PartCount += parts.Length;
        }

        Pieces = [.. pieces];
        Missing = [.. missing];
    }

    private static (int From, int To)[] Ways(JsonElement room, string property) =>
        [.. room.GetProperty(property).EnumerateArray().Select(way => (way[0].GetInt32(), way[1].GetInt32()))];

    /// <summary>How far each part of a room is from each other within it (room_part_distances): passing within a room is no distance.</summary>
    private static byte[] PartDistances(int parts, (int From, int To)[] ways)
    {
        byte[] distances = new byte[parts * parts];
        Array.Fill(distances, Distances.None);
        for (int part = 0; part < parts; part++)
            distances[part * parts + part] = 0;
        foreach ((int from, int to) in ways)
            distances[from * parts + to] = 0;
        for (int via = 0; via < parts; via++)
        {
            for (int from = 0; from < parts; from++)
            {
                for (int to = 0; to < parts; to++)
                {
                    if (distances[from * parts + via] == 0 && distances[via * parts + to] == 0)
                        distances[from * parts + to] = 0;
                }
            }
        }

        return distances;
    }

    /// <summary>Finds which piece each room of this game is of, and where in it; its cells are those of its rooms.</summary>
    private Dictionary<string, Piece> PlaceRooms(IReadOnlyDictionary<string, string> logicNames)
    {
        Dictionary<string, Piece> byName = Pieces.ToDictionary(piece => piece.Name, StringComparer.Ordinal);
        var pieceOf = new Dictionary<string, Piece>(StringComparer.Ordinal);
        foreach (Room room in Scenes.Rooms.Values.Where(room => room.Area != KeptArea))
        {
            Room first = RoomNames.Merged.TryGetValue(PoolMap.NameOf(room.Scene), out string? whole) ? Scenes.Rooms[PoolMap.SceneOf(whole)] : room;
            Piece piece = byName[RoomNames.Of(first.Scene, logicNames[first.Scene])];
            piece.Rooms.Add((room, (room.Cell.X - first.Cell.X, room.Cell.Y - first.Cell.Y)));
            pieceOf.Add(room.Scene, piece);
        }

        foreach (Piece piece in Pieces)
        {
            HashSet<(int, int)> cells = [.. piece.Rooms.SelectMany(each => each.Room.Shape.Select(cell => (cell.X + each.At.X, cell.Y + each.At.Y)))];
            if (!cells.SetEquals(piece.Cells))
                throw new InvalidDataException($"{piece.Name} takes other cells than the rooms of this game it is: {string.Join(", ", piece.Rooms.Select(each => each.Room.Scene))}.");
        }

        return pieceOf;
    }

    /// <summary>
    /// Finds which exit of this game's each end is: doors that lead both ways, falls through sand and the ways in they come
    /// to. A door's further blocks of its doorway follow it, and one within a piece, or of a room that stays, leads where it did.
    /// </summary>
    private void ReadExits(Dictionary<string, Piece> pieceOf)
    {
        Dictionary<ExitRef, Exit> exits = Scenes.Exits.ToDictionary(exit => exit.Ref);
        Fixed = new int[Scenes.Exits.Count];
        Array.Fill(Fixed, -1);

        // This game's ways are 0 right, 1 left, 2 down, 3 up: each Map Rando's other of the pair.
        void Join(Exit exit, int kind, int way)
        {
            Piece piece = pieceOf[exit.Room];
            (Room room, (int X, int Y) at) = piece.Rooms.Single(each => each.Room.Scene == exit.Room);
            (int X, int Y) cell = kind == Elevator ? ShaftEnd(room, exit) : exit.Cell;
            End[] ends = [.. piece.Ends.Where(end => end.Way == way && end.Kind == kind && end.At == (cell.X + at.X, cell.Y + at.Y))];
            if (ends.Length != 1 || ends[0].Exit is not null)
                throw new InvalidDataException($"{exit.Written} is no one door of Map Rando's {piece.Name}.");
            ends[0].Exit = exit;
        }

        foreach (Exit exit in Scenes.Exits)
        {
            if (exit.To is not { } leadsTo)
                continue;
            if (!exits.TryGetValue(leadsTo, out Exit? target))
                throw new InvalidDataException($"{exit.Written} leads to {leadsTo}, which is no exit.");
            bool inside = !pieceOf.TryGetValue(exit.Room, out Piece? here) || !pieceOf.TryGetValue(leadsTo.Room, out Piece? there) || here == there;
            // Map Rando's rooms have no door where Pseudo Plasma Spark's side passage comes into the Plasma Spark Room, the one
            // way in of no doorway that is not through sand: a map joins it to nothing.
            if (target.WayIn && !inside && exit.Travel is (0 or 1))
                continue;
            if (target.WayIn && !inside)
            {
                Join(exit, Sand, exit.Travel ^ 1);
                Join(target, Sand, exit.Travel);
            }
            else if (!target.WayIn && target.To != exit.Ref
                && Scenes.Rooms[exit.Room].Exits.FirstOrDefault(other => other != exit && other.To == leadsTo && target.To == other.Ref) is { } main)
            {
                Follows.Add((exit.Id, main.Id));
            }
            else if (inside || target.WayIn || target.To != exit.Ref)
            {
                Fixed[exit.Id] = target.Id;
            }
            else
            {
                // A door arrived through with no step of Samus's own is an elevator's, whose ride carries her.
                Join(exit, exit.Travel is not (0 or 1) && (exit.Step == 0 || target.Step == 0) ? Elevator : Door, exit.Travel ^ 1);
            }
        }

        End[] without = [.. Ends.Where(end => end.Exit is null)];
        if (without.Length > 0)
            throw new InvalidDataException($"{without.Length} doors of Map Rando's are no exit of this game's, the first in {without[0].Piece.Name}.");
    }

    /// <summary>
    /// Whether a piece and another, so far from it, clash: their cells lie over each other, a door of one opens on the other
    /// where it has none to meet it, or one is the Toilet and crosses the other where it may not (slow_has_geometry_intersection).
    /// </summary>
    private bool Clash(Piece one, Piece other, (int X, int Y) by)
    {
        (int X, int Y) back = (-by.X, -by.Y);
        return one.Cells.Any(cell => Has(other, (cell.X - by.X, cell.Y - by.Y))) || OpensOn(one, other, by) || OpensOn(other, one, back)
            || (one == Toilet && Crosses(other, by, (0, 0)) && !other.ToiletColumns.Contains(back.X))
            || (other == Toilet && Crosses(one, (0, 0), by) && !one.ToiletColumns.Contains(by.X));

        static bool Has(Piece piece, (int X, int Y) cell) =>
            (uint)cell.Y < (uint)piece.Map.GetLength(0) && (uint)cell.X < (uint)piece.Map.GetLength(1) && piece.Map[cell.Y, cell.X];

        static bool OpensOn(Piece from, Piece on, (int X, int Y) by) => from.Ends.Any(end =>
            Has(on, (end.Beyond.X - by.X, end.Beyond.Y - by.Y))
            && !on.Ends.Any(met => met.Way == (end.Way ^ 1) && met.Kind == end.Kind && met.At == (end.Beyond.X - by.X, end.Beyond.Y - by.Y)));
    }

    /// <summary>The cell of its room's map an elevator's end is in, as Map Rando's maps place it: the end of its shaft.</summary>
    private static (int X, int Y) ShaftEnd(Room room, Exit exit)
    {
        int[] column = [.. room.Shape.Where(cell => cell.X == exit.Cell.X).Select(cell => cell.Y)];
        return (exit.Cell.X, exit.Travel == 2 ? column.Max() : column.Min());
    }
}
