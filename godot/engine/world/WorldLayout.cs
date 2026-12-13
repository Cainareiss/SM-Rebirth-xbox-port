namespace Engine.World;

/// <summary>
/// How the world of one game is put together: where each exit leads and what lies at each place an item lies. It is
/// a fixed fact of a game, the same for the whole of it: a game's file keeps it, and play asks it, never the rooms'
/// scenes, which are the template it was made from. The authored world (<see cref="WorldIndex.Authored"/>) is one
/// layout; any other is made from the index (<see cref="WorldIndex.Laid"/>), which checks it covers the whole world.
/// </summary>
public sealed class WorldLayout
{
    private readonly IReadOnlyDictionary<ExitRef, ExitRef?> _leads;
    private readonly IReadOnlyDictionary<string, string> _items;

    internal WorldLayout(IReadOnlyDictionary<ExitRef, ExitRef?> leads, IReadOnlyDictionary<string, string> items, bool isAuthored)
    {
        (_leads, _items, IsAuthored) = (leads, items, isAuthored);
    }

    /// <summary>Whether this is the world as its scenes give it.</summary>
    public bool IsAuthored { get; }

    /// <summary>Where every exit leads, by the exit: null for one that leads nowhere.</summary>
    public IReadOnlyDictionary<ExitRef, ExitRef?> Leads => _leads;

    /// <summary>The item type file at every place an item lies, by the name the place is remembered by.</summary>
    public IReadOnlyDictionary<string, string> Items => _items;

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
