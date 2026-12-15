using Game.Randomizer;

namespace MapMaker;

/// <summary>
/// The cells of the map each room takes on a randomizer's map, as Map Rando's rooms take them (map-gen's
/// room_definitions/zebes.json, each room's "map"): its own screens. On the cartridge's maps some rooms are given more, a
/// passage drawn between two rooms or an elevator's shaft, or fewer, a cell shared with another room being the other's; on
/// a map laid anew those lie elsewhere, and a room takes neither; the pool says so of them (<see cref="MapPool.Shapes"/>, #4956).
/// </summary>
internal static class RoomShapes
{
    /// <summary>The rooms whose cells differ, each named as the maps name it, its cells row by row from its top-left screen.</summary>
    private static readonly Dictionary<string, (int X, int Y)[]> Differing = new(StringComparer.Ordinal)
    {
        ["brinstar/spazer"] = Cells("#"),
        ["brinstar/caterpillar"] = Cells("#..", "#..", "#..", "###", "#..", "#..", "#..", "#.."),
        ["brinstar/morph_ball"] = Cells(".....#..", ".....#..", "########"),
        ["brinstar/green_brinstar_main_shaft"] = Cells("#...", "#...", "#...", "#...", "#...", "#...", "#...", "####", "#.#.", "#.#.", "###.", "..#."),
        ["brinstar/etecoon_energy_tank"] = Cells("##...", "#####"),
        ["brinstar/dachora"] = Cells("#######", "....#..", "....#..", "....#..", "....#..", "....#..", "#####.."),
        ["brinstar/warehouse_entrance"] = Cells("###", "##."),
        ["maridia/west_tunnel"] = Cells("#"),
        ["maridia/east_tunnel"] = Cells("####", "#..."),
        ["maridia/main_street"] = Cells("##.", "##.", "###", "##.", "##.", "##.", "###", "##."),
        ["maridia/toilet"] = Cells("#", "#", ".", ".", ".", ".", ".", ".", "#", "#"),
        ["norfair/crocomire_speedway"] = Cells("#####.......#", "...####.....#", "....#########"),
        ["tourian/tourian_first"] = Cells("#", "#", "#", "#"),
    };

    /// <summary>The cells the room of the scene <paramref name="scene"/> takes, from its top-left screen, <paramref name="own"/> being those the cartridge's map gives it.</summary>
    public static IReadOnlyList<(int X, int Y)> Of(string scene, IReadOnlyList<(int X, int Y)> own) =>
        Differing.GetValueOrDefault(PoolMap.NameOf(scene)) ?? own;

    /// <summary>Them as the pool writes them.</summary>
    public static IEnumerable<(string Room, string Written)> Written() => Differing.OrderBy(room => room.Key, StringComparer.Ordinal).Select(room => (room.Key,
        string.Join('/', Enumerable.Range(0, room.Value.Max(cell => cell.Y) + 1).Select(y =>
            string.Concat(Enumerable.Range(0, room.Value.Max(cell => cell.X) + 1).Select(x => room.Value.Contains((x, y)) ? '#' : '.'))))));

    private static (int X, int Y)[] Cells(params string[] rows) =>
        [.. rows.SelectMany((row, y) => row.Select((cell, x) => (Cell: cell, X: x, Y: y))).Where(each => each.Cell == '#').Select(each => (each.X, each.Y))];
}
