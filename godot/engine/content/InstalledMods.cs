using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Engine.Content;

/// <summary>
/// The mods installed in the game's own data (#4860): each a folder of files laid out as the assets tree is, with its
/// manifest (<c>mod.json</c>) at its top, unpacked from an archive or downloaded, and the list of them, in the player's
/// order with each switched on or off, in <c>installed.json</c> beside them, with the places the player added to find
/// mods in. They are installed, switched, ordered and taken
/// away only through the game, and nothing else writes where they lie, so the assets made again with an update leave
/// them as they are. The switched-on mods are laid over the assets (<see cref="ContentLibrary.LayOver"/>), the first over
/// the rest.
/// </summary>
/// <remarks>
/// A mod may have options (#4859), parts the player switches on and off on their own, which its manifest lists: each
/// option's files lie in the mod's folder <c>options/&lt;id&gt;/</c>, and are laid over the mod's own files, the first
/// option over the rest, while the mod and the option are both on. A part, the mod's own files or an option's, changes
/// play unless every file it holds is one the game names as only look or sound
/// (<see cref="Core.GameDefinition.IsLookOrSound"/>): while play is held to the game's own, those parts are not laid.
/// </remarks>
public sealed partial class InstalledMods
{
    /// <summary>The manifest's name, at the top of a mod's archive and of its folder.</summary>
    public const string ManifestFile = "mod.json";

    /// <summary>The folder of the game's own folder the mods are installed in.</summary>
    public const string Folder = "mods";

    /// <summary>The folder in a mod that holds its options' files, each option's in a folder named by its id.</summary>
    public const string OptionsFolder = "options";

    /// <summary>
    /// No mods, and none can be installed: what a session plays with that is no player's game, a recording's or a
    /// check's, so that it reads the game's own assets alone.
    /// </summary>
    public static InstalledMods None { get; } = new();

    /// <summary>The list of the mods installed, beside their folders.</summary>
    private const string ListFile = "installed.json";

    /// <summary>The folder a mod is unpacked into before it takes its place, beside their folders.</summary>
    private const string Staging = ".installing";

    /// <summary>The folder they are installed in, an absolute path.</summary>
    private readonly string _folder;

    /// <summary>Whether a file, by its path in a mod, is only look or sound.</summary>
    private readonly Func<string, bool> _isLookOrSound;

    private readonly List<InstalledMod> _mods = [];
    private readonly List<string> _sources = [];

    /// <summary>No mods, kept nowhere (<see cref="None"/>).</summary>
    private InstalledMods()
    {
        _folder = "";
        _isLookOrSound = static _ => false;
    }

    /// <summary>Whether mods can be installed here: not in <see cref="None"/>.</summary>
    public bool Installs => _folder.Length > 0;
    /// <summary>
    /// The mods installed in <paramref name="folder"/>, made if it is not there, each judged as changing play or not by
    /// <paramref name="isLookOrSound"/>.
    /// </summary>
    /// <exception cref="ContentException">The list or a mod's manifest cannot be read, or a mod listed has no folder.</exception>
    public InstalledMods(string folder, Func<string, bool> isLookOrSound)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(isLookOrSound);
        _folder = Path.GetFullPath(folder);
        _isLookOrSound = isLookOrSound;
        Directory.CreateDirectory(_folder);
        string list = Path.Combine(_folder, ListFile);
        if (!File.Exists(list))
            return;
        var installed = new Rebirth.Values.InstalledModsData();
        Read(list, installed.Deserialize);
        foreach (Rebirth.Values.InstalledModData mod in installed.Mods)
            _mods.Add(Load(mod.Id, mod.On, mod.Options ?? []));
        _sources.AddRange(installed.Sources);
    }

    /// <summary>Each mod installed, in the player's order: the first is laid over the rest.</summary>
    public IReadOnlyList<InstalledMod> All => _mods;

    /// <summary>
    /// The folders to lay over the assets, first first: of each mod switched on, in order, its options switched on, then
    /// its own files, but for the parts that change play while <paramref name="playHeld"/>, as play is held to the game's
    /// own.
    /// </summary>
    public IReadOnlyList<string> Layers(bool playHeld) =>
        [.. _mods.Where(mod => mod.On).SelectMany(mod => mod.Options
            .Where(option => option.On && !(playHeld && option.ChangesPlay)).Select(option => option.Folder)
            .Concat(playHeld && mod.OwnFilesChangePlay ? [] : [mod.Folder]))];

    /// <summary>
    /// Installs the mod <paramref name="fill"/> puts in the empty folder it is given, its manifest at the top: a mod's files
    /// downloaded, an archive unpacked, a sprite set made from a sheet. A mod of an id already installed takes its place,
    /// its place in the order, its being switched on or off and how its options that it still has are switched kept; a new
    /// one goes last, switched on, its options as its manifest has them. Nothing is changed where the mod cannot be
    /// installed.
    /// </summary>
    /// <param name="fill">Puts the mod's files in the folder, each at <see cref="PlaceIn"/>, or unpacks it there (<see cref="Unpack"/>).</param>
    /// <returns>The mod installed.</returns>
    /// <exception cref="InvalidDataException">A file of it lies outside it, or its manifest is missing or wrong.</exception>
    public InstalledMod Install(Action<string> fill)
    {
        ArgumentNullException.ThrowIfNull(fill);
        string staging = Fresh(Staging);
        try
        {
            fill(staging);
            InstalledMod placed = Place(staging);
            Revision++;
            return placed;
        }
        finally
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
    }

    /// <summary>
    /// Where the file <paramref name="path"/>, a path in a mod with '/' between its folders, lies in the mod's folder
    /// <paramref name="folder"/>, its folders made.
    /// </summary>
    /// <exception cref="InvalidDataException">The path leads outside the mod.</exception>
    public static string PlaceIn(string folder, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string top = Path.GetFullPath(folder);
        string file = Path.GetFullPath(Path.Combine(top, path));
        if (Path.IsPathRooted(path) || !file.StartsWith(top + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException($"The mod's {path} names a place outside the mod.");
        Directory.CreateDirectory(Path.GetDirectoryName(file) ?? top);
        return file;
    }

    /// <summary>The places the player added to find mods in, in the order they were added.</summary>
    public IReadOnlyList<string> Sources => _sources;

    /// <summary>Adds <paramref name="source"/> to the places mods are found in, last; one already there stays where it is.</summary>
    public void AddSource(string source)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        if (_sources.Contains(source, StringComparer.OrdinalIgnoreCase))
            return;
        _sources.Add(source);
        Save();
    }

    /// <summary>Takes <paramref name="source"/> away from the places mods are found in; the mods installed from it stay.</summary>
    /// <exception cref="KeyNotFoundException">It is not one of them.</exception>
    public void RemoveSource(string source)
    {
        if (_sources.RemoveAll(each => string.Equals(each, source, StringComparison.OrdinalIgnoreCase)) == 0)
            throw new KeyNotFoundException($"\"{source}\" is not a place mods are found in.");
        Save();
    }

    /// <summary>Takes the mod <paramref name="id"/> away, its folder with it.</summary>
    public void Uninstall(string id)
    {
        InstalledMod mod = Find(id);
        _mods.Remove(mod);
        Save();
        Directory.Delete(mod.Folder, recursive: true);
        Revision++;
    }

    /// <summary>
    /// How many times the files of the mods installed have changed since they were read: a mod installed, one installed
    /// again in place of another of its id (UPDATE), one uninstalled. A mod's folder stays where it was through an
    /// update, so what is laid over the assets is read again where this has changed (<see cref="Core.GameSession.LayMods"/>).
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>Switches the mod <paramref name="id"/> on or off.</summary>
    public void Switch(string id, bool on)
    {
        int at = _mods.IndexOf(Find(id));
        _mods[at] = _mods[at] with { On = on };
        Save();
    }

    /// <summary>Switches the option <paramref name="option"/> of the mod <paramref name="id"/> on or off.</summary>
    /// <exception cref="KeyNotFoundException">The mod is not installed, or has no such option.</exception>
    public void SwitchOption(string id, string option, bool on)
    {
        int at = _mods.IndexOf(Find(id));
        InstalledMod mod = _mods[at];
        if (mod.Options.All(each => each.Id != option))
            throw new KeyNotFoundException($"The mod \"{id}\" has no option \"{option}\".");
        _mods[at] = mod with { Options = [.. mod.Options.Select(each => each.Id == option ? each with { On = on } : each)] };
        Save();
    }

    /// <summary>Moves the mod <paramref name="id"/> <paramref name="by"/> places down the order, no further than its ends.</summary>
    public void Move(string id, int by)
    {
        InstalledMod mod = Find(id);
        int from = _mods.IndexOf(mod);
        int to = Math.Clamp(from + by, 0, _mods.Count - 1);
        _mods.RemoveAt(from);
        _mods.Insert(to, mod);
        Save();
    }

    /// <summary>The mod installed as <paramref name="id"/>.</summary>
    /// <exception cref="KeyNotFoundException">None is.</exception>
    public InstalledMod Find(string id) =>
        _mods.FirstOrDefault(mod => mod.Id == id) ?? throw new KeyNotFoundException($"No mod \"{id}\" is installed.");

    /// <summary>
    /// Unpacks the mod in <paramref name="archive"/>, a zip whose manifest lies at its top or at the top of its one folder,
    /// into <paramref name="folder"/>, its manifest's folder its top.
    /// </summary>
    /// <exception cref="InvalidDataException">The archive is no zip, has no manifest, or names a file outside itself.</exception>
    public static void Unpack(byte[] archive, string folder)
    {
        ArgumentNullException.ThrowIfNull(archive);
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        string[] manifests = ManifestsIn(zip);
        if (manifests.Length != 1)
            throw new InvalidDataException(manifests.Length == 0
                ? $"The archive has no {ManifestFile} at its top or at the top of its one folder."
                : $"The archive has {manifests.Length} manifests: {string.Join(", ", manifests)}.");
        string top = manifests[0][..^ManifestFile.Length];
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            string name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/'))
                continue;
            if (!name.StartsWith(top, StringComparison.Ordinal))
                throw new InvalidDataException($"The archive's {name} lies outside the folder of its manifest.");
            entry.ExtractToFile(PlaceIn(folder, name[top.Length..]));
        }
    }

    /// <summary>
    /// Whether the zip <paramref name="archive"/> holds a manifest at its top or at the top of its one folder: whether it
    /// is a mod's archive, which <see cref="Unpack"/> unpacks, and not something the game makes a mod of (#4884).
    /// </summary>
    /// <exception cref="InvalidDataException">The archive is no zip.</exception>
    public static bool HoldsManifest(byte[] archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        return ManifestsIn(zip).Length > 0;
    }

    /// <summary>The manifests in <paramref name="zip"/> at its top or at the top of one of its folders, by their paths in it.</summary>
    private static string[] ManifestsIn(ZipArchive zip) => [.. zip.Entries.Select(entry => entry.FullName.Replace('\\', '/'))
        .Where(name => name == ManifestFile || (name.EndsWith("/" + ManifestFile, StringComparison.Ordinal) && name.Count(c => c == '/') == 1))];

    /// <summary>
    /// The manifest of a mod the game makes of something the player imported, a sprite sheet or a shader pack: named
    /// <paramref name="name"/>, its id <paramref name="kind"/>, '-', and the name in lower case with whatever an id cannot
    /// hold made '-', at version 1, made for every game version.
    /// </summary>
    public static Rebirth.Values.ModManifestData MadeManifest(string kind, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentNullException.ThrowIfNull(name);
        string id = new([.. name.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-')]);
        return new Rebirth.Values.ModManifestData { Id = $"{kind}-{id}", Name = name, Version = "1", GameVersions = "0" };
    }

    /// <summary>
    /// Puts the mod unpacked in <paramref name="staging"/> in its place, in place of one installed under its id, and
    /// lists it.
    /// </summary>
    /// <exception cref="InvalidDataException">Its manifest is wrong.</exception>
    private InstalledMod Place(string staging)
    {
        Rebirth.Values.ModManifestData manifest = ReadManifest(Path.Combine(staging, ManifestFile));
        CheckFiles(staging, manifest);
        string folder = Path.Combine(_folder, manifest.Id);
        int at = _mods.FindIndex(mod => mod.Id == manifest.Id);
        bool on = at < 0 || _mods[at].On;
        Dictionary<string, bool> choices = at < 0 ? [] : _mods[at].Options.ToDictionary(option => option.Id, option => option.On);
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
        Directory.Move(staging, folder);
        InstalledMod placed = Load(manifest.Id, on, choices);
        if (at < 0)
            _mods.Add(placed);
        else
            _mods[at] = placed;
        Save();
        return placed;
    }

    /// <summary>The mod in its folder, as the list has it, its options switched as <paramref name="choices"/> says where it says.</summary>
    /// <exception cref="ContentException">It has no folder, its manifest cannot be read, or its options' folders are not its options'.</exception>
    private InstalledMod Load(string id, bool on, IReadOnlyDictionary<string, bool> choices)
    {
        string folder = Path.Combine(_folder, id);
        if (!Directory.Exists(folder))
            throw new ContentException(Path.Combine(_folder, ListFile), $"lists the mod \"{id}\", which has no folder.");
        Rebirth.Values.ModManifestData manifest;
        try
        {
            manifest = ReadManifest(Path.Combine(folder, ManifestFile));
        }
        catch (InvalidDataException wrong)
        {
            throw new ContentException(Path.Combine(folder, ManifestFile), wrong.Message, wrong);
        }

        if (manifest.Id != id)
            throw new ContentException(Path.Combine(folder, ManifestFile), $"names the mod \"{manifest.Id}\", in the folder of \"{id}\".");
        try
        {
            CheckFiles(folder, manifest);
        }
        catch (InvalidDataException wrong)
        {
            throw new ContentException(folder, wrong.Message, wrong);
        }

        bool ownFilesChangePlay = ChangesPlay(folder, path => path != ManifestFile && !path.StartsWith(OptionsFolder + "/", StringComparison.Ordinal));
        InstalledOption[] options = [.. (manifest.Options ?? []).Select(option =>
        {
            string within = Path.Combine(folder, OptionsFolder, option.Id);
            return new InstalledOption(option.Id, option.Name, option.Description, choices.TryGetValue(option.Id, out bool chosen) ? chosen : option.On,
                within, ChangesPlay(within, static _ => true));
        })];
        return new InstalledMod(id, manifest, on, folder, ownFilesChangePlay, options);
    }

    /// <summary>Whether a file in <paramref name="folder"/> whose path there <paramref name="counts"/> is not only look or sound.</summary>
    private bool ChangesPlay(string folder, Func<string, bool> counts) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .Select(file => Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/'))
        .Any(path => counts(path) && !_isLookOrSound(path));

    /// <summary>
    /// Checks that the mod in <paramref name="folder"/>, which <paramref name="manifest"/> describes, has a folder of files
    /// for each of its options and none for an option it does not have, and each of its previews, a picture no larger than
    /// the standard screen (<see cref="PreviewSizeOf"/>).
    /// </summary>
    /// <exception cref="InvalidDataException">An option has no folder, a folder is no option's, or a preview is missing or wrong.</exception>
    private static void CheckFiles(string folder, Rebirth.Values.ModManifestData manifest)
    {
        foreach (string preview in manifest.Previews ?? [])
        {
            string file = Path.Combine(folder, preview);
            if (!File.Exists(file))
                throw new InvalidDataException($"The mod's preview {preview} is not in it.");
            PreviewSizeOf(File.ReadAllBytes(file), preview);
        }

        string[] ids = [.. (manifest.Options ?? []).Select(option => option.Id)];
        string options = Path.Combine(folder, OptionsFolder);
        string[] present = Directory.Exists(options) ? [.. Directory.EnumerateDirectories(options).Select(Path.GetFileName).OfType<string>()] : [];
        if (ids.FirstOrDefault(id => !present.Contains(id, StringComparer.Ordinal)) is { } missing)
            throw new InvalidDataException($"The mod's option \"{missing}\" has no folder {OptionsFolder}/{missing}.");
        if (present.FirstOrDefault(name => !ids.Contains(name, StringComparer.Ordinal)) is { } stray)
            throw new InvalidDataException($"The mod's folder {OptionsFolder}/{stray} is none of its options'.");
        if (Directory.Exists(options) && Directory.EnumerateFiles(options).FirstOrDefault() is { } loose)
            throw new InvalidDataException($"The mod's {OptionsFolder}/{Path.GetFileName(loose)} lies in no option's folder.");
    }

    /// <summary>The manifest at <paramref name="file"/>, checked.</summary>
    /// <exception cref="InvalidDataException">It is missing, not a manifest, or gives a wrong id, or no name or version.</exception>
    private static Rebirth.Values.ModManifestData ReadManifest(string file) =>
        File.Exists(file) ? ManifestOf(File.ReadAllText(file)) : throw new InvalidDataException($"The mod has no {ManifestFile}.");

    /// <summary>The manifest <paramref name="text"/> gives, checked.</summary>
    /// <exception cref="InvalidDataException">It is not a manifest, or gives a wrong id or source, or no name or version.</exception>
    public static Rebirth.Values.ModManifestData ManifestOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var manifest = new Rebirth.Values.ModManifestData();
        try
        {
            manifest.Deserialize(text);
        }
        catch (Rebirth.Json.JsonReadException wrong)
        {
            throw new InvalidDataException($"Its {ManifestFile} cannot be read: {wrong.Message}", wrong);
        }

        if (!ModId().IsMatch(manifest.Id))
            throw new InvalidDataException($"Its id \"{manifest.Id}\" is not lower-case letters, figures, '-' and '_', beginning with a letter or figure.");
        if (manifest.Name.Length == 0 || manifest.Version.Length == 0)
            throw new InvalidDataException($"Its {ManifestFile} gives no name or no version.");
        if (manifest.Source is { } source && !Source().IsMatch(source))
            throw new InvalidDataException($"Its source \"{source}\" is not a GitHub repository, owner/repository.");
        var optionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (Rebirth.Values.ModOptionData option in manifest.Options ?? [])
        {
            if (!ModId().IsMatch(option.Id))
                throw new InvalidDataException($"Its option's id \"{option.Id}\" is not lower-case letters, figures, '-' and '_', beginning with a letter or figure.");
            if (!optionIds.Add(option.Id))
                throw new InvalidDataException($"It gives the option \"{option.Id}\" twice.");
            if (option.Name.Length == 0)
                throw new InvalidDataException($"Its option \"{option.Id}\" has no name.");
        }

        var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string tag in manifest.Tags ?? [])
        {
            if (tag.Trim().Length == 0 || tag.Trim() != tag)
                throw new InvalidDataException($"Its tag \"{tag}\" is empty, or begins or ends with a space.");
            if (!tags.Add(tag))
                throw new InvalidDataException($"It gives the tag \"{tag}\" twice.");
        }

        foreach (string preview in manifest.Previews ?? [])
        {
            if (!PreviewPath().IsMatch(preview) || preview.Split('/').Any(part => part is "" or "." or ".."))
                throw new InvalidDataException($"Its preview \"{preview}\" is not a path in the mod to a .png, its folders parted by '/'.");
        }

        return manifest;
    }

    /// <summary>
    /// The size of the preview picture <paramref name="png"/>, the mod's file <paramref name="path"/>: a PNG, shown as it
    /// is or enlarged a whole number of times, and so no larger than the standard screen
    /// (<see cref="Core.GameSession.StandardScreen"/>).
    /// </summary>
    /// <exception cref="InvalidDataException">It is not a PNG, or it is larger than the standard screen.</exception>
    public static Godot.Vector2I PreviewSizeOf(byte[] png, string path)
    {
        ArgumentNullException.ThrowIfNull(png);
        ReadOnlySpan<byte> signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
        if (png.Length < 24 || !png.AsSpan(0, 8).SequenceEqual(signature) || !png.AsSpan(12, 4).SequenceEqual("IHDR"u8))
            throw new InvalidDataException($"The mod's preview {path} is not a PNG.");
        var size = new Godot.Vector2I(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)),
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));
        Godot.Vector2I most = Core.GameSession.StandardScreen;
        if (size.X <= 0 || size.Y <= 0 || size.X > most.X || size.Y > most.Y)
            throw new InvalidDataException($"The mod's preview {path} is {size.X} by {size.Y}; a preview is at most the screen, {most.X} by {most.Y}.");
        return size;
    }

    /// <summary>Writes the list of the mods, in order.</summary>
    private void Save()
    {
        var installed = new Rebirth.Values.InstalledModsData
        {
            Mods = [.. _mods.Select(mod => new Rebirth.Values.InstalledModData
            {
                Id = mod.Id,
                On = mod.On,
                Options = mod.Options.Count == 0 ? null : mod.Options.ToDictionary(option => option.Id, option => option.On),
            })],
            Sources = [.. _sources],
        };
        File.WriteAllText(Path.Combine(_folder, ListFile), installed.Serialize());
    }

    /// <summary>An empty folder named <paramref name="name"/> beside the mods, what was there before taken away.</summary>
    private string Fresh(string name)
    {
        if (!Installs)
            throw new InvalidOperationException("No mods are kept where none can be installed.");
        string folder = Path.Combine(_folder, name);
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>Reads the data file at <paramref name="file"/> through <paramref name="deserialize"/>, naming it in a failure.</summary>
    private static void Read(string file, Action<string> deserialize)
    {
        try
        {
            deserialize(File.ReadAllText(file));
        }
        catch (Rebirth.Json.JsonReadException wrong)
        {
            throw new ContentException(file, wrong.Message, wrong);
        }
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]*$")]
    private static partial Regex ModId();

    [GeneratedRegex(@"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")]
    private static partial Regex Source();

    [GeneratedRegex(@"^[A-Za-z0-9_./-]+\.png$")]
    private static partial Regex PreviewPath();
}

/// <summary>A mod installed (<see cref="InstalledMods"/>).</summary>
/// <param name="Id">Its id, which names its folder.</param>
/// <param name="Manifest">Its manifest.</param>
/// <param name="On">Whether it is switched on.</param>
/// <param name="Folder">Its folder, an absolute path.</param>
/// <param name="OwnFilesChangePlay">
/// Whether its own files, outside its options', hold one that is not only look or sound, and so are not laid while play
/// is held to the game's own.
/// </param>
/// <param name="Options">Its options, in its manifest's order, the first laid over the rest.</param>
public sealed record InstalledMod(string Id, Rebirth.Values.ModManifestData Manifest, bool On, string Folder, bool OwnFilesChangePlay, IReadOnlyList<InstalledOption> Options)
{
    /// <summary>Whether a part of it, its own files or an option's, changes play, which TAS SYNC sets aside.</summary>
    public bool ChangesPlay => OwnFilesChangePlay || Options.Any(option => option.ChangesPlay);
}

/// <summary>An option of a mod installed (<see cref="InstalledMods"/>), a part of it the player switches on its own.</summary>
/// <param name="Id">Its id, which names its folder.</param>
/// <param name="Name">Its name, as the mod's page shows it.</param>
/// <param name="Description">What it does; none where the mod does not say.</param>
/// <param name="On">Whether it is switched on.</param>
/// <param name="Folder">Its folder of files, an absolute path.</param>
/// <param name="ChangesPlay">Whether it holds a file that is not only look or sound, and so is not laid while play is held to the game's own.</param>
public sealed record InstalledOption(string Id, string Name, string? Description, bool On, string Folder, bool ChangesPlay);
