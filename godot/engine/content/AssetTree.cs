namespace Engine.Content;

/// <summary>
/// The assets tree with the folders laid over it flattened, worked out whole before anything of it is read (#4883): the
/// one file every path reads, from the first folder laid over the tree that holds it, or else the tree's; and every data
/// file's values, read and laid key by key (<see cref="Rebirth.Json.JsonLayers"/>). What a path reads is never looked for
/// on the disk once it is made. It is made as the first library is made and again as other folders are laid over the
/// tree (<see cref="ContentLibrary.LayOver"/>).
/// </summary>
internal sealed class AssetTree
{
    /// <summary>The file a path reads, as an absolute path, and whether a folder laid over the tree holds it.</summary>
    internal readonly record struct Entry(string File, bool Laid);

    /// <summary>The ending of a data file, read as JSON.</summary>
    private const string DataEnding = ".json";

    /// <summary>The file each path reads, by its path in the tree, its folders parted by "/".</summary>
    private readonly Dictionary<string, Entry> _files;

    /// <summary>Each data file's values as the tree and the folders laid over it give them, as the text of one JSON document, by its path.</summary>
    private readonly Dictionary<string, string> _data;

    private AssetTree(Dictionary<string, Entry> files, Dictionary<string, string> data, IReadOnlyList<string> laidPictureNames)
    {
        (_files, _data, LaidPictureNames) = (files, data, laidPictureNames);
    }

    /// <summary>
    /// The lists of the pictures' names the folders laid over the tree hold, first first, as text: the pictures' names
    /// are their own form (<see cref="PictureNames.LaidOver"/>), not a data file's values.
    /// </summary>
    public IReadOnlyList<string> LaidPictureNames { get; }

    /// <summary>
    /// The tree at <paramref name="root"/> with the folders at <paramref name="laid"/> laid over it, the first over the
    /// rest, every one an absolute path: every file of each found, and every data file read and laid.
    /// </summary>
    /// <exception cref="ContentException">A data file's layers are not JSON documents that lay over one another.</exception>
    public static AssetTree Of(string root, IReadOnlyList<string> laid)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(laid);
        var holders = new Dictionary<string, List<Entry>>(StringComparer.Ordinal);
        foreach (string folder in laid)
            Find(folder, isLaid: true, holders);
        Find(root, isLaid: false, holders);

        var files = new Dictionary<string, Entry>(holders.Count, StringComparer.Ordinal);
        var data = new Dictionary<string, string>(StringComparer.Ordinal);
        IReadOnlyList<string> laidPictureNames = [];
        foreach ((string path, List<Entry> held) in holders)
        {
            files[path] = held[0];
            if (path == PictureNames.File)
            {
                laidPictureNames = [.. held.Where(entry => entry.Laid).Select(entry => File.ReadAllText(entry.File))];
                continue;
            }

            if (path == PictureNames.TagsFile || !path.EndsWith(DataEnding, StringComparison.Ordinal))
                continue;
            try
            {
                data[path] = Rebirth.Json.JsonLayers.Merge([.. held.Select(entry => File.ReadAllText(entry.File))]);
            }
            catch (Rebirth.Json.JsonReadException exception)
            {
                throw new ContentException(path, exception.Message, exception);
            }
        }

        return new AssetTree(files, data, laidPictureNames);
    }

    /// <summary>Adds every file under <paramref name="folder"/> to <paramref name="holders"/>, by its path below the folder.</summary>
    private static void Find(string folder, bool isLaid, Dictionary<string, List<Entry>> holders)
    {
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            string path = Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/');
            if (!holders.TryGetValue(path, out List<Entry>? held))
                holders[path] = held = [];
            held.Add(new Entry(file, isLaid));
        }
    }

    /// <summary>The file <paramref name="path"/> reads, if any does.</summary>
    public bool TryGetFile(string path, out Entry entry) => _files.TryGetValue(path, out entry);

    /// <summary>The values of the data file at <paramref name="path"/>, as the text of one JSON document, if there is one.</summary>
    public bool TryGetData(string path, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out string text) => _data.TryGetValue(path, out text);

    /// <summary>The paths below <paramref name="folder"/> of every file under it, its folders parted by "/".</summary>
    public IEnumerable<string> FilesWithin(string folder)
    {
        string prefix = folder.TrimEnd('/') + "/";
        return _files.Keys.Where(path => path.StartsWith(prefix, StringComparison.Ordinal)).Select(path => path[prefix.Length..]);
    }
}
