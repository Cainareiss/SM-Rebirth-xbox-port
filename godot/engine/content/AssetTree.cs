namespace Engine.Content;

/// <summary>
/// The assets tree with the folders laid over it flattened, worked out whole before anything of it is read (#4883): the
/// one file every path reads, from the first folder laid over the tree that holds it, or else the tree's; every data
/// file's values, read and laid key by key (<see cref="Rebirth.Json.JsonLayers"/>); and the pictures' names, the tree's
/// with the folders' laid over them (<see cref="PictureNames"/>). What a path reads is never looked for on the disk once
/// it is made. The tree alone is made as the first library is made (<see cref="Of"/>); the folders are laid over it as
/// they are laid over the library (<see cref="LaidOver"/>), the tree itself not read again.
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

    /// <summary>The tree alone, which folders are laid over; null for the tree alone itself.</summary>
    private readonly AssetTree? _tree;

    private AssetTree(Dictionary<string, Entry> files, Dictionary<string, string> data, PictureNames pictures, AssetTree? tree)
    {
        (_files, _data, Pictures, _tree) = (files, data, pictures, tree);
    }

    /// <summary>
    /// The pictures by their names: the tree's list (<see cref="PictureNames.File"/>) with the folders' lists laid over it.
    /// The list is the pictures' own form, the index every picture is asked through, and not a data file's values.
    /// </summary>
    public PictureNames Pictures { get; }

    /// <summary>The tree at <paramref name="root"/>, an absolute path, alone: every file of it found, every data file read, and its pictures' names.</summary>
    /// <exception cref="ContentException">The pictures' names cannot be read.</exception>
    public static AssetTree Of(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        var files = new Dictionary<string, Entry>(StringComparer.Ordinal);
        var data = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string path, string file) in FilesOf(root))
        {
            files[path] = new Entry(file, Laid: false);
            if (IsData(path))
                data[path] = File.ReadAllText(file);
        }

        return new AssetTree(files, data, PictureNames.Of(root), tree: null);
    }

    /// <summary>
    /// The tree with the folders at <paramref name="folders"/>, absolute paths, laid over it, the first over the rest, in
    /// place of any laid over it before: every file of each found, and every data file each holds laid over the tree's.
    /// </summary>
    /// <exception cref="ContentException">A data file's layers are not JSON documents that lay over one another, or a folder's pictures' names cannot be read.</exception>
    public AssetTree LaidOver(IReadOnlyList<string> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        AssetTree tree = _tree ?? this;
        var holders = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string folder in folders)
        {
            foreach ((string path, string file) in FilesOf(folder))
            {
                if (!holders.TryGetValue(path, out List<string>? held))
                    holders[path] = held = [];
                held.Add(file);
            }
        }

        var files = new Dictionary<string, Entry>(tree._files, StringComparer.Ordinal);
        var data = new Dictionary<string, string>(tree._data, StringComparer.Ordinal);
        IReadOnlyList<string> names = [];
        foreach ((string path, List<string> held) in holders)
        {
            files[path] = new Entry(held[0], Laid: true);
            if (path == PictureNames.File)
            {
                names = [.. held.Select(File.ReadAllText)];
                continue;
            }

            if (!IsData(path))
                continue;
            List<string> layers = [.. held.Select(File.ReadAllText)];
            if (tree._data.TryGetValue(path, out string? under))
                layers.Add(under);
            try
            {
                data[path] = Rebirth.Json.JsonLayers.Merge(layers);
            }
            catch (Rebirth.Json.JsonReadException exception)
            {
                throw new ContentException(path, exception.Message, exception);
            }
        }

        return new AssetTree(files, data, tree.Pictures.LaidOver(names), tree);
    }

    /// <summary>Whether the file at <paramref name="path"/> is a data file: one written as JSON, but the pictures' names, which are the pictures' own form.</summary>
    private static bool IsData(string path) => path.EndsWith(DataEnding, StringComparison.Ordinal) && path != PictureNames.File;

    /// <summary>Every file under <paramref name="folder"/>, by its path below the folder, its folders parted by "/", with its absolute path.</summary>
    private static IEnumerable<(string Path, string File)> FilesOf(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(file => (Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/'), file));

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
