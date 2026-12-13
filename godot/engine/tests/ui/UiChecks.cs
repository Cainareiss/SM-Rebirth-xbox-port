using Engine.Audio;
using Engine.Content;
using Engine.Core;
using Engine.Tests.Content;
using Engine.Tests.Core;
using Engine.Shared;
using Engine.Ui;
using Engine.World;
using Godot;

namespace Engine.Tests.Ui;

/// <summary>Checks of the building blocks for screens: fades, typed text, the map, and the audio director.</summary>
public sealed class UiChecks
{
    private const string CavesMap = """
        { "name": "caves", "revealed_by": "caves map seen",
          "sheet": "maps/tiles.png", "fill_sheet": "maps/tiles.png", "tile_size": 8,
          "tiles": { "corridor": { "column": 0, "row": 0 }, "save": { "column": 1, "row": 0 } },
          "cells": [ { "column": 3, "row": 2, "shows": "corridor" },
                     { "column": 4, "row": 2, "shows": "corridor" },
                     { "column": 5, "row": 2, "shows": "corridor", "secret": true } ],
          "markers": [ { "column": 4, "row": 2, "shows": "save" } ] }
        """;

    [Check]
    public void AFadeCoversTheScreenOverItsUpdatesThenUncoversIt()
    {
        var fade = new ScreenFade();
        fade.FadeOut(4);
        Expect.Equal(0, fade.Covered);
        fade.Step();
        Expect.Equal(1, fade.Covered);
        Expect.False(fade.IsDone);
        fade.Step();
        fade.Step();
        fade.Step();
        Expect.True(fade.IsCovered);
        fade.Step();
        Expect.Equal(4, fade.Covered);
        Expect.Equal(1f, fade.GetNode<ColorRect>("Cover").Color.A);

        fade.FadeIn(2);
        Expect.False(fade.IsCovered);
        Expect.Equal(2, fade.Covered);
        fade.Step();
        fade.Step();
        Expect.True(fade.IsDone);
        Expect.Equal(0, fade.Covered);
        Expect.Equal(0f, fade.GetNode<ColorRect>("Cover").Color.A);
        Expect.Throws<ArgumentOutOfRangeException>(() => fade.FadeOut(0));
        fade.Free();
    }

    [Check]
    public void TypedTextShowsACharacterAtATimeWithASoundForEachThatIsNotASpace()
    {
        var text = new TypedText { UpdatesPerCharacter = 2, Sound = "tick" };
        var sounds = new SoundRequests(new Engine.Tests.Core.ImmediateSoundFlow());
        text.Type("ab c");
        Expect.Equal(0, text.Shown);

        text.Step(sounds);
        Expect.Equal(1, text.Shown);
        text.Step(sounds);
        Expect.Equal(1, text.Shown);
        text.Step(sounds);
        Expect.Equal(2, text.Shown);
        Expect.Equal(2, text.VisibleCharacters);
        for (int update = 0; update < 4; update++)
            text.Step(sounds);
        Expect.True(text.IsDone);
        Expect.Equal(3, sounds.TakeAccepted().Count);
        text.Free();
    }

    [Check]
    public void TheMapShowsWhatIsExploredAndWhatIsRevealedButNeverASecretCellUnexplored()
    {
        using var assets = MapAssets();
        Area area = Area.Read(assets.Library, "areas/caves.json");
        var progress = new Progress();
        var map = new MapView();
        map.Present(area, progress, assets.Library, GameText.Read(assets.Library, "languages/english.json"));
        Expect.Equal(0, map.CellsDrawn().Count);
        Expect.Equal(0, map.MarkersDrawn().Count);

        progress.MarkExplored("caves", 3, 2);
        Expect.Equal(1, map.CellsDrawn().Count);
        Expect.Equal(0, map.MarkersDrawn().Count);

        progress.Record("caves map seen");
        Expect.Equal(2, map.CellsDrawn().Count);
        Expect.Equal(1, map.MarkersDrawn().Count);
        Expect.False(map.IsExplored(area.CellAt(4, 2)!));

        progress.MarkExplored("caves", 5, 2);
        Expect.Equal(3, map.CellsDrawn().Count);
        map.Free();
    }

    [Check]
    public void AMarkerChangesItsPictureOnceEveryFactThatChangesItIsHeld()
    {
        using var assets = MapAssets();
        assets.With("areas/vault.json", """
            { "name": "vault", "sheet": "maps/tiles.png", "fill_sheet": "maps/tiles.png", "tile_size": 8,
              "tiles": { "corridor": { "column": 0, "row": 0 } },
              "cells": [ { "column": 1, "row": 1, "shows": "corridor" } ],
              "markers": [ { "column": 1, "row": 1, "x": 8, "y": 8, "picture": "maps/tiles.png",
                             "facts": [ "first taken", "second taken" ], "changed_picture": "maps/other.png" } ] }
            """);
        assets.WithBytes("maps/other.png", Image.CreateEmpty(8, 8, false, Image.Format.Rgba8).SavePngToBuffer());
        Area area = Area.Read(assets.Library, "areas/vault.json");
        var progress = new Progress();
        var map = new MapView();
        map.Present(area, progress, assets.Library, GameText.Read(assets.Library, "languages/english.json"));
        AreaMarker marker = area.Markers[0];
        Expect.Equal("maps/tiles.png", map.PictureOf(marker));

        progress.Record("first taken");
        Expect.Equal("maps/tiles.png", map.PictureOf(marker));

        progress.Record("second taken");
        Expect.Equal("maps/other.png", map.PictureOf(marker));
        map.Free();
    }

    [Check]
    public void AMarkerShowsOnceItsCellIsExploredAndHidesOnceItsHidingFactIsHeld()
    {
        using var assets = MapAssets();
        assets.With("areas/hall.json", """
            { "name": "hall", "revealed_by": "hall map seen", "sheet": "maps/tiles.png", "fill_sheet": "maps/tiles.png", "tile_size": 8,
              "tiles": { "corridor": { "column": 0, "row": 0 } },
              "cells": [ { "column": 1, "row": 1, "shows": "corridor" } ],
              "markers": [ { "column": 1, "row": 1, "x": 7, "y": 7, "picture": "maps/tiles.png", "when": "explored", "unless": "door opened" } ] }
            """);
        Area area = Area.Read(assets.Library, "areas/hall.json");
        var progress = new Progress();
        var map = new MapView();
        map.Present(area, progress, assets.Library, GameText.Read(assets.Library, "languages/english.json"));
        progress.Record("hall map seen");
        Expect.Equal(0, map.MarkersDrawn().Count);

        progress.MarkExplored("hall", 1, 1);
        Expect.Equal(1, map.MarkersDrawn().Count);

        progress.Record("door opened");
        Expect.Equal(0, map.MarkersDrawn().Count);
        map.Free();
    }

    [Check]
    public void TheMapDrawsOnlyTheCellsInsideItsWindow()
    {
        using var assets = MapAssets();
        Area area = Area.Read(assets.Library, "areas/caves.json");
        var progress = new Progress();
        progress.Record("caves map seen");
        var map = new MapView { Window = new Vector2I(3, 3), Centre = new Vector2I(2, 2) };
        map.Present(area, progress, assets.Library, GameText.Read(assets.Library, "languages/english.json"));

        Expect.Equal(1, map.CellsDrawn().Count);
        Expect.Equal(new Vector2I(3, 2), map.CellsDrawn()[0].Place);
        map.Centre = new Vector2I(4, 2);
        Expect.Equal(2, map.CellsDrawn().Count);
        map.Free();
    }

    [Check]
    public void AnAreaKnowsWhereOnItsSheetEachPictureIs()
    {
        using var assets = MapAssets();
        Area area = Area.Read(assets.Library, "areas/caves.json");
        Expect.Equal(new Rect2I(8, 0, 8, 8), area.Cells[0].Sheet.PictureOf("save"));
        Expect.True(area.CellAt(9, 9) is null);
        Expect.True(area.CellAt(5, 2)!.Secret);
    }

    [Check]
    public void AnAreaWhoseCellShowsAPictureItDoesNotHaveIsRefused()
    {
        using var assets = new TempAssets();
        assets.With("area.json", """
            { "name": "caves", "sheet": "maps/tiles.png", "fill_sheet": "maps/tiles.png", "tile_size": 8, "tiles": {},
              "cells": [ { "column": 0, "row": 0, "shows": "corridor" } ] }
            """);
        Expect.Throws<ContentException>(() => Area.Read(assets.Library, "area.json"));
    }

    [Check]
    public void TheAudioDirectorPlaysWhatWasAcceptedAndFollowsTheMusic()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("sounds/beep.ogg", LayeredSoundChecks.Fixture("tone.ogg")).WithBytes("music/theme.ogg", LayeredSoundChecks.Fixture("tone.ogg"));
        var director = new AudioDirector(game.Session);
        // Sound plays only from inside the scene tree, which the check's own game is not in.
        TestRunner.Stage.AddChild(director);

        game.Session.Sounds.Request("beep", channel: "player");
        game.Session.Sounds.RequestMusic("theme");
        director.Step();
        Expect.Equal(0, game.Session.Sounds.TakeAccepted().Count);
        Expect.True(director.GetNode<AudioStreamPlayer>("Channel0").Stream is not null);
        Expect.True(director.GetNode<AudioStreamPlayer>("Music").Stream is not null);

        game.Session.Sounds.RequestMusic("");
        director.Step();

        game.Session.Sounds.Request("no such sound");
        Expect.Throws<ContentException>(director.Step);
        director.GetParent().RemoveChild(director);
        director.Free();
    }

    /// <summary>
    /// Sources laid one over another count the colours they change between them, not every change each asks for (#4881:
    /// a sprite mod's hurt flash, beams and hyper beam cycle asked 74 changes of 59 colours, and the game stopped): a
    /// colour changed by a source asked later, and a colour changed to itself with nothing under it, are not handed to
    /// the shader, and what each colour shows is as before.
    /// </summary>
    [Check]
    public void ColoursLaidOverOthersCountOnceAndChangesToThemselvesWithNothingUnderThemNotAtAll()
    {
        static Color Pictured(int index) => Color.Color8((byte)index, 1, 2);
        static Color Shown(int index, byte by) => Color.Color8((byte)index, by, 9);
        // As the mod's: the hurt flash changes 15 colours and keeps 15 as they are; the beams change 29; the cycle 15.
        ColourSwap[] hurt = [.. Enumerable.Range(0, 30).Select(i => new ColourSwap(Pictured(i), i < 15 ? Shown(i, 10) : Pictured(i)))];
        ColourSwap[] beams = [.. Enumerable.Range(0, 29).Select(i => new ColourSwap(Pictured(i), Shown(i, 20)))];
        ColourSwap[] cycle = [.. Enumerable.Range(0, 8).Concat(Enumerable.Range(30, 7)).Select(i => new ColourSwap(Pictured(i), Shown(i, 30)))];
        var picture = new Sprite2D { Name = "Picture" };
        var colours = new Recolouring(picture);
        colours.Recolour("hurt", hurt);
        colours.Recolour("beams", beams);
        colours.Recolour("cycle", cycle);

        // Colours 0 to 36, but for 29, which only the hurt flash names, keeping it as it is.
        Expect.Equal(36, (int)((ShaderMaterial)picture.Material).GetShaderParameter("swap_count"));
        Expect.Equal(Shown(3, 30), colours.ShownAs(Pictured(3), ColourSwap.Everywhere));
        Expect.Equal(Shown(20, 20), colours.ShownAs(Pictured(20), ColourSwap.Everywhere));
        Expect.Equal(Shown(33, 30), colours.ShownAs(Pictured(33), ColourSwap.Everywhere));
        Expect.Equal(Pictured(29), colours.ShownAs(Pictured(29), ColourSwap.Everywhere));

        // A colour kept as it is in one region, over a change of it everywhere, still keeps it there.
        List<(string Source, ColourSwap Swap)> kept = Recolouring.Live(
        [
            ("top", [new ColourSwap(Pictured(1), Pictured(1), Region: 3)]),
            ("under", [new ColourSwap(Pictured(1), Shown(1, 40))]),
        ]);
        Expect.Equal(2, kept.Count);

        // More colours truly changed than a thing can show still stops the game where it is asked.
        ColourSwap[] tooMany = [.. Enumerable.Range(0, Recolouring.MostSwaps + 1).Select(i => new ColourSwap(Pictured(i), Shown(i, 50)))];
        Expect.Throws<InvalidOperationException>(() => colours.Recolour("too many", tooMany));
        picture.Free();
    }

    /// <summary>Assets holding the caves map and its sheet of small pictures.</summary>
    private static TempAssets MapAssets()
    {
        var assets = new TempAssets();
        assets.With("areas/caves.json", CavesMap);
        assets.With("languages/english.json", "{}");
        assets.WithBytes("maps/tiles.png", Image.CreateEmpty(16, 8, false, Image.Format.Rgba8).SavePngToBuffer());
        return assets;
    }
}
