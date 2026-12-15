using System.Runtime.CompilerServices;
using Engine.Content;
using Engine.Core;
using Engine.World.Objects;
using Godot;

namespace Engine.World;

/// <summary>
/// The world as its rooms' scenes give it: every exit as authored, every place an item lies, the place of every room on
/// the maps and its shape there, and the room of every entry point, read from every room of the game once. It is the
/// template a game's layout is made from (<see cref="Authored"/>, <see cref="Laid"/>), and what a passage between rooms
/// knows of an exit before its room is made (<see cref="Exit"/>).
/// </summary>
public sealed class WorldIndex
{
    private readonly Dictionary<ExitRef, AuthoredExit> _exits;
    private readonly Dictionary<string, string> _itemTypes;
    private readonly Dictionary<string, RoomPlace> _places;
    private readonly Dictionary<string, (IReadOnlyList<Vector2I> Cells, Vector2I CellSize)> _shapes;
    private readonly Dictionary<string, string> _entryRooms;

    private WorldIndex(
        Dictionary<ExitRef, AuthoredExit> exits, Dictionary<string, string> itemTypes, Dictionary<string, RoomPlace> places,
        Dictionary<string, (IReadOnlyList<Vector2I> Cells, Vector2I CellSize)> shapes, Dictionary<string, string> entryRooms)
    {
        (_exits, _itemTypes, _places, _shapes, _entryRooms) = (exits, itemTypes, places, shapes, entryRooms);
        Authored = new WorldLayout(
            exits.Values.ToDictionary(exit => exit.Ref, exit => exit.LeadsTo),
            new Dictionary<string, string>(itemTypes, StringComparer.Ordinal),
            new Dictionary<string, RoomPlace>(places, StringComparer.Ordinal),
            new Dictionary<string, Vector2I>(StringComparer.Ordinal),
            new Dictionary<string, IReadOnlyList<Vector2I>>(StringComparer.Ordinal),
            new Dictionary<ExitRef, ExitHead>(),
            isAuthored: true);
    }

    /// <summary>The world as its scenes give it.</summary>
    public WorldLayout Authored { get; }

    /// <summary>Every exit of the world, as authored.</summary>
    public IReadOnlyCollection<AuthoredExit> Exits => _exits.Values;

    /// <summary>The item type file authored at every place an item lies, by the name the place is remembered by.</summary>
    public IReadOnlyDictionary<string, string> ItemTypes => _itemTypes;

    /// <summary>Every room of the world, by its scene.</summary>
    public IReadOnlyCollection<string> Rooms => _places.Keys;

    /// <summary>The place on the maps of the room of the scene <paramref name="room"/>, as its scene gives it.</summary>
    /// <exception cref="InvalidOperationException">The world has no such room.</exception>
    public RoomPlace PlaceOf(string room) =>
        _places.TryGetValue(room, out RoomPlace place)
            ? place
            : throw new InvalidOperationException($"The world has no room \"{room}\".");

    /// <summary>
    /// The cells of its map that are the room of the scene <paramref name="room"/>'s own, from its top-left cell
    /// (<see cref="Room.MapCells"/>): none for a room on no map, or one whose every cell another room holds.
    /// </summary>
    /// <exception cref="InvalidOperationException">The world has no such room.</exception>
    public IReadOnlyList<Vector2I> ShapeOf(string room) => Shape(room).Cells;

    /// <summary>The cells the room of the scene <paramref name="room"/> takes in a world of <paramref name="shapes"/> (<see cref="WorldLayout.Shapes"/>): its own where they say nothing of it.</summary>
    /// <exception cref="InvalidOperationException">The world has no such room.</exception>
    public IReadOnlyList<Vector2I> ShapeOf(string room, IReadOnlyDictionary<string, IReadOnlyList<Vector2I>> shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        return shapes.TryGetValue(room, out IReadOnlyList<Vector2I>? cells) ? cells : ShapeOf(room);
    }

    /// <summary>The width and height of one of its map's cells in the room of the scene <paramref name="room"/>, in its pixels (<see cref="Room.MapCellSize"/>).</summary>
    /// <exception cref="InvalidOperationException">The world has no such room.</exception>
    public Vector2I CellSizeOf(string room) => Shape(room).CellSize;

    /// <summary>The scene of the room that has the entry point named <paramref name="entryPoint"/>.</summary>
    /// <exception cref="InvalidOperationException">No room of the world has an entry point of that name.</exception>
    public string RoomOfEntry(string entryPoint) =>
        _entryRooms.TryGetValue(entryPoint, out string? room)
            ? room
            : throw new InvalidOperationException($"No room of the world has an entry point named \"{entryPoint}\".");

    /// <summary>The exit <paramref name="exit"/> as authored.</summary>
    /// <exception cref="InvalidOperationException">The world has no such exit.</exception>
    public AuthoredExit Exit(ExitRef exit) =>
        _exits.TryGetValue(exit, out AuthoredExit? authored)
            ? authored
            : throw new InvalidOperationException($"The world has no exit {exit}.");

    /// <summary>
    /// The layout in which the exits lead as <paramref name="leads"/> says, null for nowhere, the items lie as
    /// <paramref name="items"/> says and the rooms lie on the maps as <paramref name="places"/> says: it must name
    /// every exit, every place an item lies and every room of the world, and nothing else. <paramref name="joinedAt"/> says
    /// where each area joined in one map of the world lies on it (<see cref="WorldLayout.JoinedAt"/>): none for a world
    /// whose areas each have a map apart. <paramref name="shapes"/> says which cells the rooms take that take others than
    /// their own (<see cref="WorldLayout.Shapes"/>): with none given, each takes its own. <paramref name="heads"/> says what stands at the exits where it
    /// is not what their rooms' scenes put there (<see cref="WorldLayout.Heads"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// It leaves out or adds an exit, a place or a room, leads to an exit the world has not, joins an area no room of it is in,
    /// or says what stands at an exit or which cells a room takes that the world has not.
    /// </exception>
    public WorldLayout Laid(
        IReadOnlyDictionary<ExitRef, ExitRef?> leads, IReadOnlyDictionary<string, string> items, IReadOnlyDictionary<string, RoomPlace> places,
        IReadOnlyDictionary<string, Vector2I> joinedAt, IReadOnlyDictionary<string, IReadOnlyList<Vector2I>>? shapes = null,
        IReadOnlyDictionary<ExitRef, ExitHead>? heads = null)
    {
        ArgumentNullException.ThrowIfNull(leads);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(places);
        ArgumentNullException.ThrowIfNull(joinedAt);
        var mistakes = new List<string>();
        mistakes.AddRange(_exits.Keys.Where(exit => !leads.ContainsKey(exit)).Select(exit => $"It says nothing of the exit {exit}."));
        mistakes.AddRange(leads.Keys.Where(exit => !_exits.ContainsKey(exit)).Select(exit => $"It names {exit}, which the world has not."));
        mistakes.AddRange(leads.Where(lead => lead.Value is { } to && !_exits.ContainsKey(to)).Select(lead => $"{lead.Key} leads to {lead.Value}, which the world has not."));
        mistakes.AddRange(_itemTypes.Keys.Where(place => !items.ContainsKey(place)).Select(place => $"It says nothing of the item at \"{place}\"."));
        mistakes.AddRange(items.Keys.Where(place => !_itemTypes.ContainsKey(place)).Select(place => $"It names an item at \"{place}\", a place the world has not."));
        mistakes.AddRange(items.Where(item => item.Value.Length == 0).Select(item => $"It names no item type at \"{item.Key}\"."));
        mistakes.AddRange(_places.Keys.Where(room => !places.ContainsKey(room)).Select(room => $"It says nothing of the place of the room \"{room}\"."));
        mistakes.AddRange(places.Keys.Where(room => !_places.ContainsKey(room)).Select(room => $"It places the room \"{room}\", which the world has not."));
        mistakes.AddRange(joinedAt.Keys.Where(area => !places.Values.Any(place => place.Area == area)).Select(area => $"It joins the area \"{area}\" in one map, which no room of it is in."));
        shapes ??= new Dictionary<string, IReadOnlyList<Vector2I>>();
        mistakes.AddRange(shapes.Keys.Where(room => !_places.ContainsKey(room)).Select(room => $"It shapes the room \"{room}\", which the world has not."));
        heads ??= new Dictionary<ExitRef, ExitHead>();
        mistakes.AddRange(heads.Keys.Where(exit => !_exits.ContainsKey(exit)).Select(exit => $"It says what stands at {exit}, which the world has not."));
        if (mistakes.Count > 0)
            throw new InvalidOperationException("The layout does not fit the world:\n" + string.Join("\n", mistakes));
        return new WorldLayout(
            new Dictionary<ExitRef, ExitRef?>(leads),
            new Dictionary<string, string>(items, StringComparer.Ordinal),
            new Dictionary<string, RoomPlace>(places, StringComparer.Ordinal),
            new Dictionary<string, Vector2I>(joinedAt, StringComparer.Ordinal),
            new Dictionary<string, IReadOnlyList<Vector2I>>(shapes, StringComparer.Ordinal),
            new Dictionary<ExitRef, ExitHead>(heads),
            isAuthored: false);
    }

    /// <summary>
    /// The world of <paramref name="definition"/>'s rooms (<see cref="GameDefinition.Rooms"/>), made from
    /// <paramref name="content"/>: read once for a list of rooms and a library, which does not change while it is loaded.
    /// </summary>
    public static WorldIndex Of(GameDefinition definition, ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(content);
        string rooms = string.Join("\n", definition.Rooms);
        Dictionary<string, WorldIndex> made = Made.GetOrCreateValue(content);
        lock (made)
        {
            if (made.TryGetValue(rooms, out WorldIndex? index))
                return index;
        }

        var scanned = new List<(string Scene, Room Room)>();
        try
        {
            foreach (string scene in definition.Rooms)
                scanned.Add((scene, definition.CreateRoom(scene, content)));
            WorldIndex index = Of(scanned);
            lock (made)
                made[rooms] = index;
            return index;
        }
        finally
        {
            foreach ((_, Room room) in scanned)
                room.Free();
        }
    }

    /// <summary>The world of <paramref name="rooms"/>, each made from the scene given beside it and not yet set up.</summary>
    /// <exception cref="InvalidOperationException">
    /// An exit leads to an exit the rooms have not, an item has no type or no name to be remembered by, or shares it,
    /// or two rooms have an entry point of one name.
    /// </exception>
    public static WorldIndex Of(IEnumerable<(string Scene, Room Room)> rooms)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        var exits = new Dictionary<ExitRef, AuthoredExit>();
        var itemTypes = new Dictionary<string, string>(StringComparer.Ordinal);
        var places = new Dictionary<string, RoomPlace>(StringComparer.Ordinal);
        var shapes = new Dictionary<string, (IReadOnlyList<Vector2I> Cells, Vector2I CellSize)>(StringComparer.Ordinal);
        var entryRooms = new Dictionary<string, string>(StringComparer.Ordinal);
        var mistakes = new List<string>();
        foreach ((string scene, Room room) in rooms)
        {
            places.Add(scene, new RoomPlace(room.Area, room.MapCell));
            shapes.Add(scene, ([.. room.MapCells], room.MapCellSize));
            foreach (Node child in room.GetChildren())
            {
                if (child is RoomExit exit)
                    exits.Add(new ExitRef(scene, exit.Name), exit.Authored(scene));
                else if (child is EntryPoint entry && !entryRooms.TryAdd(entry.Name, scene))
                    mistakes.Add($"The rooms \"{entryRooms[entry.Name]}\" and \"{scene}\" both have an entry point named \"{entry.Name}\".");
            }

            foreach (Item item in Descendants(room).OfType<Item>())
            {
                if (item.RememberedAs.Length == 0 || item.TypeFile.Length == 0)
                    mistakes.Add($"The item \"{item.Name}\" in the room \"{scene}\" has no name to be remembered by or no item type.");
                else if (!itemTypes.TryAdd(item.RememberedAs, item.TypeFile))
                    mistakes.Add($"The item \"{item.Name}\" in the room \"{scene}\" is remembered as \"{item.RememberedAs}\", as another item is.");
            }
        }

        mistakes.AddRange(exits.Values
            .Where(exit => exit.LeadsTo is { } to && !exits.ContainsKey(to))
            .Select(exit => $"The exit {exit.Ref} leads to {exit.LeadsTo}, which is no exit of the world."));
        if (mistakes.Count > 0)
            throw new InvalidOperationException("The world's rooms do not fit together:\n" + string.Join("\n", mistakes));
        return new WorldIndex(exits, itemTypes, places, shapes, entryRooms);
    }

    private (IReadOnlyList<Vector2I> Cells, Vector2I CellSize) Shape(string room) =>
        _shapes.TryGetValue(room, out (IReadOnlyList<Vector2I> Cells, Vector2I CellSize) shape)
            ? shape
            : throw new InvalidOperationException($"The world has no room \"{room}\".");

    /// <summary>The indexes made so far, by the content they were made from and the list of rooms.</summary>
    private static readonly ConditionalWeakTable<ContentLibrary, Dictionary<string, WorldIndex>> Made = [];

    /// <summary>Every node beneath <paramref name="node"/>, in tree order.</summary>
    private static IEnumerable<Node> Descendants(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            yield return child;
            foreach (Node below in Descendants(child))
                yield return below;
        }
    }
}
