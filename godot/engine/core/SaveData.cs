using Engine.Actors;
using Engine.World;
using Rebirth.Json;

namespace Engine.Core;

/// <summary>
/// The saved form of a game: what has happened, what the player carries, and where they resume. It is what a save
/// slot holds; it does not exist as live state during play.
/// </summary>
/// <remarks>
/// It is written as it was before the game wrote its own JSON (#4793), with names as the code declares them, so that the
/// saves players hold read as they did. A value an older save lacks is nullable and read as missing; a value an older
/// save holds that the game no longer has is passed over.
/// </remarks>
[JsonSerializable]
[JsonNaming(JsonCase.Pascal)]
[JsonTolerant]
public sealed partial class SaveData
{
    /// <summary>The facts recorded in progress.</summary>
    public List<string> Facts { get; set; } = [];

    /// <summary>The map cells explored, each as "area|column|row".</summary>
    public List<string> Explored { get; set; } = [];

    /// <summary>How many updates of play have passed.</summary>
    public long PlayUpdates { get; set; }

    /// <summary>How many updates the game has been under way (<see cref="Progress.GameUpdates"/>).</summary>
    public long? GameUpdates { get; set; }

    /// <summary>The equipment the player owns.</summary>
    public List<string> Owned { get; set; } = [];

    /// <summary>The equipment the player has switched on.</summary>
    public List<string> SwitchedOn { get; set; } = [];

    /// <summary>How much of each amount the player has, by name.</summary>
    public Dictionary<string, int> Amounts { get; set; } = [];

    /// <summary>The most of each amount the player can hold, by name.</summary>
    public Dictionary<string, int> Capacities { get; set; } = [];

    /// <summary>
    /// The equipment owned that was carried over from another world (<see cref="Inventory.CarryOver"/>) and that this
    /// one has not given; empty in a save made before this was kept.
    /// </summary>
    public List<string>? CarriedOver { get; set; }

    /// <summary>How much of the most of each amount was carried over from another world and not given by this one, by name.</summary>
    public Dictionary<string, int>? CarriedCapacities { get; set; }

    /// <summary>The scene of the room the player resumes in.</summary>
    public string Room { get; set; } = "";

    /// <summary>The entry point in that room the player resumes at.</summary>
    public string EntryPoint { get; set; } = "";

    /// <summary>
    /// The control each action was on when the game was saved, by the action's name, for the actions the game puts on
    /// a control other than their own; empty in a save made before this was kept.
    /// </summary>
    public Dictionary<string, string> Controls { get; set; } = [];

    /// <summary>
    /// The game's layer of the game's own settings (<see cref="GameSession.GameLayer"/>): those set while this game was
    /// played, each overriding the home layer for this game alone.
    /// </summary>
    [JsonIgnore]
    public Dictionary<string, string> Settings
    {
        get => KeptSettings ??= [];
        set => KeptSettings = value;
    }

    /// <summary>The game's layer as the save keeps it: missing from a save older than v1.2.0.</summary>
    [JsonName("Settings")]
    private Dictionary<string, string>? KeptSettings { get; set; }

    /// <summary>
    /// How the game's world is put together, where it is not as the rooms' scenes give it (<see cref="WorldLayout"/>);
    /// missing for a game of the authored world, which follows the scenes as they are.
    /// </summary>
    public SavedLayout? Layout { get; set; }

    /// <summary>The layout of the saved game's world, of the world <paramref name="index"/> gives: its own, or the authored one where it keeps none.</summary>
    /// <exception cref="InvalidOperationException">The layout kept does not fit the world (<see cref="SavedLayout.Restore"/>).</exception>
    public WorldLayout LayoutIn(WorldIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        return Layout is { } kept ? kept.Restore(index) : index.Authored;
    }

    /// <summary>The saved form of <paramref name="session"/>'s game, to resume in <paramref name="room"/> at <paramref name="entryPoint"/>.</summary>
    public static SaveData Capture(GameSession session, string room, string entryPoint)
    {
        Inventory inventory = session.Player.Inventory;
        return new SaveData
        {
            Facts = [.. session.Progress.Facts.Order(StringComparer.Ordinal)],
            Explored = [.. session.Progress.Explored.Select(cell => $"{cell.Area}|{cell.Column}|{cell.Row}").Order(StringComparer.Ordinal)],
            PlayUpdates = session.Progress.PlayUpdates,
            GameUpdates = session.Progress.GameUpdates,
            Owned = [.. inventory.Owned.Order(StringComparer.Ordinal)],
            SwitchedOn = [.. inventory.SwitchedOn.Order(StringComparer.Ordinal)],
            Amounts = inventory.Amounts.ToDictionary(amount => amount, inventory.Amount),
            Capacities = inventory.Amounts.ToDictionary(amount => amount, inventory.Capacity),
            CarriedOver = [.. inventory.CarriedOver.Order(StringComparer.Ordinal)],
            CarriedCapacities = inventory.Amounts.Where(amount => inventory.CarriedCapacity(amount) > 0).ToDictionary(amount => amount, inventory.CarriedCapacity),
            Room = room,
            EntryPoint = entryPoint,
            Controls = new Dictionary<string, string>(session.Options.Controls),
            Settings = new Dictionary<string, string>(session.GameLayer),
            Layout = session.Layout.IsAuthored ? null : SavedLayout.Of(session.Layout),
        };
    }

    /// <summary>The fact recorded when a game is saved to resume at <paramref name="entryPoint"/>: that it has been saved there.</summary>
    public static string SavedAtFact(string entryPoint) => $"saved at: {entryPoint}";

    /// <summary>What this saved game remembers, as progress of its own: for showing a saved game without loading it.</summary>
    public Progress Remembered()
    {
        var progress = new Progress();
        Restore(progress);
        return progress;
    }

    /// <summary>Puts what this saved game remembers into <paramref name="progress"/>.</summary>
    private void Restore(Progress progress)
    {
        foreach (string fact in Facts)
            progress.Record(fact);
        foreach (string cell in Explored)
        {
            string[] parts = cell.Split('|');
            if (parts.Length != 3 || !int.TryParse(parts[1], out int column) || !int.TryParse(parts[2], out int row))
                throw new InvalidDataException($"The save holds an explored cell it cannot read: \"{cell}\".");
            progress.MarkExplored(parts[0], column, row);
        }

        progress.RestorePlayUpdates(PlayUpdates);
        progress.RestoreGameUpdates(GameUpdates ?? 0);
    }

    /// <summary>Puts this saved game into <paramref name="session"/>: its world's layout, its progress and its player's inventory.</summary>
    public void ApplyTo(GameSession session)
    {
        session.UseLayout(LayoutIn(session.WorldIndex));
        Restore(session.Progress);
        foreach ((string name, string value) in Settings)
            session.GameLayer[name] = value;
        Inventory inventory = session.Player.Inventory;
        foreach (string equipment in Owned)
            inventory.Grant(equipment);
        foreach (string equipment in Owned.Except(SwitchedOn))
            inventory.Switch(equipment, false);
        foreach ((string amount, int capacity) in Capacities)
            inventory.SetCapacity(amount, capacity);
        foreach ((string amount, int quantity) in Amounts)
            inventory.Restore(amount, quantity);
        inventory.RestoreCarriedOver(CarriedOver ?? [], CarriedCapacities ?? []);
    }
}
