using Godot;

namespace Engine.World;

/// <summary>Where a room lies on the maps: the area it is in and the map cell of its top-left corner.</summary>
/// <param name="Area">The name of the area; empty for a room on no map.</param>
/// <param name="MapCell">The map cell of the room's top-left corner.</param>
public readonly record struct RoomPlace(string Area, Vector2I MapCell)
{
    /// <summary>The place as a save writes it: the area, the column and the row, bars between them.</summary>
    public string Written => $"{Area}|{MapCell.X}|{MapCell.Y}";

    /// <summary>The place <paramref name="written"/> gives, as <see cref="Written"/> writes it.</summary>
    /// <exception cref="InvalidDataException">The text is not an area, a column and a row with bars between them.</exception>
    public static RoomPlace Read(string written)
    {
        ArgumentNullException.ThrowIfNull(written);
        string[] parts = written.Split('|');
        return parts.Length == 3 && int.TryParse(parts[1], out int column) && int.TryParse(parts[2], out int row)
            ? new RoomPlace(parts[0], new Vector2I(column, row))
            : throw new InvalidDataException($"\"{written}\" is not a room's place written as its area, column and row with bars between them.");
    }
}
