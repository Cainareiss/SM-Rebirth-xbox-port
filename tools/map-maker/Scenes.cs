using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MapMaker;

/// <summary>A door of a room, as its scene writes it: where it is, how large, where it leads and the way it is passed.</summary>
internal sealed class Exit
{
    public Exit(int id, string room, string name, IReadOnlyDictionary<string, string> fields)
    {
        Id = id;
        Room = room;
        Name = name;
        (double x, double y) = Scenes.Vector(fields.GetValueOrDefault("position", "Vector2(0, 0)"));
        (double w, double h) = Scenes.Vector(fields.GetValueOrDefault("Size", "Vector2i(16, 64)"));
        string toRoom = Scenes.Unquote(fields.GetValueOrDefault("LeadsToRoom", "\"\""));
        To = toRoom.Length > 0 ? new ExitRef(toRoom, Scenes.Unquote(fields["LeadsToExit"])) : null;
        Travel = int.Parse(fields.GetValueOrDefault("Travel", "0"), CultureInfo.InvariantCulture);
        Step = double.Parse(fields.GetValueOrDefault("SamusStep", "0"), CultureInfo.InvariantCulture);
        WayIn = w == 0 && h == 0;
        Cell = (Scenes.FloorDiv((int)x, Scenes.Cell), Scenes.FloorDiv((int)y, Scenes.Cell));
    }

    /// <summary>The exit's number among every exit of the world.</summary>
    public int Id { get; }

    public string Room { get; }

    public string Name { get; }

    public ExitRef? To { get; }

    /// <summary>The way it is passed (the door's Way): right, left, down, up.</summary>
    public int Travel { get; }

    public double Step { get; }

    /// <summary>Whether it is a way in that a fall through sand comes to, with no doorway of its own.</summary>
    public bool WayIn { get; }

    /// <summary>The cell of its room's map it is in.</summary>
    public (int X, int Y) Cell { get; }

    public ExitRef Ref => new(Room, Name);

    public string Written => $"{Room}|{Name}";
}

/// <summary>A room, as its scene writes it: its area, its cell on its area's map, its own cells, its size in screens and its doors.</summary>
internal sealed class Room(string scene, string name, string area, (int X, int Y) cell, List<(int X, int Y)> shape, (int X, int Y) screens)
{
    public string Scene { get; } = scene;

    public string Name { get; } = name;

    public string Area { get; } = area;

    public (int X, int Y) Cell { get; } = cell;

    public List<(int X, int Y)> Shape { get; } = shape;

    public (int X, int Y) Screens { get; } = screens;

    /// <summary>Its doors, in the order its scene writes them.</summary>
    public List<Exit> Exits { get; } = [];
}

/// <summary>The world as its room scenes write it, read from their text.</summary>
internal sealed class Scenes
{
    /// <summary>A room's pixels to a map cell.</summary>
    public const int Cell = 256;

    private const string DoorScript = "res://game/rooms/doors/Door.cs";
    private const string RoomScript = "res://engine/world/Room.cs";

    private static readonly Regex Numbers = new(@"-?\d+(?:\.\d+)?", RegexOptions.Compiled);
    private static readonly Regex RoomList = new(@"^Rooms = PackedStringArray\((.*)\)$", RegexOptions.Compiled | RegexOptions.Multiline);
    private static readonly Regex RoomScene = new("\"(res://game/rooms/[^\"]+\\.tscn)\"", RegexOptions.Compiled);
    private static readonly Regex ScriptResource = new("\\[ext_resource type=\"Script\" path=\"([^\"]+)\" id=\"([^\"]+)\"\\]", RegexOptions.Compiled);
    private static readonly Regex Section = new(@"\n(?=\[)", RegexOptions.Compiled);
    private static readonly Regex NodeHead = new("^\\[node name=\"([^\"]+)\"[^\\]]*?\\]", RegexOptions.Compiled);
    private static readonly Regex Field = new(@"^(\w+) = (.*)$", RegexOptions.Compiled | RegexOptions.Multiline);
    private static readonly Regex ScriptOf = new("^ExtResource\\(\"([^\"]+)\"\\)", RegexOptions.Compiled);
    private static readonly Regex CellPair = new(@"Vector2i\((-?\d+), (-?\d+)\)", RegexOptions.Compiled);

    private Scenes(Dictionary<string, Room> rooms, List<Exit> exits, Dictionary<string, string> itemTypes)
    {
        (Rooms, Exits, ItemTypes) = (rooms, exits, itemTypes);
    }

    /// <summary>Every room, by its scene, in the order the game's definition lists them.</summary>
    public Dictionary<string, Room> Rooms { get; }

    /// <summary>Every door of every room, by its number.</summary>
    public List<Exit> Exits { get; }

    /// <summary>The item type file of every place an item lies, by the name the place is remembered by.</summary>
    public Dictionary<string, string> ItemTypes { get; }

    public static (double X, double Y) Vector(string text)
    {
        MatchCollection numbers = Numbers.Matches(text);
        return (double.Parse(numbers[^2].Value, CultureInfo.InvariantCulture), double.Parse(numbers[^1].Value, CultureInfo.InvariantCulture));
    }

    public static string Unquote(string text) => text.Trim().Trim('"');

    public static int FloorDiv(int value, int by) => (int)Math.Floor(value / (double)by);

    /// <summary>The rooms of the game's definition in the project <paramref name="godot"/>, their sizes in screens from <paramref name="legacy"/>.</summary>
    public static Scenes Read(string godot, string definition, string legacy)
    {
        string text = File.ReadAllText(definition).Replace("\r\n", "\n", StringComparison.Ordinal);
        Match list = RoomList.Match(text);
        if (!list.Success)
            throw new InvalidDataException($"{definition} lists no rooms.");
        using JsonDocument legacyRooms = JsonDocument.Parse(File.ReadAllText(legacy));
        JsonElement screensOf = legacyRooms.RootElement.GetProperty("rooms");
        var rooms = new Dictionary<string, Room>(StringComparer.Ordinal);
        var exits = new List<Exit>();
        var itemTypes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match sceneMatch in RoomScene.Matches(list.Groups[1].Value))
        {
            string scene = sceneMatch.Groups[1].Value;
            string sceneText = File.ReadAllText(Path.Combine(godot, scene["res://".Length..])).Replace("\r\n", "\n", StringComparison.Ordinal);
            var scripts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Match script in ScriptResource.Matches(sceneText))
                scripts[script.Groups[2].Value] = script.Groups[1].Value;
            Room? room = null;
            foreach (string section in Section.Split(sceneText))
            {
                Match head = NodeHead.Match(section);
                if (!head.Success)
                    continue;
                var fields = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (Match field in Field.Matches(section))
                    fields[field.Groups[1].Value] = field.Groups[2].Value;
                Match scriptId = ScriptOf.Match(fields.GetValueOrDefault("script", ""));
                string? path = scriptId.Success ? scripts.GetValueOrDefault(scriptId.Groups[1].Value) : null;
                string firstLine = section.Split('\n', 2)[0];
                if (!firstLine.Contains("parent=", StringComparison.Ordinal))
                {
                    if (path != RoomScript)
                        throw new InvalidDataException($"{scene} is no room.");
                    string name = head.Groups[1].Value;
                    List<(int, int)> shape = [.. CellPair.Matches(fields.GetValueOrDefault("MapCells", ""))
                        .Select(pair => (int.Parse(pair.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(pair.Groups[2].Value, CultureInfo.InvariantCulture)))];
                    JsonElement screens = screensOf.GetProperty(name).GetProperty("screens").GetProperty("$tuple");
                    (double cellX, double cellY) = Vector(fields["MapCell"]);
                    room = new Room(scene, name, Unquote(fields.GetValueOrDefault("Area", "\"\"")), ((int)cellX, (int)cellY), shape,
                        (screens[0].GetInt32(), screens[1].GetInt32()));
                }
                else if (path == DoorScript && firstLine.Contains("parent=\".\"", StringComparison.Ordinal))
                {
                    var exit = new Exit(exits.Count, scene, head.Groups[1].Value, fields);
                    exits.Add(exit);
                    (room ?? throw new InvalidDataException($"{scene} writes a door before its room.")).Exits.Add(exit);
                }

                if (fields.TryGetValue("TypeFile", out string? typeFile) && fields.TryGetValue("RememberedAs", out string? remembered)
                    && !itemTypes.TryAdd(Unquote(remembered), Unquote(typeFile)))
                    throw new InvalidDataException($"The item \"{head.Groups[1].Value}\" of {scene} is remembered as another item is.");
            }

            rooms[scene] = room ?? throw new InvalidDataException($"{scene} has no room.");
        }

        return new Scenes(rooms, exits, itemTypes);
    }
}
