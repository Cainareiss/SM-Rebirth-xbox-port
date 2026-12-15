using Godot;

namespace Engine.World;

/// <summary>
/// The cells of the map a room takes, written as a world's file keeps them where they are not the room's own
/// (<see cref="WorldLayout.Shapes"/>): its rows from its top-left cell, parted by "/", each cell taken a "#" and each not a ".".
/// </summary>
public static class RoomCells
{
    private const char Taken = '#', Free = '.', RowEnd = '/';

    /// <summary>The cells <paramref name="written"/> writes, row by row.</summary>
    /// <exception cref="InvalidDataException">It writes no cell taken, or holds anything but cells and the ends of rows.</exception>
    public static IReadOnlyList<Vector2I> Read(string written)
    {
        ArgumentNullException.ThrowIfNull(written);
        var cells = new List<Vector2I>();
        string[] rows = written.Split(RowEnd);
        for (int y = 0; y < rows.Length; y++)
        {
            for (int x = 0; x < rows[y].Length; x++)
            {
                if (rows[y][x] == Taken)
                    cells.Add(new Vector2I(x, y));
                else if (rows[y][x] != Free)
                    throw new InvalidDataException($"\"{written}\" is not a room's cells, rows of \"{Taken}\" and \"{Free}\" parted by \"{RowEnd}\".");
            }
        }

        return cells.Count > 0 ? cells : throw new InvalidDataException($"\"{written}\" writes a room that takes no cell.");
    }

    /// <summary><paramref name="cells"/> written, none of them left of or above the room's top-left one.</summary>
    public static string Written(IReadOnlyList<Vector2I> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        return string.Join(RowEnd, Enumerable.Range(0, cells.Max(cell => cell.Y) + 1).Select(y =>
            string.Concat(Enumerable.Range(0, cells.Max(cell => cell.X) + 1).Select(x => cells.Contains(new Vector2I(x, y)) ? Taken : Free))));
    }
}
