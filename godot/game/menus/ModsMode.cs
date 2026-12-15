using System.IO.Compression;
using System.Threading.Tasks;
using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Ui;
using Game.Filters;
using Game.MusicPacks;
using Game.Settings;
using Game.Sprites;
using Godot;

namespace Game.Menus;

/// <summary>
/// The page of mods (#4860), MODS on the title's own menu, a mod manager in the look of the Godot game's own menus
/// (<see cref="OptionsMenuLook"/>): INSTALLED, BROWSE, SEARCH, REPOSITORIES, IMPORT and BACK. It reads what the
/// repositories offer as it opens, beside it, and on INSTALLED, BROWSE and SEARCH marks a mod installed of which a newer
/// version is offered with an up arrow before its name (#4904).
/// <list type="bullet">
/// <item>INSTALLED lists the mods installed (<see cref="InstalledMods"/>) in the player's order, each switched ON or OFF.
/// A mod chosen shows its rows: to switch it, to switch each of its options (#4859), named as the mod names
/// them, what each does said beneath while the cursor is on it, to move it in the order, update it from the repository
/// it came from, and uninstall it.</item>
/// <item>BROWSE lists every mod the repositories offer the running game (<see cref="ModRepository"/>): the project's own,
/// always, and those the player added. A mod chosen shows its rows: INSTALL, UPDATE where a newer version than the one
/// installed is offered, and UNINSTALL.</item>
/// <item>SEARCH finds among them the mods whose name, maker, id, description or a tag holds what is typed (SEARCH FOR), and
/// those with one tag (TAG), listing none until either is given.</item>
/// <item>REPOSITORIES lists the repositories, and adds and removes the player's.</item>
/// <item>A mod's page, installed or offered, has its rows alone. DETAILS shows its details on a page of their own, a page
/// at a time (MORE): its version and maker, the game versions it is made for, its repository, that it changes play, its
/// tags and what it does. PREVIEWS shows its preview pictures one at a time over the whole screen, as they are or enlarged a whole number
/// of times, the next on a press, a tap or a swipe, a mod offered's downloaded as they are asked for.</item>
/// <item>IMPORT opens the system's file chooser for a mod's archive (a zip) made for the running game, a RetroArch shader
/// pack's zip as it is downloaded (#4884) or a single shader file (#4885), each made into a mod of its own
/// (<see cref="ShaderImport"/>), or a SpriteSomething sprite sheet (a PNG), which is made into a sprite set and
/// installed as a mod of its own.</item>
/// </list>
/// Beneath the rows, a line or two say what the row the cursor is on is, what is under way, and what came of it; a failure
/// says why and leaves what was installed as it was. Whatever changes the mods lays them again over the assets at once
/// (<see cref="ShownSettings.Apply"/>). Nothing is downloaded but as the player asks: a repository is read as BROWSE opens.
/// Cancel, or BACK, goes back a page; from the first, to the title at its rest. The pointer marks the row it moves onto and
/// chooses the one it presses (#4627), and a tap flashes what it takes (#4838).
/// </summary>
public partial class ModsMode : GameMode
{
    /// <summary>Where the values stand across, where the rows end, and where the lines beneath them stand and how far apart.</summary>
    private const int ValueX = 200, RowsBottom = 184, LinesY = 192, LineStep = 10;

    /// <summary>Where the bar of a download's progress stands, beneath the line that says the work runs, and how tall it is.</summary>
    private const int MeasureX = 48, MeasureY = LinesY + LineStep + 2, MeasureHeight = 6;

    /// <summary>
    /// Where the values stand across on the pages whose values are only ON or OFF, the mods installed and a mod's own
    /// rows, so that their names have the room of the rest; and how many characters of a name fit before it.
    /// </summary>
    private const int SwitchValueX = OptionsMenuLook.ScreenWidth - 4 * OptionsMenuLook.CellWidth,
        SwitchNameLetters = (SwitchValueX - OptionsMenuLook.NameX) / OptionsMenuLook.CellWidth - 1;

    /// <summary>Where a mod's details stand, how many lines of them, and where the rows under them begin.</summary>
    private const int DetailsX = 8, DetailsY = MenuRows.PageFirstRowY, DetailLines = 6, DetailRowsY = DetailsY + DetailLines * LineStep + 4;

    /// <summary>Where the rows under a mod's description begin, two of them, and how many lines of it a page holds above them.</summary>
    private const int DetailsRowsY = RowsBottom - 2 * MenuRows.RowStep, DetailsPageLines = (DetailsRowsY - 4 - DetailsY) / LineStep;

    /// <summary>
    /// How many characters fit: of the small lettering across the screen, and of its details; of a row's name with no
    /// value; and of a heading.
    /// </summary>
    private const int LineLetters = OptionsMenuLook.ScreenWidth / OptionsMenuLook.CellWidth, DetailLetters = LineLetters - 2 * DetailsX / OptionsMenuLook.CellWidth,
        WideLetters = (OptionsMenuLook.ScreenWidth - OptionsMenuLook.NameX) / OptionsMenuLook.CellWidth - 1,
        HeadingLetters = LineLetters - 4;

    /// <summary>The pages.</summary>
    private enum Page
    {
        Top,
        Installed,
        InstalledMod,
        Browse,
        Search,
        Offered,
        Repositories,
        Repository,
        Details,
        Preview,
    }

    /// <summary>What a row does.</summary>
    private enum Act
    {
        Installed,
        Browse,
        OpenSearch,
        Import,
        Back,
        OpenInstalled,
        Switch,
        SwitchOption,
        MoveUp,
        MoveDown,
        Update,
        Uninstall,
        Search,
        Repositories,
        OpenOffered,
        Install,
        OpenRepository,
        AddRepository,
        RemoveRepository,
        Tag,
        Details,
        More,
        Previews,
    }

    /// <summary>A row: what it does, and what it names: a mod installed, an option of the mod shown, a mod offered, or a repository.</summary>
    private readonly record struct Row(Act Act, string? Key = null);

    private OptionsMenuData? _data;
    private ScreenLayer? _layer;
    private CinematicSprite? _cursor;
    private MenuRows? _rows;
    private Control? _heading;
    private ScreenFade? _fade;
    private Func<GameMode>? _afterFade;
    private readonly TapTake _tapTake = new();
    private readonly List<Label> _lines = [];
    private readonly List<Label> _details = [];

    /// <summary>The page shown, what it is of (a mod installed's id, a mod offered's key, a repository), its rows, and the one the cursor is on.</summary>
    private Page _page;
    private string? _key;
    private Row[] _shown = [];
    private int _row;

    /// <summary>The version of the game running; null for a developer's build, which every mod is made for.</summary>
    private NuGetVersion? _running;

    /// <summary>The mods the repositories offer, once read; null until they are, and again when the repositories change.</summary>
    private IReadOnlyList<RepositoryMod>? _offered;

    /// <summary>
    /// The reading of the mods the repositories offer, begun as the page opens and again as the repositories change, run
    /// beside the page: INSTALLED marks the mods with a newer version as it ends, and BROWSE and SEARCH wait on it. Null
    /// while none is under way.
    /// </summary>
    private Task<IReadOnlyList<RepositoryMod>>? _reading;

    /// <summary>Why the last reading failed, said on BROWSE and SEARCH; null where it did not.</summary>
    private string? _readFailed;

    /// <summary>What BROWSE is narrowed to; empty for every mod.</summary>
    private string _search = "";

    /// <summary>What was last done, said beneath the rows until the cursor moves; null for what the cursor's row is.</summary>
    private string? _said;

    /// <summary>The work under way (an install, a download), whose end gives what the page does with what came of it; null while none is.</summary>
    private Task<Action>? _work;

    /// <summary>
    /// How far a download and install has come, beneath what is said while it runs (#4926), as the assets' setup shows
    /// its making (<see cref="StatusScreen"/>); hidden while no such work is under way.
    /// </summary>
    private readonly ProgressBar _measure = new()
    {
        Name = "Measure",
        MinValue = 0,
        MaxValue = 1,
        Step = 0,
        ShowPercentage = false,
        Visible = false,
        Position = new Vector2(MeasureX, MeasureY),
        Size = new Vector2(OptionsMenuLook.ScreenWidth - 2 * MeasureX, MeasureHeight),
    };

    /// <summary>Where words are typed, while a repository or a search is asked for.</summary>
    private LineEdit? _entry;

    /// <summary>The tag SEARCH finds the mods with; null for none.</summary>
    private string? _tag;

    /// <summary>The list a mod offered was opened from: BROWSE or SEARCH.</summary>
    private Page _listFrom = Page.Browse;

    /// <summary>The page of the mod a page of its description or its previews was opened from: a mod installed's, or a mod offered's.</summary>
    private Page _from;

    /// <summary>The first line of a mod's details its DETAILS page shows.</summary>
    private int _detailsAt;

    /// <summary>The preview pictures shown, and the one shown now; empty while none are.</summary>
    private IReadOnlyList<byte[]> _previews = [];
    private int _previewAt;

    /// <summary>The preview picture shown; null while none is.</summary>
    private TextureRect? _picture;

    /// <summary>The preview pictures of the mods offered, by their keys, once downloaded.</summary>
    private readonly Dictionary<string, IReadOnlyList<byte[]>> _offeredPreviews = [];

    private InstalledMods Mods => Session.Mods;

    /// <inheritdoc/>
    protected override void Enter()
    {
        _running = NuGetVersion.Running();
        OptionsMenuData data = _data = new OptionsMenuData();
        Session.Content.ReadData(OptionsMenuLook.DataFile, data.Deserialize);
        (ScreenLayer layer, CinematicSprite cursor, _) = OptionsMenuLook.Lay(this, Session, data, depth: 10);
        (_layer, _cursor) = (layer, cursor);
        layer.AddChild(_measure);
        Open(Page.Top, null, 0);
        Read();
        _fade = new ScreenFade { Name = "Fade", Layer = 20, Levels = data.FadeLevels };
        AddChild(_fade);
        _fade.FadeIn(_fade.Levels);
    }

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        (_cursor ?? throw NotShown()).Step();
        ScreenFade fade = _fade ?? throw NotShown();
        if (!fade.IsDone)
        {
            fade.Step();
            if (!fade.IsDone || _afterFade is not { } then)
                return this;
            _afterFade = null;
            return then();
        }

        // The mods offered, read beside the page, are taken as the reading ends.
        if (_reading is { IsCompleted: true } reading)
            ReadingEnded(reading);

        // While work is under way, or words are typed, the page waits for it.
        if (_work is { } work)
        {
            if (work.IsCompleted)
                Finish(work);
            return this;
        }

        if (_entry is not null)
            return this;
        if (input.AsksBack)
            return GoBack();
        if (_page == Page.Preview)
            return StepPreview(input);

        (int? pointed, bool taken) = input.Pointer.Asks((_rows ?? throw NotShown()).RowAt(input.Pointer));
        if (pointed is { } row && row != _row)
        {
            MoveTo(row);
            if (!taken)
                return this;
        }

        taken = _tapTake.Taken(taken, input.Pointer.Tapped, () => (_rows ?? throw NotShown()).Flash(_row));
        int move = input.WasAsked(GameAction.MenuUp) ? _shown.Length - 1 : input.WasAsked(GameAction.MenuDown) ? 1 : 0;
        if (move != 0 && !taken)
        {
            MoveTo((_row + move) % _shown.Length);
            return this;
        }

        if (!taken && !input.WasPressed(GameAction.Confirm) && !input.WasPressed(GameAction.Pause))
            return this;
        Sound(menu => menu.SelectSound);
        Take(_shown[_row]);
        return this;
    }

    /// <summary>Does what <paramref name="row"/> does.</summary>
    private void Take(Row row)
    {
        switch (row.Act)
        {
            case Act.Installed:
                Open(Page.Installed, null, 0);
                return;
            case Act.Browse:
            case Act.OpenSearch:
                // A reading that failed is begun again.
                if (_offered is null && _reading is null)
                    Read();
                Open(row.Act == Act.Browse ? Page.Browse : Page.Search, null, 0);
                return;
            case Act.Import:
                ChooseFile();
                return;
            case Act.Back:
                GoBack();
                return;
            case Act.OpenInstalled:
                Open(Page.InstalledMod, row.Key, 0);
                return;
            case Act.Switch:
                InstalledMod shown = Mods.Find(KeyShown());
                Mods.Switch(shown.Id, !shown.On);
                Changed(null);
                return;
            case Act.SwitchOption:
                Mods.SwitchOption(KeyShown(), Key(row), !OptionOf(row).On);
                Changed(null);
                return;
            case Act.MoveUp:
            case Act.MoveDown:
                Mods.Move(KeyShown(), row.Act == Act.MoveUp ? -1 : 1);
                Changed(null);
                return;
            case Act.Update when _page == Page.InstalledMod:
                InstalledMod updated = Mods.Find(KeyShown());
                BeginMeasured(progress => Then(ModRepository.Update(Mods, updated, _running, GetTree(), progress),
                    mod => Changed(mod is null ? Session.Text.Get("mods_up_to_date") : Installed(mod))));
                return;
            case Act.Update:
            case Act.Install:
                RepositoryMod installing = OfferedShown();
                BeginMeasured(progress => Then(ModRepository.Install(Mods, installing, GetTree(), progress), mod => Changed(Installed(mod))));
                return;
            case Act.Uninstall:
                string id = _page == Page.InstalledMod ? KeyShown() : OfferedShown().Id;
                string name = NameOf(Mods.Find(id).Manifest);
                Mods.Uninstall(id);
                if (_page == Page.InstalledMod)
                    _page = Page.Installed;
                Changed(Session.Text.Get("mods_uninstalled", ("name", name)));
                return;
            case Act.Search:
                Ask("Search", Session.Text.Get("mods_search_prompt"), _search, typed =>
                {
                    _search = typed.Trim();
                    Open(Page.Search, null, 0);
                });
                return;
            case Act.Repositories:
                Open(Page.Repositories, null, 0);
                return;
            case Act.OpenOffered:
                _listFrom = _page;
                Open(Page.Offered, row.Key, 0);
                return;
            case Act.OpenRepository:
                Open(Page.Repository, row.Key, 0);
                return;
            case Act.AddRepository:
                Ask("Repository", Session.Text.Get("mods_repository"), "", typed => Begin(AddRepository(RepositoryOf(typed))));
                return;
            case Act.Tag:
                IReadOnlyList<string> tags = TagsOffered();
                int next = _tag is null ? 0 : tags.ToList().FindIndex(tag => string.Equals(tag, _tag, StringComparison.OrdinalIgnoreCase)) + 1;
                _tag = next < tags.Count ? tags[next] : null;
                Open(Page.Search, null, _row);
                return;
            case Act.Details:
                (_from, _detailsAt) = (_page, 0);
                Open(Page.Details, _key, 0);
                return;
            case Act.More:
                _detailsAt += DetailsPageLines;
                Open(Page.Details, _key, 0);
                return;
            case Act.Previews when _page == Page.InstalledMod:
                InstalledMod previewed = Mods.Find(KeyShown());
                OpenPreviews([.. (previewed.Manifest.Previews ?? []).Select(preview => File.ReadAllBytes(Path.Combine(previewed.Folder, preview)))]);
                return;
            case Act.Previews:
                RepositoryMod offered = OfferedShown();
                if (_offeredPreviews.TryGetValue(KeyOf(offered), out IReadOnlyList<byte[]>? downloaded))
                    OpenPreviews(downloaded);
                else
                    Begin(Then(ModRepository.Previews(offered, GetTree()), pictures =>
                    {
                        _offeredPreviews[KeyOf(offered)] = pictures;
                        OpenPreviews(pictures);
                    }));
                return;
            case Act.RemoveRepository:
                string removed = KeyShown();
                Mods.RemoveSource(removed);
                Read();
                _page = Page.Repositories;
                Changed(Session.Text.Get("mods_removed", ("repository", removed.ToUpperInvariant())));
                return;
        }
    }

    /// <summary>Goes back a page, the cursor on what it came from; from the first page, to the title at its rest.</summary>
    private ModsMode GoBack()
    {
        Sound(menu => menu.SelectSound);
        string? from = _key;
        Row[] Rows(Page page) => RowsOf(page, null);
        int At(Page page, Func<Row, bool> came) => Math.Max(0, Array.FindIndex(Rows(page), row => came(row)));
        switch (_page)
        {
            case Page.Top:
                ScreenFade fade = _fade ?? throw NotShown();
                fade.FadeOut(fade.Levels);
                _afterFade = static () => new TitleMode(TitleMode.Beginning.FromMods);
                return this;
            case Page.Installed:
                Open(Page.Top, null, At(Page.Top, row => row.Act == Act.Installed));
                return this;
            case Page.InstalledMod:
                Open(Page.Installed, null, At(Page.Installed, row => row.Key == from));
                return this;
            case Page.Browse:
                Open(Page.Top, null, At(Page.Top, row => row.Act == Act.Browse));
                return this;
            case Page.Search:
                Open(Page.Top, null, At(Page.Top, row => row.Act == Act.OpenSearch));
                return this;
            case Page.Offered:
                Open(_listFrom, null, At(_listFrom, row => row.Key == from));
                return this;
            case Page.Repositories:
                Open(Page.Top, null, At(Page.Top, row => row.Act == Act.Repositories));
                return this;
            case Page.Details:
            case Page.Preview:
                Act came = _page == Page.Details ? Act.Details : Act.Previews;
                Open(_from, _key, Math.Max(0, Array.FindIndex(RowsOf(_from, _key), row => row.Act == came)));
                return this;
            default:
                Open(Page.Repositories, null, At(Page.Repositories, row => row.Key == from));
                return this;
        }
    }

    /// <summary>Shows <paramref name="page"/>, of <paramref name="key"/>, the cursor on <paramref name="row"/>; what was said goes.</summary>
    private void Open(Page page, string? key, int row)
    {
        (_page, _key, _said) = (page, key, null);
        ShowRows(row);
    }

    /// <summary>Lays the mods again over the assets, as they now are, and shows the page again, saying <paramref name="said"/>.</summary>
    private void Changed(string? said)
    {
        ShownSettings.Apply(Session);
        _said = said;
        ShowRows(_row);
    }

    /// <summary>Begins reading the mods the repositories offer, beside the page, in place of those read before.</summary>
    private void Read()
    {
        (_offered, _readFailed) = (null, null);
        _reading = Offered();
    }

    /// <summary>Reads the mods every repository offers: the project's, then the player's, in the order they were added.</summary>
    private async Task<IReadOnlyList<RepositoryMod>> Offered()
    {
        var offered = new List<RepositoryMod>();
        foreach (string repository in Repositories())
            offered.AddRange((await ModRepository.List(repository, _running, GetTree())).Mods);
        return offered;
    }

    /// <summary>
    /// Takes the mods offered the reading that ended read, and shows them where the page lists mods; a failure is written
    /// to the log in full, and said on BROWSE and SEARCH.
    /// </summary>
    private void ReadingEnded(Task<IReadOnlyList<RepositoryMod>> reading)
    {
        _reading = null;
        if (reading.Exception is { } failed)
        {
            Exception why = failed.InnerException ?? failed;
            GD.PushError($"The mods the repositories offer could not be read: {why}");
            _readFailed = Session.Text.Get("mods_failed", ("why", why.Message.ToUpperInvariant()));
        }
        else
        {
            _offered = reading.Result;
        }

        if (_page is Page.Installed or Page.Browse or Page.Search && _work is null && _entry is null)
            ShowRows(_row);
    }

    /// <summary>Reads <paramref name="repository"/>, and adds it, as GitHub writes its name, to the places mods are found in.</summary>
    private async Task<Action> AddRepository(string repository)
    {
        (string found, _) = await ModRepository.List(repository, _running, GetTree());
        return () =>
        {
            if (!Repositories().Contains(found, StringComparer.OrdinalIgnoreCase))
                Mods.AddSource(found);
            Read();
            Changed(Session.Text.Get("mods_added", ("repository", found.ToUpperInvariant())));
        };
    }

    /// <summary>The repositories mods are found in: the project's, always, then the player's.</summary>
    private IEnumerable<string> Repositories() => [GitHub.Project, .. Mods.Sources];

    /// <summary>Work that ends by doing <paramref name="then"/> with what <paramref name="work"/> gives.</summary>
    private static async Task<Action> Then<T>(Task<T> work, Action<T> then)
    {
        T done = await work;
        return () => then(done);
    }

    /// <summary>Opens the system's file chooser for a mod's archive, a music pack, a shader or a sprite sheet to install.</summary>
    private void ChooseFile()
    {
        Error shown = DisplayServer.FileDialogShow(Session.Text.Get("mods_choose"), "", "", false, DisplayServer.FileDialogMode.OpenFile,
            ["*.zip", "*.png", "*.slang", "*.glsl", "*.pcm"], Callable.From<bool, string[], int>(FileChosen));
        if (shown != Error.Ok)
            Say(Session.Text.Get("menu_chooser_failed", ("error", $"{shown}")));
    }

    /// <summary>
    /// Installs the file the player chose, apart from play: an archive with a manifest as it is, where it is made for the
    /// running game; one without, as the music pack or the shader pack it holds; one track of a music pack, with the rest of
    /// its folder; a single shader with its preset; a sprite sheet as the sprite set it makes.
    /// </summary>
    private void FileChosen(bool chose, string[] files, int filter)
    {
        if (!chose || files.Length == 0)
            return;

        string address = files[0], file = NameOfChosen(address), name = Path.GetFileNameWithoutExtension(file);
        Stream chosen;
        try
        {
            chosen = ChosenFile.Open(address);
        }
        catch (IOException unreadable)
        {
            Say(Session.Text.Get("mods_file_unreadable", ("error", unreadable.Message)));
            return;
        }

        NuGetVersion? running = _running;
        Begin(Then(Task.Run(() =>
        {
            using (chosen)
                return Mods.Install(folder => MakeOf(chosen, address, file, name, running, folder));
        }), mod => Changed(Installed(mod))));
    }

    /// <summary>Makes the mod of what <paramref name="chosen"/> holds, the file <paramref name="file"/> at <paramref name="address"/>, in <paramref name="folder"/>.</summary>
    /// <exception cref="InvalidDataException">It holds nothing a mod is made of, or is not made for the running game.</exception>
    private static void MakeOf(Stream chosen, string address, string file, string name, NuGetVersion? running, string folder)
    {
        byte[] Whole()
        {
            using var bytes = new MemoryStream();
            chosen.CopyTo(bytes);
            return bytes.ToArray();
        }

        if (ShaderImport.IsShader(file))
        {
            ShaderImport.MakeOfShader(Whole(), file, folder);
            return;
        }

        if (file.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            SamusSpriteImport.MakeMod(Whole(), name, ContentLibrary.ForProject(), folder);
            return;
        }

        if (MusicPackImport.IsTrack(file))
        {
            // Android gives the game the file chosen alone, not the folder it lies in.
            if (!File.Exists(address))
                throw new InvalidDataException("This system gives the game one file alone, not the rest of its folder: choose the music pack's zip.");
            MusicPackImport.MakeOfFolder(Path.GetDirectoryName(Path.GetFullPath(address))!, folder);
            return;
        }

        using var archive = new ZipArchive(chosen, ZipArchiveMode.Read);
        if (InstalledMods.HoldsManifest(archive))
        {
            InstalledMods.Unpack(archive, folder);
            MadeFor(InstalledMods.ManifestOf(File.ReadAllText(Path.Combine(folder, InstalledMods.ManifestFile))), running);
        }
        else if (MusicPackImport.IsPack(archive))
        {
            MusicPackImport.MakeOfArchive(archive, name, folder);
        }
        else
        {
            ShaderImport.MakeOfPack(archive, name, folder);
        }
    }

    /// <summary>
    /// Checks that the mod <paramref name="manifest"/> describes gives its version as NuGet writes one, and is made for a
    /// game of version <paramref name="running"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">Its version is not a version, its game versions are not a range, or they do not take that version in.</exception>
    private static void MadeFor(Rebirth.Values.ModManifestData manifest, NuGetVersion? running)
    {
        VersionRange range;
        try
        {
            NuGetVersion.Parse(manifest.Version);
            range = VersionRange.Parse(manifest.GameVersions);
        }
        catch (FormatException wrong)
        {
            throw new InvalidDataException($"The mod's {InstalledMods.ManifestFile} is wrong: {wrong.Message}", wrong);
        }

        if (!range.Takes(running))
            throw new InvalidDataException($"{manifest.Name} is made for game versions {range}, not {running}.");
    }

    /// <summary>
    /// The name of the file the chooser named <paramref name="file"/>: a path, or an address whose last part may hide its
    /// folders behind escapes, as Android's does.
    /// </summary>
    private static string NameOfChosen(string file) =>
        Path.GetFileName(Uri.UnescapeDataString(file[(file.LastIndexOfAny(['/', '\\']) + 1)..]));

    /// <summary>
    /// Asks for words, saying <paramref name="prompt"/>, beneath the rows, <paramref name="typed"/> already there; entered,
    /// they go to <paramref name="entered"/>, and cancel puts the asking away.
    /// </summary>
    private void Ask(string name, string prompt, string typed, Action<string> entered)
    {
        ScreenLayer layer = _layer ?? throw NotShown();
        Say(prompt);
        LineEdit entry = _entry = OptionsMenuLook.Entry(name, OptionsMenuLook.NameX / 2, LinesY + LineStep, OptionsMenuLook.ScreenWidth - OptionsMenuLook.NameX);
        entry.Text = typed.ToUpperInvariant();
        entry.CaretColumn = entry.Text.Length;
        entry.TextSubmitted += words =>
        {
            PutEntryAway();
            _said = null;
            entered(words);
        };
        entry.GuiInput += pressed =>
        {
            if (pressed.IsActionPressed("ui_cancel"))
            {
                PutEntryAway();
                Say(null);
            }
        };
        layer.AddChild(entry);
        entry.GrabFocus();
    }

    private void PutEntryAway()
    {
        _entry?.QueueFree();
        _entry = null;
    }

    /// <summary>The repository <paramref name="typed"/> names: <c>owner/repository</c>, or GitHub's address of one.</summary>
    private static string RepositoryOf(string typed)
    {
        string repository = typed.Trim();
        foreach (string start in (string[])["https://github.com/", "http://github.com/", "github.com/"])
        {
            if (repository.StartsWith(start, StringComparison.OrdinalIgnoreCase))
                repository = repository[start.Length..];
        }

        return repository.TrimEnd('/');
    }

    /// <summary>What is said of a mod installed.</summary>
    private string Installed(InstalledMod mod) => Session.Text.Get("mods_installed", ("name", NameOf(mod.Manifest)), ("version", mod.Manifest.Version.ToUpperInvariant()));

    /// <summary>Begins <paramref name="work"/>, saying so until it ends.</summary>
    private void Begin(Task<Action> work)
    {
        _work = work;
        Say(Session.Text.Get("mods_working"));
    }

    /// <summary>
    /// Begins the work <paramref name="measured"/> makes, saying so until it ends, with the bar beneath that shows how far
    /// it has come as it tells the progress it is given (#4926).
    /// </summary>
    private void BeginMeasured(Func<IProgress<double>, Task<Action>> measured)
    {
        _measure.Value = 0;
        _measure.Visible = true;
        Begin(measured(new Progress<double>(done => _measure.Value = done)));
    }

    /// <summary>Does with what came of the work that ended what it asks; a failure is said and written to the log in full.</summary>
    private void Finish(Task<Action> work)
    {
        _work = null;
        _measure.Visible = false;
        if (work.Exception is { } failed)
        {
            Exception why = failed.InnerException ?? failed;
            GD.PushError($"The mods could not be worked on: {why}");
            Changed(Session.Text.Get("mods_failed", ("why", why.Message.ToUpperInvariant())));
            return;
        }

        work.Result();
    }

    /// <summary>What the page shown is of.</summary>
    private string KeyShown() => _key ?? throw new InvalidOperationException($"The page {_page} is of nothing.");

    /// <summary>The mod offered whose details are shown.</summary>
    private RepositoryMod OfferedShown() => OfferedOf(KeyShown());

    /// <summary>The mod offered that <paramref name="key"/> names.</summary>
    private RepositoryMod OfferedOf(string key) =>
        (_offered ?? throw new InvalidOperationException("No mods offered have been read.")).FirstOrDefault(mod => KeyOf(mod) == key)
        ?? throw new KeyNotFoundException($"No mod offered is {key}.");

    /// <summary>What names a mod offered: its repository and its id, as one repository's mod is not another's.</summary>
    private static string KeyOf(RepositoryMod mod) => $"{mod.Repository}|{mod.Id}";

    /// <summary>The mod installed under <paramref name="id"/>; none where none is.</summary>
    private InstalledMod? InstalledAs(string id) => Mods.All.FirstOrDefault(mod => mod.Id == id);

    /// <summary>The rows of <paramref name="page"/>, of <paramref name="key"/>.</summary>
    private Row[] RowsOf(Page page, string? key) => page switch
    {
        Page.Top => [new(Act.Installed), new(Act.Browse), new(Act.OpenSearch), new(Act.Repositories), new(Act.Import), new(Act.Back)],
        Page.Installed => [.. Mods.All.Select(mod => new Row(Act.OpenInstalled, mod.Id)), new(Act.Back)],
        Page.InstalledMod => key is { } id && Mods.Find(id) is var mod
            ? [new(Act.Switch), .. mod.Options.Select(option => new Row(Act.SwitchOption, option.Id)), .. AboutRows(mod.Manifest), new(Act.MoveUp), new(Act.MoveDown), .. mod.Manifest.Source is null ? Array.Empty<Row>() : [new(Act.Update)], new(Act.Uninstall), new(Act.Back)]
            : throw new InvalidOperationException("A mod's page is of no mod."),
        Page.Browse => [.. (_offered ?? []).Select(mod => new Row(Act.OpenOffered, KeyOf(mod))), new(Act.Back)],
        Page.Search => [new(Act.Search), .. TagsOffered().Count > 0 ? [new Row(Act.Tag)] : Array.Empty<Row>(),
            .. Found().Select(mod => new Row(Act.OpenOffered, KeyOf(mod))), new(Act.Back)],
        Page.Details => [.. DetailsWords().Count > _detailsAt + DetailsPageLines ? [new Row(Act.More)] : Array.Empty<Row>(), new(Act.Back)],
        Page.Preview => [new(Act.Back)],
        Page.Offered => OfferedRows(OfferedOf(key ?? throw new InvalidOperationException("A mod's page is of no mod."))),
        Page.Repositories => [.. Repositories().Select(repository => new Row(Act.OpenRepository, repository)), new(Act.AddRepository), new(Act.Back)],
        _ => IsProject(key) ? [new(Act.Back)] : [new(Act.RemoveRepository), new(Act.Back)],
    };

    /// <summary>
    /// The rows of a mod offered: DETAILS, and PREVIEWS where it has them; INSTALL where none of its id is installed;
    /// else UPDATE where it is newer, and UNINSTALL.
    /// </summary>
    private Row[] OfferedRows(RepositoryMod offered) => InstalledAs(offered.Id) is { } installed
        ? [.. AboutRows(offered.Manifest), .. NewerThan(offered, installed) ? [new Row(Act.Update)] : Array.Empty<Row>(), new(Act.Uninstall), new(Act.Back)]
        : [.. AboutRows(offered.Manifest), new(Act.Install), new(Act.Back)];

    /// <summary>DETAILS, and PREVIEWS where the mod <paramref name="manifest"/> describes gives previews.</summary>
    private static Row[] AboutRows(Rebirth.Values.ModManifestData manifest) =>
        [new(Act.Details), .. manifest.Previews is { Count: > 0 } ? [new Row(Act.Previews)] : Array.Empty<Row>()];

    /// <summary>The tags of the mods offered, each once, in order.</summary>
    private IReadOnlyList<string> TagsOffered() => [.. (_offered ?? []).SelectMany(mod => mod.Manifest.Tags ?? [])
        .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Whether <paramref name="offered"/> is newer than <paramref name="installed"/>, the mod of its id: never where that
    /// one came from another repository, or from none.
    /// </summary>
    private static bool NewerThan(RepositoryMod offered, InstalledMod installed) =>
        string.Equals(installed.Manifest.Source, offered.Repository, StringComparison.OrdinalIgnoreCase) && offered.IsNewerThan(installed);

    /// <summary>A mod installed as INSTALLED lists it: marked where a newer version of it is offered, of the mods offered read so far.</summary>
    private string Listed(InstalledMod installed) =>
        Listed(NameOf(installed.Manifest), SwitchNameLetters, (_offered ?? []).Any(offered => offered.Id == installed.Id && NewerThan(offered, installed)));

    /// <summary>A mod offered as BROWSE and SEARCH list it: marked where it is a newer version of a mod installed.</summary>
    private string Listed(RepositoryMod offered) =>
        Listed(NameOf(offered.Manifest), WideLetters, InstalledAs(offered.Id) is { } installed && NewerThan(offered, installed));

    /// <summary>
    /// A mod's name <paramref name="name"/> as its row lists it, in <paramref name="letters"/> letters: marked with an up
    /// arrow where a newer version of it is offered (#4904), the name shortened to leave the mark its room.
    /// </summary>
    private string Listed(string name, int letters, bool updateOffered)
    {
        if (!updateOffered)
            return Shortened(name, letters);
        int mark = Session.Text.Get("mods_update_offered", ("name", "")).Length;
        return Session.Text.Get("mods_update_offered", ("name", Shortened(name, letters - mark)));
    }

    /// <summary>
    /// The mods offered that SEARCH finds: none until something is searched for or a tag chosen; then those with the tag,
    /// whose name, maker, id, description or a tag holds what was searched for.
    /// </summary>
    private IEnumerable<RepositoryMod> Found() => (_offered ?? []).Where(mod => (_search.Length > 0 || _tag is not null)
        && (_tag is null || (mod.Manifest.Tags ?? []).Contains(_tag, StringComparer.OrdinalIgnoreCase))
        && (_search.Length == 0 || new[] { mod.Manifest.Name, mod.Manifest.Author, mod.Id, mod.Manifest.Description }.Concat(mod.Manifest.Tags ?? [])
            .Any(words => words?.Contains(_search, StringComparison.OrdinalIgnoreCase) == true)));

    private static bool IsProject(string? repository) => string.Equals(repository, GitHub.Project, StringComparison.OrdinalIgnoreCase);

    /// <summary>The manifest of the mod whose details the page shows; none on a page of no mod.</summary>
    private Rebirth.Values.ModManifestData? ManifestShown() => (_page is Page.Details or Page.Preview ? _from : _page) switch
    {
        Page.InstalledMod => Mods.Find(KeyShown()).Manifest,
        Page.Offered => OfferedShown().Manifest,
        _ => null,
    };

    /// <summary>Lays the rows of the page shown, the cursor on <paramref name="row"/>, under their heading, with its details.</summary>
    private void ShowRows(int row)
    {
        ScreenLayer layer = _layer ?? throw NotShown();
        OptionsMenuData data = _data ?? throw NotShown();
        _shown = RowsOf(_page, _key);
        _picture?.QueueFree();
        _picture = null;
        (_cursor ?? throw NotShown()).Visible = _page != Page.Preview;
        if (_page == Page.Preview)
        {
            ShowPreview();
            return;
        }

        _heading?.QueueFree();
        _heading = OptionsMenuLook.Heading(Session, data, Fitted(HeadingOf(), HeadingLetters), 0, OptionsMenuLook.ScreenWidth);
        layer.AddChild(_heading);
        ShowDetails();
        bool detailed = _page == Page.Repository;
        _rows?.QueueFree();
        _rows = new MenuRows([.. _shown.Select(each => new MenuRows.Row(RowWords(each)))], OptionsMenuLook.NameX,
            new MenuRows.Column(_page is Page.Installed or Page.InstalledMod ? SwitchValueX : ValueX),
            firstRowY: _page == Page.Details ? DetailsRowsY : detailed ? DetailRowsY : MenuRows.PageFirstRowY, bottom: RowsBottom);
        layer.AddChild(_rows);
        for (int at = 0; at < _shown.Length; at++)
        {
            if (ValueOf(_shown[at]) is { } value)
                _rows.Show(at, value);
        }

        _row = Math.Clamp(row, 0, _shown.Length - 1);
        PlaceCursor();
    }

    /// <summary>The heading of the page shown.</summary>
    private string HeadingOf() => _page switch
    {
        Page.Top => Session.Text.Get("mods_heading"),
        Page.Installed => Session.Text.Get("mods_installed_list"),
        Page.Browse => Session.Text.Get("mods_browse"),
        Page.Search => Session.Text.Get("mods_search"),
        Page.Repositories => Session.Text.Get("mods_repositories"),
        Page.Repository => KeyShown().ToUpperInvariant(),
        _ => NameOf(ManifestShown() ?? throw new InvalidOperationException("A mod's page is of no mod.")),
    };

    /// <summary>
    /// Writes under the heading, on a mod's DETAILS, a page of its details (<see cref="DetailsWords"/>); on a repository's
    /// page, its name whole. A mod's own page has its rows alone.
    /// </summary>
    private void ShowDetails()
    {
        ScreenLayer layer = _layer ?? throw NotShown();
        foreach (Label line in _details)
            line.QueueFree();
        _details.Clear();
        var lines = new List<string>();
        if (_page == Page.Details)
        {
            lines.AddRange(DetailsWords().Skip(_detailsAt).Take(DetailsPageLines));
        }
        else if (_page == Page.Repository)
        {
            lines.AddRange(OptionsMenuLook.Wrapped(KeyShown().ToUpperInvariant(), DetailLetters));
            if (IsProject(_key))
                lines.Add(Session.Text.Get("mods_default"));
        }

        for (int at = 0; at < Math.Min(lines.Count, _page == Page.Details ? DetailsPageLines : DetailLines); at++)
        {
            Label line = OptionsMenuLook.Words($"Detail{at}", Fitted(lines[at], DetailLetters), OptionsMenuLook.Lettering.Small, DetailsX, DetailsY + at * LineStep);
            layer.AddChild(line);
            _details.Add(line);
        }
    }

    /// <summary>A mod installed's version and maker, and that it changes play, where it does.</summary>
    private string Described(InstalledMod mod) => mod.ChangesPlay ? $"{About(mod.Manifest)} {Session.Text.Get("mods_changes_play")}" : About(mod.Manifest);

    /// <summary>A mod's version, and its maker where it names one.</summary>
    private string About(Rebirth.Values.ModManifestData manifest)
    {
        string about = Session.Text.Get("mods_version", ("version", manifest.Version.ToUpperInvariant()));
        return manifest.Author is { Length: > 0 } author ? $"{about} {Session.Text.Get("mods_author", ("author", author.ToUpperInvariant()))}" : about;
    }

    /// <summary>The words a row is named by.</summary>
    private string RowWords(Row row) => row.Act switch
    {
        Act.Installed => Session.Text.Get("mods_installed_list"),
        Act.Browse => Session.Text.Get("mods_browse"),
        Act.OpenSearch => Session.Text.Get("mods_search"),
        Act.Import => Session.Text.Get("mods_import"),
        Act.Back => Session.Text.Get("menu_back"),
        Act.OpenInstalled => Listed(Mods.Find(Key(row))),
        Act.Switch => Session.Text.Get("mods_enabled"),
        Act.SwitchOption => Shortened(OptionOf(row).Name.ToUpperInvariant(), SwitchNameLetters),
        Act.MoveUp => Session.Text.Get("mods_move_up"),
        Act.MoveDown => Session.Text.Get("mods_move_down"),
        Act.Update => Session.Text.Get("mods_update"),
        Act.Uninstall => Session.Text.Get("mods_uninstall"),
        Act.Search => Session.Text.Get("mods_search"),
        Act.Repositories => Session.Text.Get("mods_repositories"),
        Act.OpenOffered => Listed(OfferedOf(Key(row))),
        Act.Install => Session.Text.Get("mods_install"),
        Act.Tag => Session.Text.Get("mods_tag"),
        Act.Details => Session.Text.Get("mods_details"),
        Act.More => Session.Text.Get("mods_more"),
        Act.Previews => Session.Text.Get("mods_previews"),
        Act.OpenRepository => Fitted(Key(row).ToUpperInvariant(), WideLetters),
        Act.AddRepository => Session.Text.Get("mods_add_repository"),
        _ => Session.Text.Get("mods_remove"),
    };

    /// <summary>
    /// What a row shows beside its name: whether a mod installed, or an option of it, is switched on; what was searched
    /// for, and the tag. A mod offered shows none, its name taking the row: that it is installed, or that a newer version
    /// is, is said beneath it (<see cref="ShowLines"/>).
    /// </summary>
    private string? ValueOf(Row row) => row.Act switch
    {
        Act.OpenInstalled => OnOff(Mods.Find(Key(row)).On),
        Act.Switch => OnOff(Mods.Find(KeyShown()).On),
        Act.SwitchOption => OnOff(OptionOf(row).On),
        Act.Tag => Fitted((_tag ?? Session.Text.Get("mods_all")).ToUpperInvariant(), (OptionsMenuLook.ScreenWidth - ValueX) / OptionsMenuLook.CellWidth),
        Act.Search => _search.Length == 0 ? null : Fitted(_search.ToUpperInvariant(), (OptionsMenuLook.ScreenWidth - ValueX) / OptionsMenuLook.CellWidth),
        _ => null,
    };

    private static string Key(Row row) => row.Key ?? throw new InvalidOperationException($"A row {row.Act} names nothing.");

    /// <summary>
    /// The details of the mod whose DETAILS are shown, in lines that fit: its version and maker, the game versions it is
    /// made for, the repository it is from, that it changes play (which TAS SYNC sets aside) where it is installed and
    /// does, its tags, and, after a line left empty, what it does.
    /// </summary>
    private IReadOnlyList<string> DetailsWords()
    {
        Rebirth.Values.ModManifestData manifest = ManifestShown() ?? throw new InvalidOperationException("A mod's details are of no mod.");
        var lines = new List<string> { About(manifest), Session.Text.Get("mods_game_versions", ("versions", manifest.GameVersions.ToUpperInvariant())) };
        if (manifest.Source is { } source)
            lines.AddRange(OptionsMenuLook.Wrapped(Session.Text.Get("mods_source", ("repository", source.ToUpperInvariant())), DetailLetters));
        if (_from == Page.InstalledMod && Mods.Find(KeyShown()).ChangesPlay)
            lines.Add(Session.Text.Get("mods_changes_play"));
        if (manifest.Tags is { Count: > 0 } tags)
            lines.AddRange(OptionsMenuLook.Wrapped(Session.Text.Get("mods_tags", ("tags", string.Join(", ", tags).ToUpperInvariant())), DetailLetters));
        if (manifest.Description is { Length: > 0 } description)
            lines.AddRange(["", .. OptionsMenuLook.Wrapped(description.ToUpperInvariant(), DetailLetters)]);
        return lines;
    }

    /// <summary>Shows <paramref name="pictures"/>, the previews of the mod shown, from the first.</summary>
    private void OpenPreviews(IReadOnlyList<byte[]> pictures)
    {
        (_from, _previews, _previewAt) = (_page, pictures, 0);
        Open(Page.Preview, _key, 0);
    }

    /// <summary>On the page of a mod's previews, shows the next on a press, a tap or a swipe, and the one before the other way.</summary>
    private ModsMode StepPreview(GameInput input)
    {
        int by = input.WasAsked(GameAction.MenuRight) || input.WasAsked(GameAction.MenuDown) || input.WasPressed(GameAction.Confirm)
            || input.Pointer.Tapped || input.Pointer.Swiped == Swipe.Left ? 1
            : input.WasAsked(GameAction.MenuLeft) || input.WasAsked(GameAction.MenuUp) || input.Pointer.Swiped == Swipe.Right ? -1 : 0;
        if (by == 0 || _previews.Count < 2)
            return this;
        Sound(menu => menu.MoveSound);
        _previewAt = (_previewAt + by + _previews.Count) % _previews.Count;
        ShowRows(0);
        return this;
    }

    /// <summary>
    /// Shows the preview picture reached over the whole screen, as it is or enlarged the most whole number of times that
    /// fits, and which of how many it is beneath it.
    /// </summary>
    private void ShowPreview()
    {
        ScreenLayer layer = _layer ?? throw NotShown();
        _heading?.QueueFree();
        _heading = null;
        _rows?.Hide();
        foreach (Label line in _details)
            line.QueueFree();
        _details.Clear();
        var image = new Image();
        Error read = image.LoadPngFromBuffer(_previews[_previewAt]);
        if (read != Error.Ok)
            throw new InvalidDataException($"The preview {_previewAt + 1} of {NameOf(ManifestShown() ?? throw new InvalidOperationException("A mod's page is of no mod."))} cannot be read: {read}.");
        int times = Math.Min(OptionsMenuLook.ScreenWidth / image.GetWidth(), OptionsMenuLook.ScreenHeight / image.GetHeight());
        Vector2I size = image.GetSize() * times;
        _picture = new TextureRect
        {
            Name = "Preview",
            Texture = ImageTexture.CreateFromImage(image),
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = size,
            Position = new Vector2((OptionsMenuLook.ScreenWidth - size.X) / 2, (OptionsMenuLook.ScreenHeight - size.Y) / 2),
        };
        layer.AddChild(_picture);
        _row = 0;
        _said = _previews.Count > 1 ? Session.Text.Get("mods_preview_count", ("at", $"{_previewAt + 1}"), ("count", $"{_previews.Count}")) : null;
        ShowLines();
    }

    /// <summary>The option of the mod shown that <paramref name="row"/> names.</summary>
    private InstalledOption OptionOf(Row row) => Mods.Find(KeyShown()).Options.FirstOrDefault(option => option.Id == Key(row))
        ?? throw new KeyNotFoundException($"The mod \"{KeyShown()}\" has no option \"{Key(row)}\".");

    private string OnOff(bool on) => Session.Text.Get(on ? "menu_on" : "menu_off");

    /// <summary>A mod's name as the page shows it, in capitals, as the lettering draws them.</summary>
    private static string NameOf(Rebirth.Values.ModManifestData manifest) => manifest.Name.ToUpperInvariant();

    /// <summary>As much of <paramref name="words"/> as <paramref name="letters"/> characters hold.</summary>
    private static string Fitted(string words, int letters) => words.Length <= letters ? words : words[..letters];

    /// <summary>
    /// A name in <paramref name="letters"/> characters: whole where it fits, else as many of its whole words as fit with
    /// "..." after them, so that no word is cut into another; a first word longer than the room is cut, with "...".
    /// </summary>
    private static string Shortened(string name, int letters)
    {
        if (name.Length <= letters)
            return name;
        const string Cut = "...";
        int room = letters - Cut.Length;
        int space = name.LastIndexOf(' ', Math.Min(room, name.Length - 1));
        return (space > 0 ? name[..space] : name[..room]).TrimEnd() + Cut;
    }

    /// <summary>Moves the cursor onto <paramref name="row"/>, with the sound of it moving; what was said goes.</summary>
    private void MoveTo(int row)
    {
        _row = row;
        _said = null;
        Sound(menu => menu.MoveSound);
        PlaceCursor();
    }

    private void PlaceCursor()
    {
        CinematicSprite cursor = _cursor ?? throw NotShown();
        cursor.Place = (_rows ?? throw NotShown()).Choose(_row);
        cursor.ShowPlace();
        ShowLines();
    }

    /// <summary>Says <paramref name="said"/> beneath the rows; null for what the cursor's row is.</summary>
    private void Say(string? said)
    {
        _said = said;
        ShowLines();
    }

    /// <summary>
    /// Writes beneath the rows what was last said, or else what the cursor's row is: of a mod listed, its version and
    /// maker; of an option, what it does; of a repository, its name whole, and that the project's is the default; on a list with nothing in it, that it
    /// has nothing.
    /// </summary>
    private void ShowLines()
    {
        ScreenLayer layer = _layer ?? throw NotShown();
        foreach (Label line in _lines)
            line.QueueFree();
        _lines.Clear();
        Row row = _shown[_row];
        string? words = _said ?? row.Act switch
        {
            Act.OpenInstalled => Described(Mods.Find(Key(row))),
            Act.SwitchOption => OptionOf(row).Description?.ToUpperInvariant(),
            Act.OpenOffered => OfferedOf(Key(row)) is var offered && InstalledAs(offered.Id) is { } installed
                ? $"{About(offered.Manifest)} {Session.Text.Get(NewerThan(offered, installed) ? "mods_update" : "mods_installed_list")}"
                : About(offered.Manifest),
            Act.OpenRepository => IsProject(row.Key) ? $"{Key(row).ToUpperInvariant()} {Session.Text.Get("mods_default")}" : Key(row).ToUpperInvariant(),
            _ when _page == Page.Installed && Mods.All.Count == 0 => Session.Text.Get("mods_none"),
            _ when _page is Page.Browse or Page.Search && _offered is null => _readFailed ?? Session.Text.Get("mods_working"),
            _ when _page == Page.Browse && _offered is { Count: 0 } => Session.Text.Get("mods_found_none"),
            _ when _page == Page.Search && _offered is not null && (_search.Length > 0 || _tag is not null) && !Found().Any() => Session.Text.Get("mods_found_none"),
            _ => null,
        };
        if (words is null)
            return;
        IReadOnlyList<string> lines = OptionsMenuLook.Wrapped(words, LineLetters);
        for (int at = 0; at < Math.Min(lines.Count, 2); at++)
        {
            string text = Fitted(lines[at], LineLetters);
            int x = (OptionsMenuLook.ScreenWidth - text.Length * OptionsMenuLook.CellWidth) / 2;
            Label line = OptionsMenuLook.Words($"Line{at}", text, OptionsMenuLook.Lettering.Small, x, LinesY + at * LineStep);
            layer.AddChild(line);
            _lines.Add(line);
        }
    }

    private void Sound(Func<OptionsMenuData, string> sound) => Session.Sounds.Request(sound(_data ?? throw NotShown()), channel: "menu");

    private static InvalidOperationException NotShown() => new("The page of mods has not been shown.");
}
