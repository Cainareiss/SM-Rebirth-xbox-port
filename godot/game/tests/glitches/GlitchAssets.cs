using System.Diagnostics;
using System.Text.Json;
using Engine.Content;
using Godot;

namespace Game.Tests.Glitches;

/// <summary>
/// The project's assets with a synthetic room's layout beside them, for a check that sets a glitch up in a room no
/// scene has, as Classic's verifications built theirs: a folder of its own whose every folder is a junction to the
/// project's, with the layouts written in a folder of their own, and the data a check authors for what it puts in the
/// room, as an enemy made to a probe's definition, in another. Disposed, it takes its junctions away without
/// reaching through them, and then its own files.
/// </summary>
public sealed class GlitchAssets : IDisposable
{
    /// <summary>The folder, within the assets, that the synthetic layouts are written to.</summary>
    private const string LayoutFolder = "glitch_rooms";

    /// <summary>The folder, within the assets, that the data a check authors is written to.</summary>
    private const string DataFolder = "glitch_data";

    private readonly List<string> _junctions = [];

    /// <summary>Makes the folder, joining each of the project's asset folders into it.</summary>
    public GlitchAssets()
    {
        Root = Path.Combine(Path.GetTempPath(), "glitch-assets-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        string project = ProjectSettings.GlobalizePath("res://assets");
        // The assets hold two files at their top: one tells Godot to leave the folder alone (godot/assets.ps1), which the
        // glitch room's folder, outside the project, needs not; the other names the pictures (PictureNames), copied in.
        if (Directory.GetFiles(project).Any(file => Path.GetFileName(file) is not (".gdignore" or PictureNames.File)))
            throw new InvalidOperationException($"The project's assets hold files at their top, which a glitch room's assets do not join: {project}.");
        File.Copy(Path.Combine(project, PictureNames.File), Path.Combine(Root, PictureNames.File));
        foreach (string folder in Directory.GetDirectories(project))
        {
            string link = Path.Combine(Root, Path.GetFileName(folder));
            Junction(link, folder);
            _junctions.Add(link);
        }

        Directory.CreateDirectory(Path.Combine(Root, LayoutFolder));
        Directory.CreateDirectory(Path.Combine(Root, DataFolder));
    }

    /// <summary>The folder the assets are read from.</summary>
    public string Root { get; }

    private ContentLibrary? _library;

    /// <summary>The library of each layout written, with what the layout held, by its path.</summary>
    private readonly Dictionary<string, (string Layout, ContentLibrary Library)> _ofLayouts = new(StringComparer.Ordinal);

    /// <summary>
    /// The assets, the project's with the synthetic layout written last and the data written so far: a library reads the
    /// folder as it is when made (<see cref="AssetTree"/>), so one is made for each layout, and kept while the layout and
    /// the data stand. What is worked out once for a library, the world of its rooms among it, is then worked out once
    /// for a room and not for each of the cases played in it.
    /// </summary>
    public ContentLibrary Library => _library ??= new ContentLibrary(Root);

    /// <summary>Writes <paramref name="room"/>'s layout, and returns its path within the assets.</summary>
    public string WriteLayout(GlitchRoom room)
    {
        ArgumentNullException.ThrowIfNull(room);
        var layout = new Dictionary<string, object>
        {
            ["tile_size"] = 16,
            ["graphics"] = room.Graphics,
            ["tiles"] = new Dictionary<string, object>
            {
                ["."] = new Dictionary<string, string> { ["kind"] = "empty" },
                ["#"] = new Dictionary<string, string> { ["kind"] = "solid" },
            }.Concat(room.Tiles.Select(tile => KeyValuePair.Create(tile.Key.ToString(), (object)tile.Value))).ToDictionary(),
            ["rows"] = room.Rows,
            ["backdrop"] = "000000",
        };
        if (room.Patches.Count > 0)
        {
            layout["patches"] = room.Patches.ToDictionary(patch => patch.Key, patch => (object)new Dictionary<string, object>
            {
                ["column"] = patch.Value.Column,
                ["row"] = patch.Value.Row,
                ["rows"] = patch.Value.Rows,
            });
        }
        string path = $"{LayoutFolder}/{room.Name}.json";
        string text = JsonSerializer.Serialize(layout);
        if (!_ofLayouts.TryGetValue(path, out (string Layout, ContentLibrary Library) kept) || kept.Layout != text)
        {
            File.WriteAllText(Path.Combine(Root, path), text);
            _ofLayouts[path] = kept = (text, new ContentLibrary(Root));
        }

        _library = kept.Library;
        return path;
    }

    /// <summary>
    /// Writes <paramref name="data"/> as the data file <paramref name="name"/>, as the check authors it, and returns its
    /// path within the assets.
    /// </summary>
    public string WriteData(string name, System.Text.Json.Nodes.JsonNode data)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(data);
        string path = $"{DataFolder}/{name}.json";
        File.WriteAllText(Path.Combine(Root, path), data.ToJsonString());
        _library = null;
        _ofLayouts.Clear();
        return path;
    }

    /// <summary>Reads the project's data file <paramref name="path"/>, for a check to author its own from.</summary>
    public static System.Text.Json.Nodes.JsonNode ReadProjectData(string path) =>
        System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(ProjectSettings.GlobalizePath($"res://assets/{path}")))
            ?? throw new InvalidOperationException($"The data file {path} holds nothing.");

    /// <summary>Takes away the junctions, each by itself, leaving what they lead to as it is, and then the folder's own files.</summary>
    public void Dispose()
    {
        foreach (string link in _junctions)
            Directory.Delete(link);
        _junctions.Clear();
        Directory.Delete(Path.Combine(Root, LayoutFolder), recursive: true);
        Directory.Delete(Path.Combine(Root, DataFolder), recursive: true);
        File.Delete(Path.Combine(Root, PictureNames.File));
        Directory.Delete(Root);
    }

    /// <summary>Makes <paramref name="link"/> a junction to <paramref name="target"/>, which needs no privilege, as a link does.</summary>
    private static void Junction(string link, string target)
    {
        var start = new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        // Both in Windows' own form: Godot's paths are written with forward slashes, and mklink takes an unquoted path
        // with no space in it, as C:/git/..., for a switch ("Invalid switch - "git"").
        foreach (string argument in new[] { "/c", "mklink", "/J", Path.GetFullPath(link), Path.GetFullPath(target) })
            start.ArgumentList.Add(argument);
        using Process process = Process.Start(start) ?? throw new InvalidOperationException("cmd.exe could not be started to make a junction.");
        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0 || !Directory.Exists(link))
            throw new InvalidOperationException($"The junction {link} to {target} was not made (exit {process.ExitCode}): {output}");
    }
}
