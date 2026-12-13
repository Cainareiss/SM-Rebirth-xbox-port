using System.Runtime.CompilerServices;
using Engine.Content;
using Engine.Core;
using Engine.World.Objects;
using Godot;

namespace Engine.World;

/// <summary>
/// The world as its rooms' scenes give it: every exit as authored, every place an item lies and the area of every room,
/// read from every room of the game once. It is the template a game's layout is made from (<see cref="Authored"/>, <see cref="Laid"/>), and
/// what a passage between rooms knows of an exit before its room is made (<see cref="Exit"/>).
/// </summary>
public sealed class WorldIndex
{
    private readonly Dictionary<ExitRef, AuthoredExit> _exits;
    private readonly Dictionary<string, string> _itemTypes;
    private readonly Dictionary<string, string> _areas;

    private WorldIndex(Dictionary<ExitRef, AuthoredExit> exits, Dictionary<string, string> itemTypes, Dictionary<string, string> areas)
    {
        (_exits, _itemTypes, _areas) = (exits, itemTypes, areas);
        Authored = new WorldLayout(
            exits.Values.ToDictionary(exit => exit.Ref, exit => exit.LeadsTo),
            new Dictionary<string, string>(itemTypes, StringComparer.Ordinal),
            isAuthored: true);
    }

    /// <summary>The world as its scenes give it.</summary>
    public WorldLayout Authored { get; }

    /// <summary>Every exit of the world, as authored.</summary>
    public IReadOnlyCollection<AuthoredExit> Exits => _exits.Values;

    /// <summary>The item type file authored at every place an item lies, by the name the place is remembered by.</summary>
    public IReadOnlyDictionary<string, string> ItemTypes => _itemTypes;

    /// <summary>The area the room of the scene <paramref name="room"/> is in, as its scene gives it.</summary>
    /// <exception cref="InvalidOperationException">The world has no such room.</exception>
    public string AreaOf(string room) =>
        _areas.TryGetValue(room, out string? area)
            ? area
            : throw new InvalidOperationException($"The world has no room \"{room}\".");

    /// <summary>The exit <paramref name="exit"/> as authored.</summary>
    /// <exception cref="InvalidOperationException">The world has no such exit.</exception>
    public AuthoredExit Exit(ExitRef exit) =>
        _exits.TryGetValue(exit, out AuthoredExit? authored)
            ? authored
            : throw new InvalidOperationException($"The world has no exit {exit}.");

    /// <summary>
    /// The layout in which the exits lead as <paramref name="leads"/> says, null for nowhere, and the items lie as
    /// <paramref name="items"/> says: it must name every exit and every place of the world, and nothing else.
    /// </summary>
    /// <exception cref="InvalidOperationException">It leaves out or adds an exit or a place, or leads to an exit the world has not.</exception>
    public WorldLayout Laid(IReadOnlyDictionary<ExitRef, ExitRef?> leads, IReadOnlyDictionary<string, string> items)
    {
        ArgumentNullException.ThrowIfNull(leads);
        ArgumentNullException.ThrowIfNull(items);
        var mistakes = new List<string>();
        mistakes.AddRange(_exits.Keys.Where(exit => !leads.ContainsKey(exit)).Select(exit => $"It says nothing of the exit {exit}."));
        mistakes.AddRange(leads.Keys.Where(exit => !_exits.ContainsKey(exit)).Select(exit => $"It names {exit}, which the world has not."));
        mistakes.AddRange(leads.Where(lead => lead.Value is { } to && !_exits.ContainsKey(to)).Select(lead => $"{lead.Key} leads to {lead.Value}, which the world has not."));
        mistakes.AddRange(_itemTypes.Keys.Where(place => !items.ContainsKey(place)).Select(place => $"It says nothing of the item at \"{place}\"."));
        mistakes.AddRange(items.Keys.Where(place => !_itemTypes.ContainsKey(place)).Select(place => $"It names an item at \"{place}\", a place the world has not."));
        mistakes.AddRange(items.Where(item => item.Value.Length == 0).Select(item => $"It names no item type at \"{item.Key}\"."));
        if (mistakes.Count > 0)
            throw new InvalidOperationException("The layout does not fit the world:\n" + string.Join("\n", mistakes));
        return new WorldLayout(
            new Dictionary<ExitRef, ExitRef?>(leads),
            new Dictionary<string, string>(items, StringComparer.Ordinal),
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
    /// An exit leads to an exit the rooms have not, or an item has no type or no name to be remembered by, or shares it.
    /// </exception>
    public static WorldIndex Of(IEnumerable<(string Scene, Room Room)> rooms)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        var exits = new Dictionary<ExitRef, AuthoredExit>();
        var itemTypes = new Dictionary<string, string>(StringComparer.Ordinal);
        var areas = new Dictionary<string, string>(StringComparer.Ordinal);
        var mistakes = new List<string>();
        foreach ((string scene, Room room) in rooms)
        {
            areas.Add(scene, room.Area);
            foreach (Node child in room.GetChildren())
            {
                if (child is RoomExit exit)
                    exits.Add(new ExitRef(scene, exit.Name), exit.Authored(scene));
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
        return new WorldIndex(exits, itemTypes, areas);
    }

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
