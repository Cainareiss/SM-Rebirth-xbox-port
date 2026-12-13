using System.Text;
using System.Text.Json;

namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>
/// The pictures' tags (#4755): a sidecar to the pictures' names (<see cref="PictureNamesPath"/>) that tells someone
/// editing a stored picture what it is and what an edit of it must keep, for a tool to edit sprites with. The game never
/// reads it: the owner's words, 2026-12-08, "The sidecar isn't used by the game at all but it should be exported by the
/// extractor. Its a separate file so the game doesn't need to touch/load the data in it".
/// </summary>
/// <remarks>
/// The tree learns each tag as it is given what the tag is of: a name's kind as the picture, map or map of regions is
/// given (<see cref="NoteKind"/>), and what draws a picture as each data file is (<see cref="NoteDrawn"/>), by every
/// string of it that names a picture, the place of that string within the file and the offset it is drawn at; and it
/// writes them with the names (<see cref="WritePictureTags"/>).
/// </remarks>
internal sealed partial class EngineAssetTree
{
    /// <summary>
    /// The sidecar's name. It is written beside the tree's folder, not in it (<see cref="PictureTagsFile"/>), so the game,
    /// which reads the tree whole as it starts, holds none of it (#4883). By stored file:
    /// <c>{ "files": { id: { "names": [ { "name", "size": [width, height], "turn": [...], "category", "owner", "kind",
    /// "source": { "family", "sheet", "frame", "shades": [...] } or { "made" }, "map", "of", "maps": { map: name },
    /// "drawn_by": [ { "data", "at", "offset": [x, y] } ] } ] } } }</c>.
    /// </summary>
    internal const string PictureTagsName = "pictures.tags.json";

    /// <summary>The sidecar's file: beside the tree's folder, in the folder that holds it.</summary>
    private string PictureTagsFile => Path.Combine(Path.GetDirectoryName(_root) ?? throw new InvalidOperationException($"The tree's folder {_root} has no folder holding it."), PictureTagsName);

    /// <summary>What a name given to the tree is.</summary>
    private enum PictureKind
    {
        /// <summary>A picture drawn (<see cref="WritePicture"/>).</summary>
        Picture,

        /// <summary>A map that goes with a picture, beside it or over a layout (<see cref="WriteMap"/>).</summary>
        Map,

        /// <summary>A picture's map of regions (<see cref="WriteRegionMap"/>).</summary>
        Regions,
    }

    /// <summary>Taken around <see cref="_kinds"/>, <see cref="_drawnBy"/> and <see cref="_dataNoted"/>.</summary>
    private readonly Lock _tagsGate = new();

    /// <summary>What each name given is, and where it comes from.</summary>
    private readonly Dictionary<string, (PictureKind Kind, PictureSource Source)> _kinds = new(StringComparer.Ordinal);

    /// <summary>What draws each picture named in a data file: the file, the place within it, and the offset it is drawn at.</summary>
    private readonly Dictionary<string, List<(string Data, string At, (double X, double Y)? Offset)>> _drawnBy = new(StringComparer.Ordinal);

    /// <summary>The data files whose pictures are noted, each once however often it is given.</summary>
    private readonly HashSet<string> _dataNoted = new(StringComparer.Ordinal);

    /// <summary>Notes that the name <paramref name="path"/> is a picture, a map or a map of regions, and where it comes from.</summary>
    private void NoteKind(string path, PictureKind kind, PictureSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        lock (_tagsGate)
            _kinds[path] = (kind, source);
    }

    /// <summary>
    /// Notes every string of the data file <paramref name="path"/>, <paramref name="json"/>, that names a picture: the
    /// place of the string within the file, as the names and numbers that lead to it, and the offset it is drawn at, the
    /// nearest <c>offset</c> of <c>x</c> and <c>y</c> given by the object that holds it or one that holds that. A string
    /// that names no picture is let be once the names are known.
    /// </summary>
    /// <exception cref="JsonException">The data file is not JSON.</exception>
    private void NoteDrawn(string path, string json)
    {
        if (!path.EndsWith(".json", StringComparison.Ordinal))
            return;
        var found = new List<(string Picture, string At, (double X, double Y)? Offset)>();
        using (JsonDocument document = JsonDocument.Parse(json))
            Walk(document.RootElement, "", null, found);
        lock (_tagsGate)
        {
            if (!_dataNoted.Add(path))
                return;
            foreach ((string picture, string at, (double X, double Y)? offset) in found)
            {
                if (!_drawnBy.TryGetValue(picture, out var drawers))
                    _drawnBy[picture] = drawers = [];
                drawers.Add((path, at, offset));
            }
        }
    }

    /// <summary>Walks <paramref name="element"/>, at <paramref name="at"/>, drawn at <paramref name="offset"/>, adding each string that may name a picture to <paramref name="found"/>.</summary>
    private static void Walk(JsonElement element, string at, (double X, double Y)? offset, List<(string, string, (double, double)?)> found)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("offset", out JsonElement own) && own.ValueKind == JsonValueKind.Object
                    && own.TryGetProperty("x", out JsonElement x) && x.ValueKind == JsonValueKind.Number
                    && own.TryGetProperty("y", out JsonElement y) && y.ValueKind == JsonValueKind.Number)
                    offset = (x.GetDouble(), y.GetDouble());
                foreach (JsonProperty property in element.EnumerateObject())
                    Walk(property.Value, at.Length == 0 ? property.Name : $"{at}/{property.Name}", offset, found);
                break;
            case JsonValueKind.Array:
                int index = 0;
                foreach (JsonElement item in element.EnumerateArray())
                    Walk(item, at.Length == 0 ? $"{index++}" : $"{at}/{index++}", offset, found);
                break;
            case JsonValueKind.String when element.GetString() is { } text && text.EndsWith(".png", StringComparison.Ordinal):
                found.Add((text, at, offset));
                break;
        }
    }

    /// <summary>
    /// Writes the sidecar (<see cref="PictureTagsFile"/>) once the names are known: by each stored file, in order of id,
    /// every name that shows it, in order of name, with its tags. Written with spaces, as people and tools read it.
    /// </summary>
    /// <param name="shown">Each name, the id of the file that holds what it shows, the turn that makes it from the file, and its size as it shows it, in the game's pixels.</param>
    private void WritePictureTags(IReadOnlyList<(string Name, string Id, PictureTurn FromFile, (int Width, int Height) Size)> shown)
    {
        Dictionary<string, (PictureKind Kind, PictureSource Source)> kinds;
        Dictionary<string, List<(string Data, string At, (double X, double Y)? Offset)>> drawnBy;
        lock (_tagsGate)
        {
            kinds = new Dictionary<string, (PictureKind Kind, PictureSource Source)>(_kinds, StringComparer.Ordinal);
            drawnBy = _drawnBy.ToDictionary(each => each.Key, each => each.Value, StringComparer.Ordinal);
        }

        // A map beside a picture is named for it: the picture's name, then the map's, before the ending.
        var mapsOf = new Dictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
        var mapOf = new Dictionary<string, (string Map, string? Of)>(StringComparer.Ordinal);
        foreach ((string name, _, _, _) in shown)
        {
            if (Kind(kinds, name) == PictureKind.Picture)
                continue;
            string stem = name[..^4];
            int dot = stem.LastIndexOf('.');
            string map = dot < 0 ? "" : stem[(dot + 1)..];
            string? of = dot < 0 ? null : stem[..dot] + ".png";
            if (of is not null && !(kinds.TryGetValue(of, out var ofKind) && ofKind.Kind == PictureKind.Picture))
                of = null;
            mapOf[name] = (map, of);
            if (of is not null)
            {
                if (!mapsOf.TryGetValue(of, out var maps))
                    mapsOf[of] = maps = new SortedDictionary<string, string>(StringComparer.Ordinal);
                maps[map] = name;
            }
        }

        using var bytes = new MemoryStream();
        using (var json = new Utf8JsonWriter(bytes, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteStartObject("files");
            foreach (IGrouping<string, (string Name, string Id, PictureTurn FromFile, (int Width, int Height) Size)> file in shown.GroupBy(each => each.Id).OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                json.WriteStartObject(file.Key);
                json.WriteStartArray("names");
                foreach ((string name, _, PictureTurn turn, (int width, int height)) in file.OrderBy(each => each.Name, StringComparer.Ordinal))
                {
                    json.WriteStartObject();
                    json.WriteString("name", name);
                    json.WriteStartArray("size");
                    json.WriteNumberValue(width);
                    json.WriteNumberValue(height);
                    json.WriteEndArray();
                    json.WriteStartArray("turn");
                    foreach ((PictureTurn flag, string word) in (ReadOnlySpan<(PictureTurn, string)>)[(PictureTurn.FlipX, "flip_x"), (PictureTurn.FlipY, "flip_y"), (PictureTurn.SwapAxes, "swap_axes")])
                    {
                        if (turn.HasFlag(flag))
                            json.WriteStringValue(word);
                    }

                    json.WriteEndArray();
                    int slash = name.LastIndexOf('/');
                    json.WriteString("category", name[..Math.Max(0, name.IndexOf('/'))]);
                    json.WriteString("owner", slash < 0 ? "" : name[..slash]);
                    PictureKind kind = Kind(kinds, name);
                    json.WriteString("kind", kind switch { PictureKind.Picture => "picture", PictureKind.Map => "map", _ => "regions" });
                    kinds[name].Source.Write(json);
                    if (mapOf.TryGetValue(name, out var mapped))
                    {
                        json.WriteString("map", mapped.Map);
                        if (mapped.Of is { } of)
                            json.WriteString("of", of);
                        else
                            json.WriteNull("of");
                    }

                    if (mapsOf.TryGetValue(name, out var maps))
                    {
                        json.WriteStartObject("maps");
                        foreach ((string map, string mapName) in maps)
                            json.WriteString(map, mapName);
                        json.WriteEndObject();
                    }

                    json.WriteStartArray("drawn_by");
                    foreach ((string data, string at, (double X, double Y)? offset) in (drawnBy.GetValueOrDefault(name) ?? []).OrderBy(each => each.Data, StringComparer.Ordinal).ThenBy(each => each.At, StringComparer.Ordinal))
                    {
                        json.WriteStartObject();
                        json.WriteString("data", data);
                        json.WriteString("at", at);
                        if (offset is { } drawnAt)
                        {
                            json.WriteStartArray("offset");
                            json.WriteNumberValue(drawnAt.X);
                            json.WriteNumberValue(drawnAt.Y);
                            json.WriteEndArray();
                        }

                        json.WriteEndObject();
                    }

                    json.WriteEndArray();
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndObject();
            json.WriteEndObject();
        }

        File.WriteAllBytes(PictureTagsFile, bytes.ToArray());
    }

    /// <summary>What <paramref name="name"/> was given as.</summary>
    /// <exception cref="InvalidOperationException">It was given as none: a name the tree stores is given as one of them.</exception>
    private static PictureKind Kind(Dictionary<string, (PictureKind Kind, PictureSource Source)> kinds, string name) =>
        kinds.TryGetValue(name, out var kind) ? kind.Kind : throw new InvalidOperationException($"The picture {name} was stored but never given as a picture or a map.");
}

/// <summary>
/// Where a picture given to the tree comes from (#4755): cut from a frame of a sheet of the cartridge's graphics, in the
/// shades it is shown in; or made by the extractor, so that an edit of it is not one of the cartridge's graphics, and it
/// is made again from its sources each time the assets are.
/// </summary>
internal sealed record PictureSource
{
    private PictureSource(string? family, string? sheet, string? frame, IReadOnlyList<string> shades, string? made) =>
        (Family, Sheet, Frame, Shades, MadeBy) = (family, sheet, frame, shades, made);

    /// <summary>The family of sheets it is cut from; none for a picture made.</summary>
    public string? Family { get; }

    /// <summary>The sheet it is cut from; none for a picture made.</summary>
    public string? Sheet { get; }

    /// <summary>The frame of the sheet it is; none for a picture made.</summary>
    public string? Frame { get; }

    /// <summary>The shades its colours are shown in, in order; none for one in the sheet's own.</summary>
    public IReadOnlyList<string> Shades { get; }

    /// <summary>How the extractor made it; none for a picture cut.</summary>
    public string? MadeBy { get; }

    /// <summary>A picture cut from the frame <paramref name="frame"/> of the sheet <paramref name="sheet"/> of <paramref name="family"/>, in <paramref name="shades"/>.</summary>
    public static PictureSource Cut(string family, string sheet, string frame, IReadOnlyList<string>? shades = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(family);
        ArgumentException.ThrowIfNullOrWhiteSpace(sheet);
        ArgumentException.ThrowIfNullOrWhiteSpace(frame);
        return new PictureSource(family, sheet, frame, shades ?? [], null);
    }

    /// <summary>A picture the extractor made, as <paramref name="how"/> says.</summary>
    public static PictureSource Made(string how)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(how);
        return new PictureSource(null, null, null, [], how);
    }

    /// <summary>Writes it as the tag <c>source</c>.</summary>
    public void Write(Utf8JsonWriter json)
    {
        ArgumentNullException.ThrowIfNull(json);
        json.WriteStartObject("source");
        if (MadeBy is { } made)
        {
            json.WriteString("made", made);
        }
        else
        {
            json.WriteString("family", Family);
            json.WriteString("sheet", Sheet);
            json.WriteString("frame", Frame);
            json.WriteStartArray("shades");
            foreach (string shade in Shades)
                json.WriteStringValue(shade);
            json.WriteEndArray();
        }

        json.WriteEndObject();
    }
}
