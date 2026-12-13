namespace Engine.Content;

/// <summary>
/// The pictures of an assets tree by their names (#4749): each picture is stored once, with every flip and rotation of
/// it, in a file named by its id, and every name the game asks for a picture by is listed, with the id of the file that
/// holds what it shows, the turn that makes it from the file (<see cref="PictureTurn"/>, as its number) and its size in the
/// game's pixels (<see cref="SizeOf"/>), in one data file at the tree's root (<see cref="File"/>):
/// <c>{ "pictures": { name: { "id": id, "turn": turn, "size": [width, height] } } }</c>. It is read
/// whole, once, as the first library of the
/// tree is made, and kept in memory: a name is turned into its file and its turn without a look at the disk. The mods laid
/// over the tree lay their own lists over it as any data file's are laid (<see cref="LaidOver"/>, #4860): a name's id,
/// turn and size each come from the first that gives them, and the tree's where none does.
/// </summary>
public sealed class PictureNames
{
    /// <summary>The data file of the pictures' names, at the root of the assets tree.</summary>
    public const string File = "pictures.json";

    /// <summary>
    /// The pictures' tags the extractor writes beside their names, for a tool to edit sprites with: the game never reads
    /// it, and nothing of it is read as the assets are flattened (<see cref="AssetTree"/>).
    /// </summary>
    public const string TagsFile = "pictures.tags.json";

    /// <summary>How many hexadecimal digits a picture's id is.</summary>
    private const int IdDigits = 16;

    /// <summary>Each name's id, as a number, and the turn that makes what it shows from the file of the id.</summary>
    private readonly Dictionary<string, (ulong Id, PictureTurn Turn)> _ids;

    /// <summary>Each name's size in the game's pixels.</summary>
    private readonly Dictionary<string, Godot.Vector2I> _sizes;

    /// <summary>
    /// The names showing each file turned each way, made the first time the names sharing a picture are asked for
    /// (<see cref="Sharing"/>).
    /// </summary>
    private readonly Lazy<Dictionary<(ulong Id, PictureTurn Turn), string[]>> _named;

    /// <summary>
    /// The names read of each tree, by its folder, with when its file was last written: every library of a tree, and the
    /// editor makes one for each thing it shows, reads them once, and again only once the extractor has written them anew.
    /// </summary>
    private static readonly Dictionary<string, (DateTime Written, PictureNames Names)> Read = new(StringComparer.Ordinal);

    private PictureNames(Dictionary<string, (ulong Id, PictureTurn Turn)> ids, Dictionary<string, Godot.Vector2I> sizes)
    {
        _ids = ids;
        _sizes = sizes;
        _named = new Lazy<Dictionary<(ulong Id, PictureTurn Turn), string[]>>(() => _ids.GroupBy(pair => pair.Value, pair => pair.Key)
            .ToDictionary(group => group.Key, group => group.Order(StringComparer.Ordinal).ToArray()));
    }

    /// <summary>The pictures' names of the assets tree in the folder <paramref name="root"/>, an absolute path.</summary>
    /// <exception cref="ContentException">The tree has no list of its pictures' names, or one the game cannot read.</exception>
    public static PictureNames Of(string root)
    {
        string file = Path.Combine(root, File);
        if (!System.IO.File.Exists(file))
            throw new ContentException(File, "does not exist in the assets folder: the assets were made by an extractor that stores no picture by its name.");
        DateTime written = System.IO.File.GetLastWriteTimeUtc(file);
        lock (Read)
        {
            if (Read.TryGetValue(root, out var known) && known.Written == written)
                return known.Names;
            (var ids, var sizes) = ReadIds(System.IO.File.ReadAllText(file), File);
            var names = new PictureNames(ids, sizes);
            Read[root] = (written, names);
            return names;
        }
    }

    /// <summary>
    /// These names with the lists <paramref name="layers"/> laid over them, the first over the rest, each the text of a
    /// mod's <see cref="File"/>: each name's values key by key from the first that gives each, and the tree's where none
    /// does (<see cref="Rebirth.Json.JsonLayers"/>). Only the names the layers give are laid, so a mod's list costs what it
    /// holds, however many names the tree's has. These names themselves where no layer gives a list.
    /// </summary>
    /// <exception cref="ContentException">A list is not one, or a name it gives has not, with the tree's, an id, a turn and a size the game can read.</exception>
    public PictureNames LaidOver(IReadOnlyList<string> layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (layers.Count == 0)
            return this;
        var given = new HashSet<string>(StringComparer.Ordinal);
        foreach (string layer in layers)
        {
            try
            {
                given.UnionWith(NamesIn(layer));
            }
            catch (Rebirth.Json.JsonReadException exception)
            {
                throw new ContentException(File, $"of a mod cannot be read: {exception.Message}", exception);
            }
        }

        // The tree's own values of the names given, as the last layer, for the values the mods leave out.
        var tree = new PictureNamesData();
        foreach (string name in given)
        {
            if (_ids.TryGetValue(name, out var shown))
            {
                tree.Pictures[name] = new PictureNameData
                {
                    Id = shown.Id.ToString("x16", System.Globalization.CultureInfo.InvariantCulture),
                    Turn = (int)shown.Turn,
                    Size = [_sizes[name].X, _sizes[name].Y],
                };
            }
        }

        string laid;
        try
        {
            laid = Rebirth.Json.JsonLayers.Merge([.. layers, tree.Serialize()]);
        }
        catch (Rebirth.Json.JsonReadException exception)
        {
            throw new ContentException(File, $"of a mod cannot be read: {exception.Message}", exception);
        }

        (var ids, var sizes) = ReadIds(laid, $"{File} laid over by the mods");
        var allIds = new Dictionary<string, (ulong Id, PictureTurn Turn)>(_ids, StringComparer.Ordinal);
        var allSizes = new Dictionary<string, Godot.Vector2I>(_sizes, StringComparer.Ordinal);
        foreach ((string name, var shown) in ids)
        {
            allIds[name] = shown;
            allSizes[name] = sizes[name];
        }

        return new PictureNames(allIds, allSizes);
    }

    /// <summary>
    /// The names a list <paramref name="layer"/> gives, whatever of each it gives: a mod's list may give a name its id
    /// alone, the rest of it the tree's.
    /// </summary>
    /// <exception cref="Rebirth.Json.JsonReadException">The list is not JSON.</exception>
    private static List<string> NamesIn(string layer)
    {
        var names = new List<string>();
        var reader = new Rebirth.Json.JsonReader(layer);
        reader.BeginObject();
        while (reader.NextProperty(out string key))
        {
            if (key != "pictures")
            {
                reader.SkipValue();
                continue;
            }

            reader.BeginObject();
            while (reader.NextProperty(out string name))
            {
                names.Add(name);
                reader.SkipValue();
            }
        }

        reader.End();
        return names;
    }

    /// <summary>Reads each name's id, turn and size from <paramref name="text"/>, the list named <paramref name="source"/>.</summary>
    private static (Dictionary<string, (ulong Id, PictureTurn Turn)> Ids, Dictionary<string, Godot.Vector2I> Sizes) ReadIds(string text, string source)
    {
        var data = new PictureNamesData();
        try
        {
            data.Deserialize(text);
        }
        catch (Rebirth.Json.JsonReadException exception)
        {
            throw new ContentException(source, exception.Message, exception);
        }

        var ids = new Dictionary<string, (ulong Id, PictureTurn Turn)>(StringComparer.Ordinal);
        var sizes = new Dictionary<string, Godot.Vector2I>(StringComparer.Ordinal);
        foreach ((string name, PictureNameData picture) in data.Pictures)
        {
            if (picture.Id.Length != IdDigits || !ulong.TryParse(picture.Id, System.Globalization.NumberStyles.AllowHexSpecifier, null, out ulong number))
                throw new ContentException(source, $"gives the picture {name} the id \"{picture.Id}\", not {IdDigits} hexadecimal digits.");
            if ((picture.Turn & ~(int)PictureTurns.Every) != 0)
                throw new ContentException(source, $"gives the picture {name} the turn {picture.Turn}, which holds more than the turns' three flags.");
            if (picture.Size is not [int width, int height] || width <= 0 || height <= 0)
                throw new ContentException(source, $"gives the picture {name} a size that is not its width and height, each a whole number above none.");
            ids[name] = (number, (PictureTurn)picture.Turn);
            sizes[name] = new Godot.Vector2I(width, height);
        }

        return (ids, sizes);
    }

    /// <summary>Whether a picture is named <paramref name="name"/>.</summary>
    public bool Has(string name) => _ids.ContainsKey(name);

    /// <summary>
    /// The file, a path within the tree, of the picture named <paramref name="name"/>, which a mod laid over the tree may
    /// hold in its place; null where none is.
    /// </summary>
    public string? FileOf(string name) => _ids.TryGetValue(name, out var shown) ? FileOf(shown.Id) : null;

    /// <summary>
    /// The size, in the game's pixels, the picture named <paramref name="name"/> is drawn at, whatever size its file is
    /// (#4759): a file redrawn at a higher resolution shows its finer detail at the size of the picture it was drawn over.
    /// Null where no picture is named so.
    /// </summary>
    public Godot.Vector2I? SizeOf(string name) => _sizes.TryGetValue(name, out Godot.Vector2I size) ? size : null;

    /// <summary>The turn that makes the picture named <paramref name="name"/> from its file (<see cref="FileOf(string)"/>); none where no picture is named so.</summary>
    public PictureTurn TurnOf(string name) => _ids.TryGetValue(name, out var shown) ? shown.Turn : PictureTurn.None;

    /// <summary>The file of the picture whose id is <paramref name="id"/>, in a folder of the ids beginning with its first two digits.</summary>
    private static string FileOf(ulong id)
    {
        string digits = id.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
        return $"pictures/{digits[..2]}/{digits}.png";
    }

    /// <summary>
    /// The names of the picture named <paramref name="name"/>: every name that shows its pixels, the same way round, itself
    /// among them; itself alone where it is the only one, or where no picture is named so.
    /// </summary>
    public IReadOnlyList<string> Sharing(string name) => _ids.TryGetValue(name, out var shown) ? _named.Value[shown] : [name];
}
