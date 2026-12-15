using Engine.Content;
using Engine.World;
using Engine.World.Objects;

namespace Game.Randomizer;

/// <summary>
/// The randomizer's files as the game's content gives them, its mods laid over it: the randomizer's logic reads them
/// from their text (<c>core/Rebirth.Randomizer</c>), so that the map maker reads them without Godot, and the game hands it
/// its content's. A file that cannot be read fails naming it.
/// </summary>
public static class RandomizerFiles
{
    /// <summary>Whether <paramref name="content"/> holds the randomizer: whether a mod switched on gives its settings.</summary>
    public static bool AreIn(ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Has(RandomizerSettings.File);
    }

    /// <summary>The settings <paramref name="content"/> gives.</summary>
    /// <exception cref="ContentException">No mod gives them, or they cannot be read.</exception>
    public static RandomizerSettings Settings(ContentLibrary content) => Read(content, RandomizerSettings.File, RandomizerSettings.Read);

    /// <summary>The logic <paramref name="content"/> gives.</summary>
    /// <exception cref="ContentException">No mod gives it, or it cannot be read.</exception>
    public static Logic Logic(ContentLibrary content) => Read(content, RandomizerSettings.LogicFile, Randomizer.Logic.Read);

    /// <summary>The escape's timings <paramref name="content"/> gives.</summary>
    /// <exception cref="ContentException">No mod gives them, or they cannot be read.</exception>
    public static EscapeTimes Escape(ContentLibrary content) => Read(content, RandomizerSettings.EscapeFile, EscapeTimes.Read);

    /// <summary>The maps MAP draws from that <paramref name="content"/> gives.</summary>
    /// <exception cref="ContentException">No mod gives them, they cannot be read, or there are none.</exception>
    public static MapPool Maps(ContentLibrary content) => Read(content, RandomizerSettings.MapsFile, MapPool.Read);

    /// <summary>What each item type of <paramref name="index"/>'s world gives, by its data file, as <paramref name="content"/> gives the types.</summary>
    /// <exception cref="ContentException">A type cannot be read.</exception>
    public static Dictionary<string, ItemGrant> Grants(ContentLibrary content, WorldIndex index)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(index);
        return index.ItemTypes.Values.Distinct(StringComparer.Ordinal).ToDictionary(file => file, file =>
        {
            ItemType type = ItemType.Read(content, file);
            return new ItemGrant(type.GrantsEquipment, type.Expands, type.ExpandsBy);
        }, StringComparer.Ordinal);
    }

    /// <summary>Where every room lies on <paramref name="map"/>, by its scene.</summary>
    /// <exception cref="InvalidDataException">A place is not written as one.</exception>
    public static Dictionary<string, RoomPlace> PlacesOf(this PoolMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return map.Places.ToDictionary(place => PoolMap.SceneOf(place.Key), place => RoomPlace.Read(place.Value), StringComparer.Ordinal);
    }

    /// <summary>The cells the rooms take on the maps of <paramref name="pool"/> that take others than their own, by their scenes (<see cref="WorldLayout.Shapes"/>).</summary>
    /// <exception cref="InvalidDataException">A room's cells are not written as such.</exception>
    public static Dictionary<string, IReadOnlyList<Godot.Vector2I>> ShapesOf(this MapPool pool)
    {
        ArgumentNullException.ThrowIfNull(pool);
        return pool.Shapes.ToDictionary(shape => PoolMap.SceneOf(shape.Key), shape => RoomCells.Read(shape.Value), StringComparer.Ordinal);
    }

    private static T Read<T>(ContentLibrary content, string file, Func<string, T> read)
    {
        ArgumentNullException.ThrowIfNull(content);
        T? made = default;
        content.ReadData(file, text =>
        {
            try
            {
                made = read(text);
            }
            catch (InvalidDataException exception)
            {
                throw new ContentException(file, exception.Message, exception);
            }
        });
        return made ?? throw new ContentException(file, "gives nothing.");
    }
}
