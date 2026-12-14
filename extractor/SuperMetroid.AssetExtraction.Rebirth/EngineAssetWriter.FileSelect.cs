using SuperMetroid.Core.Spatial;
using SuperMetroid.AssetExtraction.Frontend.FileSelect.Artwork;
using SuperMetroid.Core.Assets;
using SuperMetroid.Core.Audio;
using SuperMetroid.Core.Frontend;
using SuperMetroid.Core.Frontend.Artwork;
using SuperMetroid.Core.Frontend.FileSelect;
using SuperMetroid.Core.Frontend.FileSelect.Artwork;
using SuperMetroid.Core.Frontend.Menus;
using SuperMetroid.Core.Progression;
using SuperMetroid.Core.Saves;

namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>
/// The choice of saved game, drawn with the old game's own pictures: its backdrop, a picture of each of its pages with
/// the words the game writes over it (#4829), the words, figures and tanks laid over a page for what each saved game
/// holds, the helmets beside them, the missile that points at a row, and the arrow of a copy.
/// </summary>
public sealed partial class EngineAssetWriter
{
    /// <summary>Writes the data file of the choice of saved game and the pictures it names.</summary>
    private void WriteFileSelect()
    {
        const string folder = "menus/file_select";
        ScreenContent screens = _cartridge.Maps.Game;
        FileSelectPresentation placed = screens.FileSelect;

        string Picture(string frame, string name) => _sheets.WriteSprite(_tree, SpriteSheetId.MenuPictures, frame, $"{folder}/{name}.png");

        // A question that names saved games is one sentence, with their letters as placeholders (#4834): the cartridge
        // lays its pieces and the letters on one row of cells.
        (string Placeholder, int X, int Y) Blank(string placeholder, FileSelectAnchor anchor)
        {
            var at = placed.DynamicAnchor(anchor);
            return (placeholder, at.X, at.Y);
        }

        (string Name, (string Placeholder, int X, int Y)[] Blanks)? Sentence(FileSelectPage page) => page switch
        {
            FileSelectPage.CopyDestination => ("file_select_copy_to_where", [Blank("source", FileSelectAnchor.CopyDestinationSource)]),
            FileSelectPage.CopyConfirm or FileSelectPage.CopyCompleted => ("file_select_copy_from_to",
                [Blank("source", FileSelectAnchor.CopyConfirmSource), Blank("destination", FileSelectAnchor.CopyConfirmDestination)]),
            FileSelectPage.ClearConfirm or FileSelectPage.ClearCompleted => ("file_select_clear_which", [Blank("source", FileSelectAnchor.ClearConfirmSource)]),
            _ => null,
        };

        var pages = new Dictionary<string, WordedPictureData>(StringComparer.Ordinal);
        foreach (FileSelectPage page in Enum.GetValues<FileSelectPage>())
        {
            pages[Named(page)] = MenuPage(FileSelectParts.PageFrame(page), $"{folder}/page_{Named(page)}.png", frame => Sentence(page) is { } sentence
                ? MenuWords(frame, "file_select", sentence.Name, sentence.Blanks)
                : MenuWords(frame, "file_select"));
        }

        // A field's words lie where the cartridge's patch of them lies from the field's place.
        PlacedWordsData FieldWords(string frame) => MenuWords(frame, "file_select") is [var words] ? words
            : throw new InvalidDataException($"The file select's picture {frame} does not spell one run of words.");

        // The headings are sprites, kept about their middles; the Godot game draws each from its corner.
        var borders = new Dictionary<string, PlacedPictureData>(StringComparer.Ordinal);
        foreach (FileSelectBorder border in Enum.GetValues<FileSelectBorder>())
        {
            string frame = FileSelectParts.BorderSpriteName(border);
            Offset16<ScreenPixels> anchor = placed.BorderPosition(border);
            (int _, int _, int originX, int originY) = _sheets.SpriteSize(SpriteSheetId.FileSelect, frame);
            borders[Named(border)] = new PlacedPictureData
            {
                Picture = _sheets.WriteSprite(_tree, SpriteSheetId.FileSelect, frame, $"{folder}/border_{Named(border)}.png"),
                X = anchor.X - originX,
                Y = anchor.Y - originY,
            };
        }

        FileSlotData Slot(FileSelectCursorPage page, SaveSlot slot)
        {
            FileSelectSlotFieldDocument field = placed.Slot(page, slot);
            var cursor = placed.CursorPosition(page, FileSelectItemRows.ForSaveSlot(slot));
            var written = new FileSlotData
            {
                Energy = Place(field.EnergyAnchor.X, field.EnergyAnchor.Y),
                Health = Place(field.HealthAnchor.X, field.HealthAnchor.Y),
                NoData = Place(field.NoDataAnchor.X, field.NoDataAnchor.Y),
                Time = Place(field.TimeValueAnchor.X, field.TimeValueAnchor.Y),
                Cursor = Place(cursor.X, cursor.Y),
            };
            if (page == FileSelectCursorPage.Main)
            {
                Offset16<ScreenPixels> helmet = placed.HelmetPosition(slot);
                written.Helmet = Place(helmet.X, helmet.Y);
            }

            return written;
        }

        var mainSlots = new List<FileSlotData>();
        var dataSlots = new List<FileSlotData>();
        var slotNames = new List<string>();
        foreach (SaveSlot slot in SaveSlots.All)
        {
            mainSlots.Add(Slot(FileSelectCursorPage.Main, slot));
            dataSlots.Add(Slot(FileSelectCursorPage.DataManagement, slot));
            slotNames.Add(FieldWords(FileSelectParts.LetterFrame(slot)).Words);
        }

        PlaceData Cursor(FileSelectCursorPage page, FileSelectItem item)
        {
            var at = placed.CursorPosition(page, item);
            return Place(at.X, at.Y);
        }

        var yes = placed.CursorPosition(YesNoChoice.Yes);
        var no = placed.CursorPosition(YesNoChoice.No);
        var places = new Dictionary<string, PlaceData>(StringComparer.Ordinal)
        {
            ["cursor_copy"] = Cursor(FileSelectCursorPage.Main, FileSelectItem.Copy),
            ["cursor_clear"] = Cursor(FileSelectCursorPage.Main, FileSelectItem.Clear),
            ["cursor_exit"] = Cursor(FileSelectCursorPage.Main, FileSelectItem.Exit),
            ["cursor_data_exit"] = Cursor(FileSelectCursorPage.DataManagement, FileSelectItem.Exit),
            ["cursor_yes"] = Place(yes.X, yes.Y),
            ["cursor_no"] = Place(no.X, no.Y),
        };

        // IMPORT (#4944), which the cartridge has not, stands on EXIT's row of the first page, half the screen across from
        // it, in EXIT's lettering, its cursor as far from EXIT's: EXIT lies at the screen's foot, with no row under it.
        const int ImportAcross = MenuScreenWidth / 2 - Cell;
        places["cursor_import"] = Place(places["cursor_exit"].X + ImportAcross, places["cursor_exit"].Y);
        foreach (FileSelectPage page in (FileSelectPage[])[FileSelectPage.MainWithData, FileSelectPage.MainEmpty])
        {
            List<PlacedWordsData> words = pages[Named(page)].Words;
            PlacedWordsData exit = words.Single(placed => placed.Words == "file_select_exit");
            words.Add(new PlacedWordsData
            {
                Words = Words("file_select_import", "IMPORT"), Lettering = exit.Lettering, X = exit.X + ImportAcross, Y = exit.Y, Centred = false,
            });
        }

        // The arrow of a copy from one saved game to another: which arrow, and where. A saved game is named by its
        // number, from one.
        var arrows = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (FileCopyRoute route in Enum.GetValues<FileCopyRoute>())
        {
            FileCopyArrowPlacement arrow = FileCopyRoutes.ArrowOf(route);
            string name = $"{(int)FileCopyRoutes.SourceOf(route) + 1}_{(int)FileCopyRoutes.DestinationOf(route) + 1}";
            arrows[name] = "arrow_" + Named(arrow.Shape);
            places["arrow_" + name] = Place(FileCopyArrowDefinitions.OriginX, arrow.Y);
        }

        var timelines = new Dictionary<string, TimelineData>(StringComparer.Ordinal);

        EngineSheetPictures cursorPictures = _sheets.CutSprites(_tree, SpriteSheetId.FileSelect, folder + "/cursor", MenuMissileFrames.Names);
        var cursorSteps = new List<TimelineStepData>();
        foreach (string frame in MenuMissileFrames.Names)
            cursorSteps.Add(new TimelineStepData { Picture = cursorPictures.Of(frame), Updates = placed.CursorFrameDuration });
        timelines["cursor"] = new TimelineData { Steps = cursorSteps, LoopsTo = 0, Offset = At(cursorPictures.OffsetX, cursorPictures.OffsetY) };

        // A helmet looks away until its saved game is chosen; then it turns to face out, and stays so.
        string[] helmetFrames = [.. FileSelectHelmetAnimation.Turn.Select(FileSelectParts.HelmetSpriteName)];
        EngineSheetPictures helmetPictures = _sheets.CutSprites(_tree, SpriteSheetId.FileSelect, folder + "/helmet", helmetFrames);
        // The cartridge starts the turn with its count at one ($81:A1C2), so the picture of the helmet looking away
        // lasts the one update and each after it the whole count.
        var turn = new List<TimelineStepData>();
        foreach (string frame in helmetFrames)
            turn.Add(new TimelineStepData { Picture = helmetPictures.Of(frame), Updates = turn.Count == 0 ? 1 : placed.HelmetFrameDuration });
        Point HelmetOffset() => At(helmetPictures.OffsetX, helmetPictures.OffsetY);
        // The turn stays on its last picture: the Godot screen counts the turn's length itself.
        timelines["helmet_turn"] = new TimelineData { Steps = turn, LoopsTo = helmetFrames.Length - 1, Offset = HelmetOffset() };
        timelines["helmet_away"] = new TimelineData
        {
            Steps = [new TimelineStepData
            {
                Picture = helmetPictures.Of(FileSelectParts.HelmetSpriteName(FileSelectHelmetFrame.TurnedAway)), Updates = 1,
            }],
            LoopsTo = 0,
            Offset = HelmetOffset(),
        };

        // The arrow's colours run along it: its first look holds a little longer than the rest, and then they go
        // round for as long as the question stands.
        foreach (FileCopyArrowShape shape in FileCopyArrowDefinitions.Shapes)
        {
            string frame = FileCopyArrowDefinitions.FrameName(shape);
            (int _, int _, int originX, int originY) = _sheets.SpriteSize(SpriteSheetId.FileSelect, frame);
            string Look(FileCopyArrowRotationStep step) => _sheets.WriteSprite(
                _tree, SpriteSheetId.FileSelect, frame, $"{folder}/arrow_{Named(shape)}_{step.Step}.png", FileCopyArrowShades.Rotation(step).Key);
            var steps = new List<TimelineStepData>
            {
                new() { Picture = Look(FileCopyArrowRotationStep.Unrotated), Updates = FileCopyArrowDefinitions.InitialGlowDelay },
            };
            FileCopyArrowRotationStep rotation = FileCopyArrowRotationStep.Unrotated;
            for (int turned = 0; turned < FileCopyArrowRotationStep.All.Count; turned++)
            {
                rotation = rotation.Next;
                steps.Add(new TimelineStepData { Picture = Look(rotation), Updates = FileCopyArrowDefinitions.GlowDelay });
            }

            timelines["arrow_" + Named(shape)] = new TimelineData { Steps = steps, LoopsTo = 1, Offset = At(-originX, -originY) };
        }

        string background = Picture(FileSelectParts.BackgroundFrame, "background");
        _tree.WriteData("menus/file_select.json", new FileSelectData
        {
            Backdrop = Colour(screens.Backdrops.Menus),
            Background = background,
            BackgroundStarsWidth = StarsBesidePlanet(background),
            Pages = pages,
            Borders = borders,
            Lettering = CellLettering(Frontend.Menus.MenuLettering.Letters.Small, 0),
            FieldWords = new(StringComparer.Ordinal)
            {
                ["energy"] = FieldWords(FileSelectParts.PatchFrame(FileSelectPatch.Energy)),
                ["no_data"] = FieldWords(FileSelectParts.PatchFrame(FileSelectPatch.NoData)),
                ["hard"] = FieldWords(FileSelectParts.HardWordFrame),
            },
            SlotNames = slotNames,
            TankFilled = Picture(FileSelectParts.TankFrame(true), "tank_filled"),
            TankEmpty = Picture(FileSelectParts.TankFrame(false), "tank_empty"),
            MainSlots = mainSlots,
            DataSlots = dataSlots,
            Places = places,
            Arrows = arrows,
            GlyphWidth = FileSelectFieldDefinitions.GlyphWidthPixels,
            ColonColumn = FileSelectFieldDefinitions.ColonColumn,
            LargestTimePart = FileSelectFieldDefinitions.MaximumTimePart,
            EnergyPerTank = SamusEnergyDefinitions.EnergyPerTank,
            TankSize = FileSelectEnergyTankDefinitions.TankPixels,
            TankColumn = FileSelectEnergyTankDefinitions.ColumnOffset,
            TankRow = FileSelectEnergyTankDefinitions.RowOffset,
            TanksPerRow = FileSelectEnergyTankDefinitions.TanksPerRow,
            // Black before it fades in: blanking, waiting out that update, the black hold, setting up its fades and
            // waiting out that update.
            EntryBlackUpdates = FileSelectLayout.BlackHoldUpdates + 4,
            // Its fades go a level of brightness every so many updates.
            FadeLevels = SuperMetroid.Core.Rendering.DisplayBrightness.StepsFromBlackToFull,
            FadeUpdatesPerLevel = FileSelectLayout.FadeUpdatesPerStep,
            MoveSound = EngineNames.Sound(SamusSound.MenuCursor),
            SelectSound = EngineNames.Sound(SamusSound.FileSelected),
            ConfirmSound = EngineNames.Sound(SamusSound.MenuConfirm),
            Timelines = timelines,
        }.Serialize());
    }
}
