using System.Threading.Tasks;
using Engine.Content;
using Godot;

namespace Game.Menus;

/// <summary>
/// The mods a GitHub repository holds (#4860), read from it as the player browses. Every repository holds them as the
/// project's does, in a folder <c>Mods</c> at its top: its version manifest, <c>Mods/mods.json</c>
/// (<see cref="Rebirth.Values.ModRepositoryData"/>), names each mod and the versions of it there, each with the game
/// versions it is made for, a range written as NuGet writes one; a version's files are in
/// <c>Mods/&lt;id&gt;/&lt;version&gt;/</c>, laid out as a mod's are. A mod is offered at its newest version made for the
/// running game. Everything is read at the repository's newest commit, and each file downloaded is checked against the git
/// hash GitHub gives of it, so that what is installed is what the repository holds.
/// </summary>
public static class ModRepository
{
    /// <summary>The folder at a repository's top that holds its mods.</summary>
    public const string Folder = "Mods";

    /// <summary>The version manifest's name, in that folder.</summary>
    public const string Manifest = "mods.json";

    /// <summary>Where GitHub serves a repository's files as they were at a commit.</summary>
    private const string Files = "https://raw.githubusercontent.com";

    /// <summary>How a file Git LFS keeps elsewhere begins in the repository, in its place.</summary>
    private static readonly byte[] LfsPointer = "version https://git-lfs.github.com/spec/"u8.ToArray();

    /// <summary>
    /// The repository <paramref name="named"/>, named in any case, as GitHub writes its name, and the mods it offers to a
    /// game of version <paramref name="running"/>: each at its newest version made for it, those with none left out.
    /// </summary>
    /// <exception cref="IOException">GitHub could not be asked, or did not answer: the repository or its manifest is not there.</exception>
    /// <exception cref="InvalidDataException">Its manifest is wrong: a mod's id, name, version or range of game versions.</exception>
    public static async Task<(string Repository, IReadOnlyList<RepositoryMod> Mods)> List(string named, NuGetVersion? running, SceneTree frames)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(named);
        var found = new Rebirth.Values.GitHubRepositoryData();
        found.Deserialize(await Text($"{GitHub.Api}/repos/{named}", frames));
        string repository = found.FullName;
        var commit = new Rebirth.Values.GitHubCommitData();
        commit.Deserialize(await Text($"{GitHub.Api}/repos/{repository}/commits/HEAD", frames));
        var manifest = new Rebirth.Values.ModRepositoryData();
        string path = $"{Folder}/{Manifest}";
        try
        {
            manifest.Deserialize(await Text(FileOf(repository, commit.Sha, path), frames));
        }
        catch (Rebirth.Json.JsonReadException wrong)
        {
            throw new InvalidDataException($"{repository}'s {path} cannot be read: {wrong.Message}", wrong);
        }

        var offered = new List<RepositoryMod>();
        foreach ((string id, Rebirth.Values.RepositoryModData mod) in manifest.Mods)
        {
            (NuGetVersion Version, VersionRange Game)[] made = [.. mod.Versions.Select(version => Read(repository, id, version.Key, version.Value)).Where(version => version.Game.Takes(running))];
            if (made.Length == 0)
                continue;
            (NuGetVersion version, VersionRange game) = made.MaxBy(each => each.Version);
            try
            {
                offered.Add(new RepositoryMod(commit.Commit.Tree.Sha, commit.Sha, Described(id, mod, version.Text, game.Text, repository)));
            }
            catch (InvalidDataException wrong)
            {
                throw new InvalidDataException($"{repository}'s {path} gives a wrong mod \"{id}\": {wrong.Message}", wrong);
            }
        }

        return (repository, offered);
    }

    /// <summary>
    /// The manifest of version <paramref name="version"/> of the mod <paramref name="id"/>, made for the game versions
    /// <paramref name="games"/>, as <paramref name="repository"/>'s version manifest describes it in <paramref name="mod"/>,
    /// checked: what is written as the installed mod's <c>mod.json</c>.
    /// </summary>
    /// <exception cref="InvalidDataException">It is not a mod's manifest: a wrong id, name, version or option.</exception>
    public static Rebirth.Values.ModManifestData Described(string id, Rebirth.Values.RepositoryModData mod, string version, string games, string repository)
    {
        ArgumentNullException.ThrowIfNull(mod);
        var described = new Rebirth.Values.ModManifestData
        {
            Id = id,
            Name = mod.Name,
            Version = version,
            Author = mod.Author,
            Description = mod.Description,
            GameVersions = games,
            Source = repository,
            Options = mod.Options,
            Tags = mod.Tags,
            Previews = mod.Previews,
        };
        return InstalledMods.ManifestOf(described.Serialize());
    }

    /// <summary>
    /// Installs <paramref name="mod"/> into <paramref name="mods"/>: every file of its version's folder, downloaded at the
    /// commit it was found at and checked against the git hash GitHub gives of it, with its manifest as the repository's
    /// gives it. Nothing is changed where it cannot be installed. <paramref name="progress"/> is told how much of it is
    /// done, from none to all (#4926): the bytes of its files downloaded of all of them, all once they are written.
    /// </summary>
    /// <exception cref="IOException">GitHub could not be asked, or did not answer.</exception>
    /// <exception cref="InvalidDataException">The version's folder is not there, GitHub gave it cut short, it holds a manifest of its own, a submodule or a file Git LFS keeps elsewhere, or a file is not the one GitHub hashed.</exception>
    public static async Task<InstalledMod> Install(InstalledMods mods, RepositoryMod mod, SceneTree frames, IProgress<double> progress)
    {
        ArgumentNullException.ThrowIfNull(mods);
        ArgumentNullException.ThrowIfNull(mod);
        ArgumentNullException.ThrowIfNull(progress);
        string repository = mod.Repository;
        (string within, Rebirth.Values.GitHubTreeData folder) = await VersionFolder(mod, frames);
        if (folder.Tree.FirstOrDefault(entry => entry.Type == "commit") is { } submodule)
            throw new InvalidDataException($"{repository}'s {within}/{submodule.Path} is a submodule, which a mod cannot hold.");
        if (folder.Tree.Any(entry => entry.Path == InstalledMods.ManifestFile))
            throw new InvalidDataException($"{repository}'s {within} holds a {InstalledMods.ManifestFile}; a repository's mod is described by its {Folder}/{Manifest}.");
        Rebirth.Values.GitHubTreeEntryData[] blobs = [.. folder.Tree.Where(entry => entry.Type == "blob")];
        long total = blobs.Sum(file => file.Size ?? throw new InvalidDataException($"GitHub gave {repository}'s {within}/{file.Path} no size."));
        long downloaded = 0;
        progress.Report(0);
        var files = new List<(string Path, byte[] Bytes)>();
        foreach (Rebirth.Values.GitHubTreeEntryData file in blobs)
        {
            string path = $"{within}/{file.Path}";
            byte[] bytes = await GitHub.Get(FileOf(repository, mod.Commit, path), frames, length =>
            {
                downloaded += length;
                progress.Report(total == 0 ? 0 : Math.Min(1, (double)downloaded / total));
            });
            Check(bytes, path, file.Sha);
            files.Add((file.Path, bytes));
        }

        string manifest = mod.Manifest.Serialize();
        InstalledMod installed = await Task.Run(() => mods.Install(staging =>
        {
            foreach ((string path, byte[] bytes) in files)
                File.WriteAllBytes(InstalledMods.PlaceIn(staging, path), bytes);
            File.WriteAllText(InstalledMods.PlaceIn(staging, InstalledMods.ManifestFile), manifest);
        }));
        progress.Report(1);
        return installed;
    }

    /// <summary>
    /// The preview pictures of <paramref name="mod"/>, in the order its manifest gives them, downloaded from its version's
    /// folder at the commit it was found at, each checked against the git hash GitHub gives of it and as a preview
    /// (<see cref="InstalledMods.PreviewSizeOf"/>).
    /// </summary>
    /// <exception cref="IOException">GitHub could not be asked, or did not answer.</exception>
    /// <exception cref="InvalidDataException">A preview is not in the version's folder, is not the file GitHub hashed, or is not a preview.</exception>
    public static async Task<IReadOnlyList<byte[]>> Previews(RepositoryMod mod, SceneTree frames)
    {
        ArgumentNullException.ThrowIfNull(mod);
        IReadOnlyList<string> previews = mod.Manifest.Previews ?? [];
        if (previews.Count == 0)
            return [];
        (string within, Rebirth.Values.GitHubTreeData folder) = await VersionFolder(mod, frames);
        var pictures = new List<byte[]>();
        foreach (string preview in previews)
        {
            Rebirth.Values.GitHubTreeEntryData file = folder.Tree.FirstOrDefault(entry => entry.Path == preview && entry.Type == "blob")
                ?? throw new InvalidDataException($"{mod.Repository}'s {within} has no {preview}, which its {Folder}/{Manifest} names as a preview.");
            string path = $"{within}/{preview}";
            byte[] bytes = await GitHub.Get(FileOf(mod.Repository, mod.Commit, path), frames);
            Check(bytes, path, file.Sha);
            InstalledMods.PreviewSizeOf(bytes, preview);
            pictures.Add(bytes);
        }

        return pictures;
    }

    /// <summary>The folder of <paramref name="mod"/>'s version in its repository, by its path there, with everything beneath it.</summary>
    /// <exception cref="IOException">GitHub could not be asked, or did not answer.</exception>
    /// <exception cref="InvalidDataException">The folder is not there, or GitHub gave it cut short.</exception>
    private static async Task<(string Within, Rebirth.Values.GitHubTreeData Folder)> VersionFolder(RepositoryMod mod, SceneTree frames)
    {
        string repository = mod.Repository;
        string within = $"{Folder}/{mod.Id}/{mod.Manifest.Version}";
        string sha = mod.Tree;
        foreach (string step in within.Split('/'))
        {
            sha = (await Tree(repository, sha, whole: false, frames)).Tree.FirstOrDefault(entry => entry.Path == step && entry.Type == "tree")?.Sha
                ?? throw new InvalidDataException($"{repository} has no folder {within}, which its {Folder}/{Manifest} names.");
        }

        Rebirth.Values.GitHubTreeData folder = await Tree(repository, sha, whole: true, frames);
        if (folder.Truncated)
            throw new InvalidDataException($"GitHub gave {repository}'s {within} cut short.");
        return (within, folder);
    }

    /// <summary>
    /// Updates <paramref name="mod"/> from the repository its manifest names: installs the version offered there to a game
    /// of version <paramref name="running"/> where it is newer than the one installed, and gives null where it is not.
    /// <paramref name="progress"/> is told how much of the install is done (<see cref="Install"/>).
    /// </summary>
    /// <exception cref="IOException">GitHub could not be asked, or did not answer.</exception>
    /// <exception cref="InvalidDataException">The repository offers no version of it for this game, or it cannot be installed.</exception>
    /// <exception cref="FormatException">The version installed is not a version.</exception>
    /// <exception cref="InvalidOperationException">The mod names no repository.</exception>
    public static async Task<InstalledMod?> Update(InstalledMods mods, InstalledMod mod, NuGetVersion? running, SceneTree frames, IProgress<double> progress)
    {
        ArgumentNullException.ThrowIfNull(mod);
        string repository = mod.Manifest.Source ?? throw new InvalidOperationException($"The mod \"{mod.Id}\" names no repository to update from.");
        RepositoryMod newest = (await List(repository, running, frames)).Mods.FirstOrDefault(each => each.Id == mod.Id)
            ?? throw new InvalidDataException($"{repository} offers no version of \"{mod.Id}\" for this game.");
        return newest.IsNewerThan(mod) ? await Install(mods, newest, frames, progress) : null;
    }

    /// <summary>Checks that <paramref name="bytes"/>, the file at <paramref name="path"/>, are the file whose git hash is <paramref name="sha"/>.</summary>
    /// <exception cref="InvalidDataException">They are not, or they are the pointer Git LFS leaves in a file's place.</exception>
    public static void Check(byte[] bytes, string path, string sha)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.AsSpan().StartsWith(LfsPointer))
            throw new InvalidDataException($"{path} is kept by Git LFS, which a mod's files cannot be.");
        byte[] blob = [.. System.Text.Encoding.ASCII.GetBytes($"blob {bytes.Length}\0"), .. bytes];
        // Godot's SHA-1, not .NET's: on Android .NET's crypto loads OpenSSL, which the phone lacks, and aborts the game.
        using var sha1 = new HashingContext();
        sha1.Start(HashingContext.HashType.Sha1);
        sha1.Update(blob);
        string got = Convert.ToHexStringLower(sha1.Finish());
        if (!string.Equals(got, sha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{path} downloaded is not the file GitHub hashed: {got}, not {sha}.");
    }

    /// <summary>A version a repository's manifest gives of the mod <paramref name="id"/>, and the game versions it is made for.</summary>
    /// <exception cref="InvalidDataException">Either is not written as NuGet writes it.</exception>
    private static (NuGetVersion Version, VersionRange Game) Read(string repository, string id, string version, string range)
    {
        try
        {
            return (NuGetVersion.Parse(version), VersionRange.Parse(range));
        }
        catch (FormatException wrong)
        {
            throw new InvalidDataException($"{repository}'s {Folder}/{Manifest} gives \"{id}\" a wrong version: {wrong.Message}", wrong);
        }
    }

    /// <summary>The tree <paramref name="sha"/> of <paramref name="repository"/>; <paramref name="whole"/>, with everything beneath it.</summary>
    private static async Task<Rebirth.Values.GitHubTreeData> Tree(string repository, string sha, bool whole, SceneTree frames)
    {
        var tree = new Rebirth.Values.GitHubTreeData();
        tree.Deserialize(await Text($"{GitHub.Api}/repos/{repository}/git/trees/{sha}{(whole ? "?recursive=1" : "")}", frames));
        return tree;
    }

    /// <summary>Where the file <paramref name="path"/> of <paramref name="repository"/> is served as it was at <paramref name="commit"/>.</summary>
    private static string FileOf(string repository, string commit, string path) =>
        $"{Files}/{repository}/{commit}/{string.Join('/', path.Split('/').Select(Uri.EscapeDataString))}";

    private static async Task<string> Text(string url, SceneTree frames) => System.Text.Encoding.UTF8.GetString(await GitHub.Get(url, frames));
}

/// <summary>A mod a GitHub repository offers (<see cref="ModRepository"/>), at the version offered.</summary>
/// <param name="Tree">The git hash of the repository's files at the commit it was found at.</param>
/// <param name="Commit">That commit, whose files are downloaded.</param>
/// <param name="Manifest">Its manifest, as installing it writes it: its source the repository.</param>
public sealed record RepositoryMod(string Tree, string Commit, Rebirth.Values.ModManifestData Manifest)
{
    /// <summary>Its id.</summary>
    public string Id => Manifest.Id;

    /// <summary>The repository that offers it, as GitHub writes its name.</summary>
    public string Repository => Manifest.Source ?? throw new InvalidOperationException($"The repository's mod \"{Id}\" names no repository.");

    /// <summary>Whether this version is newer than <paramref name="installed"/>'s.</summary>
    /// <exception cref="FormatException">The version installed is not a version.</exception>
    public bool IsNewerThan(InstalledMod installed)
    {
        ArgumentNullException.ThrowIfNull(installed);
        return NuGetVersion.Parse(Manifest.Version).IsAfter(NuGetVersion.Parse(installed.Manifest.Version));
    }
}
