using System.IO.Compression;
using Engine.Content;
using Engine.Tests;
using Engine.Tests.Content;
using Game.MusicPacks;

namespace Game.Tests;

/// <summary>Checks of an MSU-1 music pack made into a mod as it is downloaded (#4873).</summary>
public sealed class MusicPackChecks
{
    /// <summary>
    /// A pack's zip, its tracks in a folder of it and others' versions of two in a folder deeper, is made into a mod whose
    /// tracks lie under the names of the pieces the MSU-1 hack plays them for, one played for two pieces under both; what is
    /// no track of the hack's is passed over.
    /// </summary>
    [Check]
    public void APacksNumberedTracksAreLaidUnderThePiecesTheyArePlayedFor()
    {
        using var store = new Store();
        using ZipArchive pack = Zip(
            ("Pack/supermetroid_msu1.msu", []), ("Pack/cover.jpg", [1]), ("Pack/supermetroid_msu1-1.pcm", Track(1)), ("Pack/supermetroid_msu1-10.pcm", Track(10)),
            ("Pack/supermetroid_msu1-021.pcm", Track(21)), ("Pack/supermetroid_msu1-101.pcm", Track(101)), ("Pack/alt/supermetroid_msu1-1.pcm", Track(99)));
        Expect.True(MusicPackImport.IsPack(pack));
        InstalledMod mod = store.Mods.Install(folder => MusicPackImport.MakeOfArchive(pack, "My Pack", folder));
        Expect.Equal("music-my-pack", mod.Id);
        Expect.Equal(
            "samus_fanfare.pcm=1 samus_theme.pcm=10 samus_theme_upper_crateria/samus_theme.pcm=10 torizo_awakening.pcm=21",
            string.Join(" ", Directory.GetFiles(Path.Combine(mod.Folder, "music"), "*", SearchOption.AllDirectories)
                .Select(file => $"{Path.GetRelativePath(Path.Combine(mod.Folder, "music"), file).Replace('\\', '/')}={Msu1Track.Read(File.ReadAllBytes(file)).Frames[0]}").Order(StringComparer.Ordinal)));
    }

    /// <summary>A pack unpacked in a folder is made into a mod named for the folder.</summary>
    [Check]
    public void APacksFolderIsMadeIntoAMod()
    {
        using var store = new Store();
        string tracks = Path.Combine(store.Root, "Metal Pack");
        Directory.CreateDirectory(tracks);
        File.WriteAllBytes(Path.Combine(tracks, "sm-30.pcm"), Track(30));
        File.WriteAllText(Path.Combine(tracks, "readme.txt"), "notes");
        InstalledMod mod = store.Mods.Install(folder => MusicPackImport.MakeOfFolder(tracks, folder));
        Expect.Equal("music-metal-pack", mod.Id);
        Expect.True(File.Exists(Path.Combine(mod.Folder, "music", "credits.pcm")));
    }

    /// <summary>A pack with two tracks of a number, with a file that is no track, or with none is refused, and no mod is left of it.</summary>
    [Check]
    public void APackThatIsWrongIsRefused()
    {
        using var store = new Store();
        foreach (ZipArchive wrong in new[] { Zip(("a-1.pcm", Track(1)), ("b-1.pcm", Track(2))), Zip(("a-1.pcm", [1, 2, 3, 4, 5])), Zip(("a-77.pcm", Track(1))) })
        {
            using (wrong)
                Expect.Throws<InvalidDataException>(() => store.Mods.Install(folder => MusicPackImport.MakeOfArchive(wrong, "wrong", folder)));
        }

        Expect.Equal(0, store.Mods.All.Count);
    }

    /// <summary>Every piece a pack replaces is one of the game's.</summary>
    [Check]
    public void EveryPieceAPackReplacesIsTheGames()
    {
        ContentLibrary game = ContentLibrary.ForProject();
        foreach (string piece in MusicPackImport.PiecesReplaced)
            Expect.True(game.Has($"music/{piece}.ogg"), piece);
    }

    /// <summary>A track of one frame, whose first byte is <paramref name="sample"/>.</summary>
    private static byte[] Track(byte sample) => [.. Msu1Track.Mark, 0, 0, 0, 0, sample, 0, 0, 0];

    private static ZipArchive Zip(params (string Path, byte[] Bytes)[] files)
    {
        var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string path, byte[] content) in files)
            {
                using Stream entry = zip.CreateEntry(path).Open();
                entry.Write(content);
            }
        }

        return new ZipArchive(bytes, ZipArchiveMode.Read);
    }

    /// <summary>A throwaway folder the mods are installed in.</summary>
    private sealed class Store : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "game-checks", "music-" + Guid.NewGuid().ToString("N"));

        public InstalledMods Mods { get; }

        public Store() => Mods = new InstalledMods(Path.Combine(Root, InstalledMods.Folder), _ => true);

        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
