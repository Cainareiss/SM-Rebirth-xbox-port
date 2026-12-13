using Engine.World;
using Godot;

namespace Engine.Tests.World;

/// <summary>
/// The air's light (#4737), what of it needs no display: which lights its pass takes, where a light's rectangle lies,
/// that a light's energy is not in it, how many taps a light's shadow is read with, what a row of shadow holds for a
/// known outline, and what an outline's lengths are.
/// </summary>
public sealed class AirLightChecks
{
    /// <summary>
    /// Runs <paramref name="check"/> with a thing in the scene tree, at its canvas's origin, and frees it after. The
    /// thing is on a canvas layer of its own: the checks' window is not shown, and nothing straight under it is either.
    /// </summary>
    private static void InTheTree(Action<Node2D> check)
    {
        var layer = new CanvasLayer();
        var host = new Node2D();
        layer.AddChild(host);
        TestRunner.Stage.AddChild(layer);
        try
        {
            check(host);
        }
        finally
        {
            layer.Free();
        }
    }

    private static ImageTexture Picture(int width, int height) => ImageTexture.CreateFromImage(Image.CreateEmpty(width, height, false, Image.Format.Rgba8));

    [Check]
    public void ThePassTakesALightByItsOwnBitsAndWhetherItIsOnAndShown() => InTheTree(host =>
    {
        var light = new PointLight2D { RangeItemCullMask = AirLight.Mask | 1 };
        host.AddChild(light);
        Expect.True(AirLight.Reaches(light));

        light.RangeItemCullMask = 1 | AirLight.FrontMask;
        Expect.False(AirLight.Reaches(light));
        light.RangeItemCullMask = AirLight.Mask;
        Expect.True(AirLight.Reaches(light));

        light.Enabled = false;
        Expect.False(AirLight.Reaches(light));
        light.Enabled = true;

        light.Visible = false;
        Expect.False(AirLight.Reaches(light));
        light.Visible = true;

        // Hidden with what holds it.
        host.Visible = false;
        Expect.False(AirLight.Reaches(light));
        host.Visible = true;

        light.EditorOnly = true;
        Expect.False(AirLight.Reaches(light));
        light.EditorOnly = false;
        Expect.True(AirLight.Reaches(light));
    });

    [Check]
    public void ThePassTakesNoLightWhoseDepthsOrLayersLeaveTheAirOut() => InTheTree(host =>
    {
        var light = new PointLight2D { RangeItemCullMask = AirLight.Mask };
        host.AddChild(light);
        light.RangeZMin = RoomDepth.Air + 1;
        Expect.False(AirLight.Reaches(light));
        light.RangeZMin = RoomDepth.Air;
        Expect.True(AirLight.Reaches(light));
        light.RangeZMax = RoomDepth.Air - 1;
        Expect.False(AirLight.Reaches(light));
        light.RangeZMax = RoomDepth.Air;
        light.RangeLayerMin = 1;
        Expect.False(AirLight.Reaches(light));
        light.RangeLayerMin = 0;
        light.RangeLayerMax = -1;
        Expect.False(AirLight.Reaches(light));
    });

    [Check]
    public void ALightOnTheAirThatIsNotAddedOnThrows() => InTheTree(host =>
    {
        var light = new PointLight2D { RangeItemCullMask = AirLight.Mask, BlendMode = Light2D.BlendModeEnum.Sub };
        host.AddChild(light);
        Expect.Throws<InvalidOperationException>(() => AirLight.Reaches(light));

        // Off the air it is no business of the air's.
        light.RangeItemCullMask = 1;
        Expect.False(AirLight.Reaches(light));
    });

    [Check]
    public void ALightsRectangleIsItsPictureByItsScaleMovedByItsOffsetUnscaled()
    {
        Expect.Equal(new Rect2(-64, -32, 128, 64), AirBeam.Covers(new Vector2(64, 32), 2, Vector2.Zero));
        Expect.Equal(new Rect2(-59, -35, 128, 64), AirBeam.Covers(new Vector2(64, 32), 2, new Vector2(5, -3)));
        Expect.Equal(new Rect2(-11, -8, 32, 16), AirBeam.Covers(new Vector2(64, 32), 0.5f, new Vector2(5, 0)));
    }

    /// <summary>A display every rectangle of these checks lies on.</summary>
    private static readonly Rect2 Display = new(-1000, -1000, 2000, 2000);

    [Check]
    public void ALightWhoseRectangleLiesOffTheDisplayDrawsNothing() => InTheTree(host =>
    {
        // A rectangle 128 by 64 about a light at 100, 40: from 36 to 164 across, 8 to 72 down.
        ImageTexture picture = Picture(64, 32);
        var light = new PointLight2D { Texture = picture, TextureScale = 2, Position = new Vector2(100, 40) };
        host.AddChild(light);
        var beam = new AirBeam(Picture(1, 1));
        host.AddChild(beam);

        Expect.True(beam.Follow(light, picture, Transform2D.Identity, new Rect2(0, 0, 40, 40), []));
        Expect.True(beam.Visible);
        Expect.False(beam.Follow(light, picture, Transform2D.Identity, new Rect2(0, 0, 36, 40), []));
        Expect.False(beam.Visible);

        // Where the canvas is shown on the display decides it: shown 100 further left, the rectangle is off it.
        Expect.True(beam.Follow(light, picture, Transform2D.Identity, new Rect2(0, 0, 200, 200), []));
        Expect.False(beam.Follow(light, picture, new Transform2D(0, new Vector2(-164, 0)), new Rect2(0, 0, 200, 200), []));
        Expect.False(beam.Visible);
    });

    [Check]
    public void ALightsRowIsKeptForWhereWhatCastsStoodAndMadeAgainOnlyWhenItStandsElsewhereOrChanges() => InTheTree(host =>
    {
        ImageTexture picture = Picture(64, 64);
        var light = new PointLight2D { Texture = picture, ShadowEnabled = true, ShadowItemCullMask = AirLight.Mask | 1 };
        host.AddChild(light);
        var rock = new Node2D();
        host.AddChild(rock);
        var outlines = new ShadowOutlines(rock);
        outlines.Tell(0, [new ShadowOutlines.Line([new Vector2(20, -10), new Vector2(20, 10)], Closed: false, OccluderPolygon2D.CullModeEnum.Disabled, 1)]);
        var beam = new AirBeam(Picture(1, 1));
        host.AddChild(beam);
        outlines.Changed += beam.ShadowsChanged;
        ShadowOutlines[] casting = [outlines];

        void Look()
        {
            outlines.Follow();
            beam.Follow(light, picture, Transform2D.Identity, Display, casting);
        }

        Look();
        Expect.Equal(1, beam.RowsMade);
        Variant first = beam.Look.GetShaderParameter("row");
        Look();
        Expect.Equal(1, beam.RowsMade);

        // The rock is thrown aside, as a shake throws it: a second row. Back and aside again: each place has its row.
        rock.Position = new Vector2(3, 3);
        Look();
        Expect.Equal(2, beam.RowsMade);
        Variant second = beam.Look.GetShaderParameter("row");
        Expect.True(first.AsGodotObject() != second.AsGodotObject());
        rock.Position = Vector2.Zero;
        Look();
        Expect.True(first.AsGodotObject() == beam.Look.GetShaderParameter("row").AsGodotObject());
        rock.Position = new Vector2(3, 3);
        Look();
        Expect.True(second.AsGodotObject() == beam.Look.GetShaderParameter("row").AsGodotObject());
        Expect.Equal(2, beam.RowsMade);

        // A third place takes the row made longer ago; the light moving makes one too.
        rock.Position = new Vector2(6, 0);
        Look();
        Expect.Equal(3, beam.RowsMade);
        light.Position = new Vector2(1, 0);
        Look();
        Expect.Equal(4, beam.RowsMade);

        // An outline told again within its reach lets go of both rows; one told far from it of neither.
        outlines.Tell(0, [new ShadowOutlines.Line([new Vector2(25, -10), new Vector2(25, 10)], Closed: false, OccluderPolygon2D.CullModeEnum.Disabled, 1)]);
        Look();
        Expect.Equal(5, beam.RowsMade);
        outlines.Tell(1, [new ShadowOutlines.Line([new Vector2(5000, -10), new Vector2(5000, 10)], Closed: false, OccluderPolygon2D.CullModeEnum.Disabled, 1)]);
        Look();
        Expect.Equal(5, beam.RowsMade);

        // What casts within its reach hidden: made again, from nothing.
        rock.Visible = false;
        Look();
        Expect.Equal(6, beam.RowsMade);
    });

    [Check]
    public void ALightsRectangleStandsAndTurnsAsTheLightDoes() => InTheTree(host =>
    {
        ImageTexture picture = Picture(64, 32);
        var light = new PointLight2D { Texture = picture, TextureScale = 2, Offset = new Vector2(5, -3), Position = new Vector2(100, 40), Rotation = Mathf.Pi / 2 };
        host.AddChild(light);
        var beam = new AirBeam(Picture(1, 1));
        host.AddChild(beam);
        beam.Follow(light, picture, Transform2D.Identity, Display, []);

        Expect.True(beam.Visible);
        Expect.Equal(new Rect2(-59, -35, 128, 64), beam.Drawn);
        Expect.Equal(light.GlobalTransform, beam.Transform);
        Expect.Equal(RoomDepth.Air, beam.ZIndex);
        Expect.False(beam.ZAsRelative);

        // A quarter turn about the light: the rectangle's first corner, 59 left of the light and 35 above it, lies 35
        // right of it and 59 above.
        Vector2 corner = beam.Transform * beam.Drawn.Position;
        Expect.True(corner.DistanceTo(new Vector2(135, -19)) < 0.001f);

        // The light moves and its offset changes: so does the rectangle.
        light.Position = new Vector2(-20, 7);
        light.Offset = Vector2.Zero;
        beam.Follow(light, picture, Transform2D.Identity, Display, []);
        Expect.Equal(new Rect2(-64, -32, 128, 64), beam.Drawn);
        Expect.Equal(light.GlobalTransform, beam.Transform);

        beam.Rest();
        Expect.False(beam.Visible);
    });

    [Check]
    public void ALightsEnergyIsNotInWhatItsRectangleDraws() => InTheTree(host =>
    {
        ImageTexture picture = Picture(64, 32);
        var light = new PointLight2D { Texture = picture, Color = new Color(0.5f, 0.25f, 1f), Energy = 1 };
        host.AddChild(light);
        var beam = new AirBeam(Picture(1, 1));
        host.AddChild(beam);
        beam.Follow(light, picture, Transform2D.Identity, Display, []);
        Rect2 drawn = beam.Drawn;
        Transform2D at = beam.Transform;
        Expect.Equal(new Vector3(0.5f, 0.25f, 1f), beam.Look.GetShaderParameter("light_colour").AsVector3());

        light.Energy = 7;
        beam.Follow(light, picture, Transform2D.Identity, Display, []);
        Expect.Equal(new Vector3(0.5f, 0.25f, 1f), beam.Look.GetShaderParameter("light_colour").AsVector3());
        Expect.Equal(AirLight.Glow, beam.Look.GetShaderParameter("glow").AsSingle());
        Expect.Equal(drawn, beam.Drawn);
        Expect.Equal(at, beam.Transform);

        // Its colour is.
        light.Color = new Color(1f, 0f, 0f);
        beam.Follow(light, picture, Transform2D.Identity, Display, []);
        Expect.Equal(new Vector3(1f, 0f, 0f), beam.Look.GetShaderParameter("light_colour").AsVector3());
    });

    [Check]
    public void ALightsShadowOnTheAirIsReadWithItsFiltersTapsAndNotAtAllWhereItCastsNoneThere()
    {
        var light = new PointLight2D { ShadowEnabled = false, ShadowItemCullMask = AirLight.Mask | 1 };
        try
        {
            Expect.Equal(0, AirBeam.TapsOf(light));
            light.ShadowEnabled = true;
            light.ShadowFilter = Light2D.ShadowFilterEnum.None;
            Expect.Equal(1, AirBeam.TapsOf(light));
            light.ShadowFilter = Light2D.ShadowFilterEnum.Pcf5;
            Expect.Equal(5, AirBeam.TapsOf(light));
            light.ShadowFilter = Light2D.ShadowFilterEnum.Pcf13;
            Expect.Equal(13, AirBeam.TapsOf(light));

            // The air's bit is not among what it casts shadows for: none on the air, whatever its filter.
            light.ShadowItemCullMask = 1 | 8;
            Expect.Equal(0, AirBeam.TapsOf(light));
        }
        finally
        {
            light.Free();
        }
    }

    /// <summary>A row of <paramref name="width"/> texels that looks at no outline.</summary>
    private static float[] Row(int width)
    {
        float[] row = new float[width];
        Array.Fill(row, 1f);
        return row;
    }

    [Check]
    public void ARowHoldsTheOutlineEachTexelsMiddleLooksAlong()
    {
        // A wall 50 pixels to the light's right, from 20 above it to 20 below, the far distance 100: it lies in the
        // first quarter of the row (512 texels of 2048), from the texel 153.6 to the texel 358.4, at half the far distance.
        float[] row = Row(2048);
        AirShadowRow.Weigh(row, [new ShadowOutlines.Length(new Vector2(50, -20), new Vector2(50, 20), OccluderPolygon2D.CullModeEnum.Disabled, 1)], Transform2D.Identity, 0.1, 100);
        Expect.Equal(1f, row[153]);
        Expect.True(Math.Abs(row[154] - 0.5f) < 1e-6f);
        Expect.True(Math.Abs(row[256] - 0.5f) < 1e-6f);
        Expect.True(Math.Abs(row[357] - 0.5f) < 1e-6f);
        Expect.Equal(1f, row[358]);
        for (int texel = 512; texel < 2048; texel++)
            Expect.Equal(1f, row[texel]);

        // The nearer of two is held, and one past the far distance is not.
        AirShadowRow.Weigh(row, [new ShadowOutlines.Length(new Vector2(25, -1), new Vector2(25, 1), OccluderPolygon2D.CullModeEnum.Disabled, 1),
            new ShadowOutlines.Length(new Vector2(-200, -20), new Vector2(-200, 20), OccluderPolygon2D.CullModeEnum.Disabled, 1)], Transform2D.Identity, 0.1, 100);
        Expect.True(Math.Abs(row[256] - 0.25f) < 1e-6f);
        Expect.True(Math.Abs(row[200] - 0.5f) < 1e-6f);
        for (int texel = 1024; texel < 1536; texel++)
            Expect.Equal(1f, row[texel]);
    }

    [Check]
    public void ARowHoldsAnOutlineWhereItsThingStands()
    {
        // The same wall, told 50 pixels to the left of where it stands: the thing's place puts it back.
        float[] row = Row(2048), moved = Row(2048);
        AirShadowRow.Weigh(row, [new ShadowOutlines.Length(new Vector2(50, -20), new Vector2(50, 20), OccluderPolygon2D.CullModeEnum.Disabled, 1)], Transform2D.Identity, 0.1, 100);
        AirShadowRow.Weigh(moved, [new ShadowOutlines.Length(new Vector2(0, -20), new Vector2(0, 20), OccluderPolygon2D.CullModeEnum.Disabled, 1)], new Transform2D(0, new Vector2(50, 0)), 0.1, 100);
        for (int texel = 0; texel < 2048; texel++)
            Expect.Equal(row[texel], moved[texel]);
    }

    [Check]
    public void AnOutlineCulledOnOneSideCastsFromTheOtherAlone()
    {
        var down = new ShadowOutlines.Length(new Vector2(50, -20), new Vector2(50, 20), OccluderPolygon2D.CullModeEnum.Clockwise, 1);
        float[] row = Row(2048);
        AirShadowRow.Weigh(row, [down], Transform2D.Identity, 0.1, 100);
        Expect.Equal(1f, row[256]);
        AirShadowRow.Weigh(row, [down with { Cull = OccluderPolygon2D.CullModeEnum.CounterClockwise }], Transform2D.Identity, 0.1, 100);
        Expect.True(Math.Abs(row[256] - 0.5f) < 1e-6f);

        // The same wall wound the other way: the other of the two casts.
        var up = new ShadowOutlines.Length(new Vector2(50, 20), new Vector2(50, -20), OccluderPolygon2D.CullModeEnum.CounterClockwise, 1);
        row = Row(2048);
        AirShadowRow.Weigh(row, [up], Transform2D.Identity, 0.1, 100);
        Expect.Equal(1f, row[256]);
        AirShadowRow.Weigh(row, [up with { Cull = OccluderPolygon2D.CullModeEnum.Clockwise }], Transform2D.Identity, 0.1, 100);
        Expect.True(Math.Abs(row[256] - 0.5f) < 1e-6f);
    }

    [Check]
    public void AnOutlinesLengthsAreGodotsAndAreFoundWhereItsThingStandsWhileItIsShown() => InTheTree(host =>
    {
        var thing = new Node2D();
        host.AddChild(thing);
        var outlines = new ShadowOutlines(thing);
        int changes = 0;
        outlines.Changed += _ => changes++;

        // A closed outline of four corners has four lengths; an open one of three has two.
        outlines.Tell(0, [new ShadowOutlines.Line([new Vector2(0, 0), new Vector2(16, 0), new Vector2(16, 64), new Vector2(0, 64)], Closed: true, OccluderPolygon2D.CullModeEnum.CounterClockwise, 8)]);
        outlines.Tell(1, [new ShadowOutlines.Line([new Vector2(100, 0), new Vector2(100, 10), new Vector2(110, 10)], Closed: false, OccluderPolygon2D.CullModeEnum.Disabled, 1)]);
        Expect.Equal(6, outlines.Count);

        // Not followed yet, it is not known to be shown.
        Expect.False(outlines.Shown);
        Expect.True(outlines.Casts is null);
        outlines.Follow();
        Expect.True(outlines.Shown);
        Expect.Equal(new Rect2(0, 0, 110, 64), outlines.Casts!.Value);
        Expect.Equal(1, changes);

        var near = new List<ShadowOutlines.Length>();
        outlines.Near(new Rect2(-10, -10, 300, 300), 8, near);
        Expect.Equal(4, near.Count);
        Expect.True(near.Contains(new ShadowOutlines.Length(new Vector2(0, 64), new Vector2(0, 0), OccluderPolygon2D.CullModeEnum.CounterClockwise, 8)));
        near.Clear();
        outlines.Near(new Rect2(-10, -10, 300, 300), 1, near);
        Expect.Equal(2, near.Count);
        near.Clear();
        outlines.Near(new Rect2(-10, -10, 300, 300), 4, near);
        Expect.Equal(0, near.Count);

        // A length that crosses cells is found once.
        outlines.Tell(1, [new ShadowOutlines.Line([new Vector2(100, 0), new Vector2(100, 300)], Closed: false, OccluderPolygon2D.CullModeEnum.Disabled, 1)]);
        Expect.Equal(5, outlines.Count);
        near.Clear();
        outlines.Near(new Rect2(-10, -10, 400, 400), 1, near);
        Expect.Equal(1, near.Count);

        // The thing moves: its lengths are found where it stands now, and no longer where it stood. A move is told
        // to no one: a light's row is kept by where the thing stood.
        thing.Position = new Vector2(1000, 0);
        outlines.Follow();
        Expect.Equal(new Vector2(1000, 0), outlines.At.Origin);
        Expect.Equal(2, changes);
        near.Clear();
        outlines.Near(new Rect2(-10, -10, 300, 300), 9, near);
        Expect.Equal(0, near.Count);
        outlines.Near(new Rect2(990, -10, 300, 300), 9, near);
        Expect.Equal(5, near.Count);

        // Hidden, it casts nothing.
        thing.Visible = false;
        outlines.Follow();
        Expect.False(outlines.Shown);
        Expect.True(outlines.Casts is null);
        Expect.Equal(3, changes);

        outlines.Forget();
        Expect.Equal(0, outlines.Count);
    });
}
