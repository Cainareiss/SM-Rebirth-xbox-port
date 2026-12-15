using Engine.Content;
using Engine.Core;
using Engine.Shared;

namespace Engine.Tests.Core;

/// <summary>
/// Checks of RecompLauncher's setup step (#4672): what it makes, keeps and prints for the launcher, from a stand-in
/// maker that writes one file.
/// </summary>
public sealed class AssetsPreparationChecks
{
    [Check]
    public void AFileGivenIsKeptAndMadeFromWithTheLaunchersProgressLines()
    {
        using var place = new Place();
        string rom = place.File("rom.bin", [1, 2, 3]);

        (int code, string[] lines) = place.Run("--prepare", $"--source={rom}");

        Expect.Equal(0, code);
        Expect.True(File.Exists(Path.Combine(place.Assets.Folder, "made.txt")));
        Expect.Equal("v1", File.ReadAllText(place.Assets.MadeFile));
        Expect.True(place.Assets.Keeps([1, 2, 3]));
        Expect.Equal("progress 0.000 Reading: 0 of 2", lines[0]);
        Expect.Equal("progress 0.500 Reading: 1 of 2", lines[1]);
        Expect.Equal("progress 1 The game's assets are made.", lines[^1]);
    }

    [Check]
    public void AssetsOfThisVersionMadeFromTheSameFileAreAlreadyBuilt()
    {
        using var place = new Place();
        string rom = place.File("rom.bin", [1, 2, 3]);
        place.Run("--prepare", $"--source={rom}");

        (int code, string[] lines) = place.Run("--prepare", $"--source={rom}");

        Expect.Equal(0, code);
        Expect.Equal(1, place.Maker.Makings);
        Expect.Equal("progress 1 Already built", lines.Single());
    }

    /// <summary>
    /// The mods installed in the game's folder beside the assets are not the assets': making the assets again, as an update does, leaves
    /// them installed and whole (#4860).
    /// </summary>
    [Check]
    public void ModsInstalledSurviveTheAssetsBeingMadeAgain()
    {
        using var place = new Place();
        string folder = Path.Combine(place.Root, InstalledMods.Folder);
        var mods = new InstalledMods(folder, _ => true);
        using (var bytes = new MemoryStream())
        {
            using (var zip = new System.IO.Compression.ZipArchive(bytes, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            {
                using (var manifest = new StreamWriter(zip.CreateEntry(InstalledMods.ManifestFile).Open()))
                    manifest.Write("{\"id\": \"pack\", \"name\": \"Pack\", \"version\": \"1\", \"author\": \"\", \"game_versions\": \"\"}");
                using (var track = zip.CreateEntry("music/hum.pcm").Open())
                    track.Write("MSU1"u8);
            }

            using var packed = new System.IO.Compression.ZipArchive(bytes, System.IO.Compression.ZipArchiveMode.Read);
            mods.Install(folder => InstalledMods.Unpack(packed, folder));
        }

        place.Run("--prepare", $"--source={place.File("rom.bin", [1, 2, 3])}");
        (int code, _) = place.Run("--prepare", $"--source={place.File("other.bin", [4, 5])}");

        Expect.Equal(0, code);
        Expect.Equal(2, place.Maker.Makings);
        var again = new InstalledMods(folder, _ => true);
        Expect.Equal("pack", again.All.Single().Id);
        Expect.Equal("MSU1", File.ReadAllText(Path.Combine(again.Find("pack").Folder, "music", "hum.pcm")));
    }

    [Check]
    public void AnotherFileIsMadeFromAgain()
    {
        using var place = new Place();
        place.Run("--prepare", $"--source={place.File("rom.bin", [1, 2, 3])}");

        (int code, _) = place.Run("--prepare", $"--source={place.File("other.bin", [4, 5])}");

        Expect.Equal(0, code);
        Expect.Equal(2, place.Maker.Makings);
        Expect.True(place.Assets.Keeps([4, 5]));
    }

    [Check]
    public void WithNoFileGivenTheKeptOneIsMadeFromWhenTheAssetsAreAnotherVersions()
    {
        using var place = new Place();
        place.Run("--prepare", $"--source={place.File("rom.bin", [1, 2, 3])}");
        File.WriteAllText(place.Assets.MadeFile, "v0");

        (int code, string[] lines) = place.Run("--prepare");

        Expect.Equal(0, code);
        Expect.Equal(2, place.Maker.Makings);
        Expect.Equal("v1", File.ReadAllText(place.Assets.MadeFile));
        Expect.Equal("progress 1 The game's assets are made.", lines[^1]);
    }

    [Check]
    public void WithNoFileGivenAndNoneKeptTheLauncherIsAskedForOne()
    {
        using var place = new Place();

        (int code, string[] lines) = place.Run("--prepare");

        Expect.Equal(1, code);
        Expect.Equal("wrong-input game No file was given to make the game's assets from, and none is kept.", lines.Single());
    }

    [Check]
    public void AFileTheMakerCannotMakeFromIsTheLaunchersWrongInputAndIsNotKept()
    {
        using var place = new Place();
        place.Maker.Wrong = "This file is not the supported ROM.";

        (int code, string[] lines) = place.Run("--prepare", $"--source={place.File("rom.bin", [1, 2, 3])}");

        Expect.Equal(1, code);
        Expect.Equal("wrong-input game This file is not the supported ROM.", lines[^1]);
        Expect.False(place.Assets.HasSource);
        Expect.False(File.Exists(place.Assets.MadeFile));
    }

    [Check]
    public void AnyOtherFailureIsWrittenInFullAndItsReasonPrintedLast()
    {
        using var place = new Place();
        place.Maker.Failure = "The disk is full.";

        (int code, string[] lines) = place.Run("--prepare", $"--source={place.File("rom.bin", [1, 2, 3])}");

        Expect.Equal(1, code);
        Expect.Equal("The game's assets could not be made: The disk is full.", lines[^1]);
        Expect.True(place.Errors.Contains("System.IO.IOException: The disk is full.", StringComparison.Ordinal));
        Expect.True(place.Assets.HasSource);
        Expect.False(File.Exists(place.Assets.MadeFile));
    }

    /// <summary>A zip holding the file, as ROMs are often handed round, is kept and made from as the file in it.</summary>
    [Check]
    public void AZipIsKeptAndMadeFromAsTheFileInIt()
    {
        using var place = new Place();
        string zip = place.File("rom.zip", Zip(("readme.txt", [9, 9]), ("folder/rom.bin", [1, 2, 3])));

        (int code, _) = place.Run("--prepare", $"--source={zip}");

        Expect.Equal(0, code);
        Expect.True(place.Assets.Keeps([1, 2, 3]));
        Expect.True(File.ReadAllBytes(Path.Combine(place.Assets.Folder, "made.txt")).AsSpan().SequenceEqual(new byte[] { 1, 2, 3 }));
    }

    [Check]
    public void AZipOfTheFileAlreadyMadeFromIsAlreadyBuilt()
    {
        using var place = new Place();
        place.Run("--prepare", $"--source={place.File("rom.bin", [1, 2, 3])}");

        (int code, string[] lines) = place.Run("--prepare", $"--source={place.File("rom.zip", Zip(("rom.bin", [1, 2, 3])))}");

        Expect.Equal(0, code);
        Expect.Equal(1, place.Maker.Makings);
        Expect.Equal("progress 1 Already built", lines.Single());
    }

    /// <summary>A zip holding only one file, whatever its name, is made from as that file.</summary>
    [Check]
    public void AZipHoldingOnlyOneFileIsMadeFromAsThatFile()
    {
        using var place = new Place();

        (int code, _) = place.Run("--prepare", $"--source={place.File("rom.zip", Zip(("rom.dat", [7, 8])))}");

        Expect.Equal(0, code);
        Expect.True(place.Assets.Keeps([7, 8]));
    }

    /// <summary>A zip holding no file the maker's filters name, among others, is refused as holding none, and nothing is kept.</summary>
    [Check]
    public void AZipHoldingNoFileToMakeFromIsTheLaunchersWrongInput()
    {
        using var place = new Place();

        (int code, string[] lines) = place.Run("--prepare", $"--source={place.File("two.zip", Zip(("a.txt", [1]), ("b.txt", [2])))}");

        Expect.Equal(1, code);
        Expect.Equal("wrong-input game The chosen ZIP holds no file to make the assets from.", lines.Single());
        Expect.False(place.Assets.HasSource);
        Expect.Equal(0, place.Maker.Makings);
    }

    /// <summary>A zip whose one file to make from is empty holds none.</summary>
    [Check]
    public void AZipWhoseFileIsEmptyHoldsNone()
    {
        using var place = new Place();

        (int code, string[] lines) = place.Run("--prepare", $"--source={place.File("empty.zip", Zip(("rom.bin", [])))}");

        Expect.Equal(1, code);
        Expect.Equal("wrong-input game The chosen ZIP holds no file to make the assets from.", lines.Single());
        Expect.False(place.Assets.HasSource);
    }

    /// <summary>A zip holding more than one file the maker's filters name is refused, naming them.</summary>
    [Check]
    public void AZipHoldingMoreThanOneFileToMakeFromIsTheLaunchersWrongInput()
    {
        using var place = new Place();

        (int code, string[] lines) = place.Run("--prepare", $"--source={place.File("two.zip", Zip(("a.bin", [1]), ("dir/b.bin", [2])))}");

        Expect.Equal(1, code);
        Expect.Equal("wrong-input game The chosen ZIP holds more than one: a.bin, dir/b.bin.", lines.Single());
        Expect.False(place.Assets.HasSource);
    }

    /// <summary>A file that begins as a zip does but is not one is refused as a zip that cannot be read.</summary>
    [Check]
    public void ABrokenZipIsTheLaunchersWrongInput()
    {
        using var place = new Place();

        (int code, string[] lines) = place.Run("--prepare", $"--source={place.File("broken.zip", [.. "PK\u0003\u0004"u8, 1, 2, 3, 4, 5, 6, 7, 8])}");

        Expect.Equal(1, code);
        Expect.True(lines.Single().StartsWith("wrong-input game The chosen ZIP could not be read: ", StringComparison.Ordinal));
        Expect.False(place.Assets.HasSource);
    }

    /// <summary>A zip whose file unpacks to more than any file to make from is refused without unpacking it.</summary>
    [Check]
    public void AZipWhoseFileIsTooLargeIsTheLaunchersWrongInput()
    {
        using var place = new Place();

        (int code, string[] lines) = place.Run("--prepare", $"--source={place.File("large.zip", Zip(("rom.bin", new byte[(64 << 20) + 1])))}");

        Expect.Equal(1, code);
        Expect.Equal("wrong-input game rom.bin is too large.", lines.Single());
        Expect.False(place.Assets.HasSource);
    }

    /// <summary>A zip of <paramref name="files"/>, each its name and what it holds.</summary>
    private static byte[] Zip(params (string Name, byte[] Bytes)[] files)
    {
        using var bytes = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(bytes, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] held) in files)
            {
                using Stream entry = zip.CreateEntry(name).Open();
                entry.Write(held);
            }
        }

        return bytes.ToArray();
    }

    [Check]
    public void OnlyTheGamesOwnFlagAsksForTheStep()
    {
        Expect.True(AssetsPreparation.IsAsked(["--prepare", "--source=x"]));
        Expect.False(AssetsPreparation.IsAsked(["--source=x"]));
        Expect.False(AssetsPreparation.IsAsked([]));
    }

    /// <summary>A folder of assets made by a <see cref="StandInMaker"/>, and the step run on it.</summary>
    private sealed class Place : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "engine-checks", Guid.NewGuid().ToString("N"));

        /// <summary>The folder the assets, and what lies beside them, are in.</summary>
        public string Root => _root;

        public Place()
        {
            Directory.CreateDirectory(_root);
            Assets = new InstalledAssets(Maker, Path.Combine(_root, "assets"));
        }

        public StandInMaker Maker { get; } = new();

        public InstalledAssets Assets { get; }

        /// <summary>What the last run wrote to the error stream.</summary>
        public string Errors { get; private set; } = "";

        public string File(string name, byte[] bytes)
        {
            string path = Path.Combine(_root, name);
            System.IO.File.WriteAllBytes(path, bytes);
            return path;
        }

        public (int Code, string[] Lines) Run(params string[] arguments)
        {
            using var output = new StringWriter();
            using var errors = new StringWriter();
            int code = AssetsPreparation.Run(Assets, Maker.Words(new SettingValues(new Dictionary<string, string>())), arguments, output, errors);
            Errors = errors.ToString();
            return (code, output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }

    /// <summary>Makes one file, reporting two steps of reading, or fails as it is told to.</summary>
    private sealed class StandInMaker : AssetsMaker
    {
        public override IReadOnlyList<string> Filters => ["*.bin"];

        public override string Version => "v1";

        /// <summary>How many times it has made the assets.</summary>
        public int Makings { get; private set; }

        /// <summary>When set, the file it is given is not one it makes from, for this reason.</summary>
        public string? Wrong { get; set; }

        /// <summary>When set, the making fails for this reason.</summary>
        public string? Failure { get; set; }

        /// <summary>The setup's words in English, whatever the settings.</summary>
        public override GameText Words(SettingValues settings) => GameText.Read("the stand-in maker's words", new Rebirth.Json.JsonReader(
            """
            {
              "assets_no_file_at": "There is no file at {path}.",
              "assets_empty_file": "The file at {path} is empty.",
              "assets_zip_unreadable": "The chosen ZIP could not be read: {error}",
              "assets_zip_holds_none": "The chosen ZIP holds no file to make the assets from.",
              "assets_zip_holds_many": "The chosen ZIP holds more than one: {files}.",
              "assets_zip_too_large": "{file} is too large.",
              "assets_nothing_kept": "No file was given to make the game's assets from, and none is kept.",
              "assets_made": "The game's assets are made.",
              "assets_failed_because": "The game's assets could not be made: {reason}"
            }
            """));

        public override void Make(string source, string folder, GameText words, IProgress<MakingProgress> steps)
        {
            if (Wrong is not null)
                throw new WrongSourceException(Wrong);
            if (Failure is not null)
                throw new IOException(Failure);
            steps.Report(new MakingProgress("Reading", 0, "0 of 2"));
            steps.Report(new MakingProgress("Reading", 0.001f, "0 of 2"));
            steps.Report(new MakingProgress("Reading", 0.5f, "1 of 2"));
            // As the game's maker does, the folder is made anew whole.
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "made.txt"), File.ReadAllBytes(source));
            Makings++;
        }
    }
}
