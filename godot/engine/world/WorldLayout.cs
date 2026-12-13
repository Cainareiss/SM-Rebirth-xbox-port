namespace Engine.World;

/// <summary>
/// How the world of one game is put together: where each exit leads, what lies at each place an item lies, and where
/// each room lies on the maps (<see cref="PlaceOf"/>). It is
/// a fixed fact of a game, the same for the whole of it: a game's file keeps it, and play asks it, never the rooms'
/// scenes, which are the template it was made from. The authored world (<see cref="WorldIndex.Authored"/>) is one
/// layout; any other is made from the index (<see cref="WorldIndex.Laid"/>), which checks it covers the whole world.
/// </summary>
public sealed class WorldLayout
{
    private readonly IReadOnlyDictionary<ExitRef, ExitRef?> _leads;
    private readonly IReadOnlyDictionary<string, string> _items;
    private readonly IReadOnlyDictionary<string, RoomPlace> _places;

    internal WorldLayout(
        IReadOnlyDictionary<ExitRef, ExitRef?> leads, IReadOnlyDictionary<string, string> items, IReadOnlyDictionary<string, RoomPlace> places,
        bool isAuthored)
    {
        (_leads, _items, _places, IsAuthored) = (leads, items, places, isAuthored);
    }

    /// <summary>Whether this is the world as its scenes give it.</summary>
    public bool IsAuthored { get; }

    /// <summary>Where every exit leads, by the exit: null for one that leads nowhere.</summary>
    public IReadOnlyDictionary<ExitRef, ExitRef?> Leads => _leads;

    /// <summary>The item type file at every place an item lies, by the name the place is remembered by.</summary>
    public IReadOnlyDictionary<string, string> Items => _items;

    /// <summary>Where every room lies on the maps, by its scene.</summary>
    public IReadOnlyDictionary<string, RoomPlace> Places => _places;

    /// <summary>
    /// Where the room of the scene <paramref name="room"/> lies on the maps: the area whose map draws it, whose
    /// explored cells it marks and whose map station reveals it, and the cell of its top-left corner there.
    /// </summary>
    /// <exception cref="InvalidOperationException">The world has no such room.</exception>
    public RoomPlace PlaceOf(string room) =>
        _places.TryGetValue(room, out RoomPlace place)
            ? place
            : throw new InvalidOperationException($"The world has no room \"{room}\".");

    /// <summary>The exit <paramref name="from"/> leads to; null when it leads nowhere.</summary>
    /// <exception cref="InvalidOperationException">The world has no such exit.</exception>
    public ExitRef? LeadsTo(ExitRef from) =>
        _leads.TryGetValue(from, out ExitRef? to)
            ? to
            : throw new InvalidOperationException($"The world has no exit {from}.");

    /// <summary>The item type file of what lies at the place remembered as <paramref name="location"/>.</summary>
    /// <exception cref="InvalidOperationException">No item lies at a place of that name.</exception>
    public string ItemAt(string location) =>
        _items.TryGetValue(location, out string? type)
            ? type
            : throw new InvalidOperationException($"No item of the world lies at a place remembered as \"{location}\".");
}
