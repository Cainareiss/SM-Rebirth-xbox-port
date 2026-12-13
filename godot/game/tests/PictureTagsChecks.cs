using System.Text.Json;
using Engine.Content;
using Engine.Tests;
using Godot;

namespace Game.Tests;

/// <summary>
/// The pictures' tags the extractor writes for tools (#4755, <c>pictures.tags.json</c>, beside the assets folder, outside the
/// tree the game reads): checked against the names and the data files of the assets made.
/// </summary>
public sealed class PictureTagsChecks
{
    /// <summary>
    /// Every name of the pictures' names is tagged under the file its id names, at the size it gives, with the sheet's frame
    /// it is cut from or how it was made; a map names the picture it lies beside, whose maps name it again; and every data
    /// file a name is drawn by is one of the assets.
    /// </summary>
    [Check]
    public void EveryNameIsTaggedUnderItsFileWithItsMapsAndWhatDrawsIt()
    {
        string assets = ProjectSettings.GlobalizePath("res://assets");
        using JsonDocument names = JsonDocument.Parse(File.ReadAllText(Path.Combine(assets, PictureNames.File)));
        using JsonDocument tags = JsonDocument.Parse(File.ReadAllText(ProjectSettings.GlobalizePath("res://pictures.tags.json")));
        var tagged = new Dictionary<string, (string Id, JsonElement Tags)>(StringComparer.Ordinal);
        foreach (JsonProperty file in tags.RootElement.GetProperty("files").EnumerateObject())
        {
            foreach (JsonElement name in file.Value.GetProperty("names").EnumerateArray())
                tagged.Add(name.GetProperty("name").GetString()!, (file.Name, name));
        }

        JsonElement pictures = names.RootElement.GetProperty("pictures");
        Expect.Equal(pictures.EnumerateObject().Count(), tagged.Count, "every name is tagged once");
        foreach (JsonProperty picture in pictures.EnumerateObject())
        {
            (string id, JsonElement tag) = tagged[picture.Name];
            Expect.Equal(picture.Value.GetProperty("id").GetString(), id, $"{picture.Name} is tagged under its file");
            Expect.Equal(Numbers(picture.Value.GetProperty("size")), Numbers(tag.GetProperty("size")), $"{picture.Name}'s size");
            JsonElement source = tag.GetProperty("source");
            Expect.True(source.TryGetProperty("made", out _)
                || new[] { "family", "sheet", "frame" }.All(part => source.GetProperty(part).GetString() is { Length: > 0 }), $"{picture.Name} says where it comes from");
            string kind = tag.GetProperty("kind").GetString()!;
            if (kind != "picture" && tag.GetProperty("of").GetString() is { } of)
            {
                Expect.Equal("picture", tagged[of].Tags.GetProperty("kind").GetString(), $"{picture.Name} lies beside a picture");
                Expect.Equal(picture.Name, tagged[of].Tags.GetProperty("maps").GetProperty(tag.GetProperty("map").GetString()!).GetString(), $"{of}'s maps name {picture.Name}");
            }

            foreach (JsonElement drawer in tag.GetProperty("drawn_by").EnumerateArray())
                Expect.True(File.Exists(Path.Combine(assets, drawer.GetProperty("data").GetString()!)), $"{picture.Name} is drawn by a data file of the assets");
        }
    }

    /// <summary>The numbers of a JSON array, written plainly, however the file spaced them.</summary>
    private static string Numbers(JsonElement array) => string.Join(" ", array.EnumerateArray().Select(number => number.GetInt32()));
}
