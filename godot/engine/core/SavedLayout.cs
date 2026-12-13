using Engine.World;
using Rebirth.Json;

namespace Engine.Core;

/// <summary>
/// A layout of the world as a save keeps it (<see cref="SaveData.Layout"/>): all of it, every exit, every place an
/// item lies and every room's place on the maps, so that a game laid out otherwise than its scenes plays the same however the scenes or what made the
/// layout change after.
/// </summary>
[JsonSerializable]
[JsonNaming(JsonCase.Pascal)]
public sealed partial class SavedLayout
{
    /// <summary>Where every exit leads, each as <see cref="ExitRef.Written"/> writes it: empty for nowhere.</summary>
    public Dictionary<string, string> Exits { get; set; } = [];

    /// <summary>The item type file at every place an item lies, by the name the place is remembered by.</summary>
    public Dictionary<string, string> Items { get; set; } = [];

    /// <summary>Where every room lies on the maps, each as <see cref="RoomPlace.Written"/> writes it, by the room's scene.</summary>
    public Dictionary<string, string> Places { get; set; } = [];

    /// <summary><paramref name="layout"/> as a save keeps it.</summary>
    public static SavedLayout Of(WorldLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return new SavedLayout
        {
            Exits = layout.Leads.ToDictionary(lead => lead.Key.Written, lead => lead.Value?.Written ?? ""),
            Items = new Dictionary<string, string>(layout.Items),
            Places = layout.Places.ToDictionary(place => place.Key, place => place.Value.Written),
        };
    }

    /// <summary>The layout kept here, of the world <paramref name="index"/> gives.</summary>
    /// <exception cref="InvalidDataException">An exit or a room's place is not written as one.</exception>
    /// <exception cref="InvalidOperationException">It does not fit the world (<see cref="WorldIndex.Laid"/>).</exception>
    public WorldLayout Restore(WorldIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        return index.Laid(
            Exits.ToDictionary(lead => ExitRef.Read(lead.Key), lead => lead.Value.Length == 0 ? (ExitRef?)null : ExitRef.Read(lead.Value)),
            Items,
            Places.ToDictionary(place => place.Key, place => RoomPlace.Read(place.Value)));
    }
}
