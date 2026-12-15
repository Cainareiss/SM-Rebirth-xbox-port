using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using Engine.Content;
using Game.Data;

namespace Game.MusicPacks;

/// <summary>
/// An MSU-1 music pack as players download it, made into a mod of its own on the MODS page's IMPORT (#4873): tracks
/// (<see cref="Msu1Track"/>) whose files' names end in their numbers (<c>supermetroid_msu1-11.pcm</c>), as DarkShock's MSU-1
/// hack of the cartridge numbers them, which every pack for it follows. Each is laid in the mod's music folder under the
/// names of the pieces the hack plays it for (<see cref="Pieces"/>); a piece whose track the pack leaves out keeps the
/// game's own, as the cartridge's does. A pack is a zip, its tracks at its top or in any folder of it, or a folder, of
/// which the player chooses any one track. Files of no number of the hack's are passed over: the patch, the cover, the
/// other game's tracks of a pack for two.
/// </summary>
public static partial class MusicPackImport
{
    /// <summary>What the id of a pack's mod begins with.</summary>
    private const string Kind = "music";

    /// <summary>The folder of a mod its music lies in.</summary>
    private const string Folder = "music";

    /// <summary>
    /// The pieces each track is played for, by its number: the hack's own table of the cartridge's music sets and their
    /// songs (<c>MusicMapping</c> in its <c>supermetroid_msu1.asm</c>). Its notes have 20 and 21 the other way round; the
    /// table is what it plays. What the hack leaves to the cartridge (Zebes awake, the hall of statues, the station's and
    /// the planet's ends) has no track.
    /// </summary>
    private static readonly IReadOnlyDictionary<int, string[]> Pieces = new Dictionary<int, string[]>
    {
        [1] = [Music.SamusFanfare],
        [2] = [Music.ItemFanfare],
        [3] = [Music.Elevator],
        [4] = [Music.TitleOpening],
        [5] = [Music.TitleScreen],
        [6] = [Music.CrateriaArrival],
        [7] = [Music.BlueBrinstarArrival],
        [8] = [Music.LowerCrateria],
        [9] = [Music.TourianStatues],
        [10] = [Music.SamusTheme, $"samus_theme_upper_crateria/{Music.SamusTheme}"],
        [11] = [Music.GreenBrinstar],
        [12] = [Music.RedBrinstar],
        [13] = [Music.UpperNorfair],
        [14] = [Music.LowerNorfair],
        [15] = [Music.EastMaridia],
        [16] = [Music.WestMaridia],
        [17] = [Music.Tourian],
        [18] = [Music.MotherBrainBattle],
        [19] = [Music.RidleyAndDraygonBattle],
        [20] = [Music.Escape],
        [21] = [Music.TorizoAwakening],
        [22] = [Music.KraidAndPhantoonBattle],
        [23] = [Music.BossRoomTension, Music.BabyMetroidTheme],
        [24] = [Music.MiniBossBattle],
        [25] = [Music.CeresStation],
        [26] = [Music.WreckedShipPoweredDown],
        [27] = [Music.WreckedShipPoweredUp],
        [28] = [Music.Introduction],
        [29] = [Music.SamusDeath],
        [30] = [Music.Credits],
    };

    /// <summary>Every piece a pack may replace.</summary>
    public static IEnumerable<string> PiecesReplaced => Pieces.Values.SelectMany(pieces => pieces);

    /// <summary>The name of a track's file: its number at its end, alone or parted from what is before it.</summary>
    [GeneratedRegex(@"(?:^|[-_ ])0*([0-9]{1,3})\.pcm$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumberedName();

    /// <summary>The number of the hack's track the file <paramref name="path"/> is; null for any other file.</summary>
    private static int? NumberOf(string path) =>
        NumberedName().Match(path[(path.LastIndexOf('/') + 1)..]) is { Success: true } named
            && int.Parse(named.Groups[1].Value, CultureInfo.InvariantCulture) is var number && Pieces.ContainsKey(number) ? number : null;

    /// <summary>Whether the file at <paramref name="path"/> is a track, by its name.</summary>
    public static bool IsTrack(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.EndsWith(Msu1Track.Ending, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether <paramref name="archive"/> holds a pack's tracks.</summary>
    public static bool IsPack(ZipArchive archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        return archive.Entries.Any(entry => NumberOf(PathOf(entry)) is not null);
    }

    private static string PathOf(ZipArchiveEntry entry) => entry.FullName.Replace('\\', '/');

    /// <summary>Makes the pack in <paramref name="archive"/>, a zip named <paramref name="name"/>, into a mod in <paramref name="folder"/>.</summary>
    /// <exception cref="InvalidDataException">The pack has two files of a number, or one that is no track.</exception>
    public static void MakeOfArchive(ZipArchive archive, string name, string folder)
    {
        ArgumentNullException.ThrowIfNull(archive);
        Make([.. archive.Entries.Select(entry => (PathOf(entry), (Func<Stream>)entry.Open))], name, folder);
    }

    /// <summary>Makes the pack in the folder <paramref name="tracks"/>, whose files are its tracks, into a mod in <paramref name="folder"/>.</summary>
    /// <exception cref="InvalidDataException">The folder holds no track of the hack's numbers, two files of one, or one that is no track.</exception>
    public static void MakeOfFolder(string tracks, string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tracks);
        Make([.. Directory.GetFiles(tracks).Select(file => (Path.GetFileName(file), (Func<Stream>)(() => File.OpenRead(file))))],
            Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(tracks))), folder);
    }

    private static void Make(IReadOnlyList<(string Path, Func<Stream> Open)> files, string name, string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        // A pack may hold other versions of its tracks in folders of their own: the folder with the most of them is the
        // pack's, the one nearest its top of two with as many.
        var packs = files.Select(file => (file.Path, file.Open, Number: NumberOf(file.Path))).Where(file => file.Number is not null)
            .GroupBy(file => file.Path.Contains('/') ? file.Path[..file.Path.LastIndexOf('/')] : "", StringComparer.Ordinal)
            .OrderByDescending(pack => pack.Select(file => file.Number).Distinct().Count()).ThenBy(pack => pack.Key.Length == 0 ? 0 : pack.Key.Count(c => c == '/') + 1)
            .ThenBy(pack => pack.Key, StringComparer.Ordinal).ToList();
        if (packs.Count == 0)
            throw new InvalidDataException($"There is no MSU-1 track numbered 1 to {Pieces.Count} ({Msu1Track.Ending}) there.");
        foreach (var numbered in packs[0].GroupBy(file => file.Number!.Value))
        {
            if (numbered.Count() > 1)
                throw new InvalidDataException($"The music pack has more than one track {numbered.Key}: {string.Join(", ", numbered.Select(file => file.Path))}.");
            (string path, Func<Stream> open, int? _) = numbered.Single();
            foreach (string piece in Pieces[numbered.Key])
                Lay(path, open, InstalledMods.PlaceIn(folder, $"{Folder}/{piece}{Msu1Track.Ending}"));
        }

        File.WriteAllText(InstalledMods.PlaceIn(folder, InstalledMods.ManifestFile), InstalledMods.MadeManifest(Kind, name).Serialize());
    }

    /// <summary>Lays the track <paramref name="open"/> opens, the pack's file <paramref name="path"/>, at <paramref name="place"/>, once it is seen to be one.</summary>
    private static void Lay(string path, Func<Stream> open, string place)
    {
        using Stream track = open();
        byte[] start = new byte[Msu1Track.Mark.Length];
        if (track.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) < start.Length || !start.AsSpan().SequenceEqual(Msu1Track.Mark))
            throw new InvalidDataException($"{path} does not begin \"MSU1\", as an MSU-1 track does.");
        using FileStream laid = File.Create(place);
        laid.Write(start);
        track.CopyTo(laid);
    }
}
