using Engine.World;
using Godot;

namespace Engine.Tests.World;

/// <summary>
/// The light's fields (#4892), what of them needs no display: which lights a field takes, where a light's rectangle
/// lies, that a light's energy is not in it, how many taps a light's shadow is read with, that a light's rectangles
/// read one row, what a row of shadow holds for a known outline, and what an outline's lengths are.
/// </summary>
public sealed class LightFieldsChecks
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

    /// <summary>What makes a light's rectangles under <paramref name="host"/>, as the fields make them under their pictures.</summary>
    private static Func<LightFields.Kind, FieldBeam> BeamsUnder(Node host) => kind =>
    {
        var beam = new FieldBeam(kind);
        host.AddChild(beam);
        return beam;
    };

    /// <summary>Which fields a light reaches, by <see cref="LightFields.Kinds"/>: those of <paramref name="kinds"/>.</summary>
    private static bool[] Reaching(params LightFields.Kind[] kinds) => [.. LightFields.Kinds.Select(kind => kinds.Contains(kind))];

    [Check]
    public void AFieldTakesALightByItsOwnBitsAndWhetherItIsOnAndShown() => InTheTree(host =>
    {
        var light = new PointLight2D { RangeItemCullMask = AirLight.Mask | 1 };
        host.AddChild(light);
        Expect.True(LightFields.Reaches(light, AirLight.Mask));
        Expect.True(LightFields.Reaches(light, BehindFront.Lit));

        light.RangeItemCullMask = 1 | AirLight.FrontMask;
        Expect.False(LightFields.Reaches(light, AirLight.Mask));
        light.RangeItemCullMask = AirLight.Mask;
        Expect.True(LightFields.Reaches(light, AirLight.Mask));
        Expect.False(LightFields.Reaches(light, BehindFront.Lit));

        light.Enabled = false;
        Expect.False(LightFields.Reaches(light, AirLight.Mask));
        light.Enabled = true;

        light.Visible = false;
        Expect.False(LightFields.Reaches(light, AirLight.Mask));
        light.Visible = true;

        // Hidden with what holds it.
        host.Visible = false;
        Expect.False(LightFields.Reaches(light, AirLight.Mask));
        host.Visible = true;

        light.EditorOnly = true;
        Expect.False(LightFields.Reaches(light, AirLight.Mask));
        light.EditorOnly = false;
        Expect.True(LightFields.Reaches(light, AirLight.Mask));
    });

    [Check]
    public void TheFieldsOfTheAirAndOfTheRockHoldTheLightsThatReachEach()
    {
        Expect.Equal(AirLight.Mask, LightFields.LitBy(LightFields.Kind.Air));
        Expect.Equal(BehindFront.Lit, LightFields.LitBy(LightFields.Kind.Over));
        Expect.Equal(BehindFront.Lit, LightFields.LitBy(LightFields.Kind.Way));
    }

    [Check]
    public void ALightThatLightsOnlySomeDepthsOrLayersThrows() => InTheTree(host =>
    {
        var light = new PointLight2D { RangeItemCullMask = AirLight.Mask };
        host.AddChild(light);
        Expect.True(LightFields.Reaches(light, AirLight.Mask));
        light.RangeZMin = -1023;
        Expect.Throws<InvalidOperationException>(() => LightFields.Reaches(light, AirLight.Mask));
        light.RangeZMin = -1024;
        light.RangeZMax = 1023;
        Expect.Throws<InvalidOperationException>(() => LightFields.Reaches(light, AirLight.Mask));
        light.RangeZMax = 1024;
        light.RangeLayerMin = 1;
        Expect.Throws<InvalidOperationException>(() => LightFields.Reaches(light, AirLight.Mask));
        light.RangeLayerMin = 0;
        light.RangeLayerMax = -1;
        Expect.Throws<InvalidOperationException>(() => LightFields.Reaches(light, AirLight.Mask));

        // Off what reads the field it is no business of the field's.
        Expect.False(LightFields.Reaches(light, 1));
    });

    [Check]
    public void ALightInAFieldThatIsNotAddedOnThrows() => InTheTree(host =>
    {
        var light = new PointLight2D { RangeItemCullMask = AirLight.Mask, BlendMode = Light2D.BlendModeEnum.Sub };
        host.AddChild(light);
        Expect.Throws<InvalidOperationException>(() => LightFields.Reaches(light, AirLight.Mask));

        // Off what reads the field it is no business of the field's.
        Expect.False(LightFields.Reaches(light, 1));
    });

    [Check]
    public void ALightsRectangleIsItsPictureByItsScaleMovedByItsOffsetUnscaled()
    {
        Expect.Equal(new Rect2(-64, -32, 128, 64), FieldLight.Covers(new Vector2(64, 32), 2, Vector2.Zero));
        Expect.Equal(new Rect2(-59, -35, 128, 64), FieldLight.Covers(new Vector2(64, 32), 2, new Vector2(5, -3)));
        Expect.Equal(new Rect2(-11, -8, 32, 16), FieldLight.Covers(new Vector2(64, 32), 0.5f, new Vector2(5, 0)));
    }

    /// <summary>A field every rectangle of these checks lies on.</summary>
    private static readonly Rect2 Field = new(-1000, -1000, 2000, 2000);

    [Check]
    public void ALightWhoseRectangleLiesOffTheFieldDrawsNothing() => InTheTree(host =>
    {
        // A rectangle 128 by 64 about a light at 100, 40: from 36 to 164 across, 8 to 72 down.
        ImageTexture picture = Picture(64, 32);
        var light = new PointLight2D { Texture = picture, TextureScale = 2, Position = new Vector2(100, 40) };
        host.AddChild(light);
        var followed = new FieldLight();
        Func<LightFields.Kind, FieldBeam> beams = BeamsUnder(host);
        bool[] air = Reaching(LightFields.Kind.Air);

        Expect.True(followed.Follow(light, picture, Transform2D.Identity, new Rect2(0, 0, 40, 40), [], air, beams));
        FieldBeam beam = followed.BeamIn(LightFields.Kind.Air)!;
        Expect.True(beam.Visible);
        Expect.False(followed.Follow(light, picture, Transform2D.Identity, new Rect2(0, 0, 36, 40), [], air, beams));
        Expect.False(beam.Visible);

        // How the canvas is shown in the field decides it: shown 164 further left, the rectangle is off it; and shown
        // a quarter the size, as a field shows it, it is on a field a quarter the size.
        Expect.True(followed.Follow(light, picture, Transform2D.Identity, new Rect2(0, 0, 200, 200), [], air, beams));
        Expect.False(followed.Follow(light, picture, new Transform2D(0, new Vector2(-164, 0)), new Rect2(0, 0, 200, 200), [], air, beams));
        Expect.False(beam.Visible);
        var quarter = new Transform2D(new Vector2(0.25f, 0), new Vector2(0, 0.25f), Vector2.Zero);
        Expect.True(followed.Follow(light, picture, quarter, new Rect2(0, 0, 10, 10), [], air, beams));
        Expect.False(followed.Follow(light, picture, quarter, new Rect2(0, 0, 9, 10), [], air, beams));
    });

    [Check]
    public void ALightHasARectangleOnlyInTheFieldsItReaches() => InTheTree(host =>
    {
        ImageTexture picture = Picture(64, 32);
        var light = new PointLight2D { Texture = picture };
        host.AddChild(light);
        var followed = new FieldLight();
        Func<LightFields.Kind, FieldBeam> beams = BeamsUnder(host);

        followed.Follow(light, picture, Transform2D.Identity, Field, [], Reaching(LightFields.Kind.Over, LightFields.Kind.Way), beams);
        Expect.True(followed.BeamIn(LightFields.Kind.Air) is null);
        Expect.True(followed.BeamIn(LightFields.Kind.Over)!.Visible);
        Expect.True(followed.BeamIn(LightFields.Kind.Way)!.Visible);

        // It reaches the air now and the rock no longer: its rectangle there rests.
        followed.Follow(light, picture, Transform2D.Identity, Field, [], Reaching(LightFields.Kind.Air), beams);
        Expect.True(followed.BeamIn(LightFields.Kind.Air)!.Visible);
        Expect.False(followed.BeamIn(LightFields.Kind.Over)!.Visible);
        Expect.False(followed.BeamIn(LightFields.Kind.Way)!.Visible);

        followed.Rest();
        Expect.False(followed.BeamIn(LightFields.Kind.Air)!.Visible);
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
        var followed = new FieldLight();
        Func<LightFields.Kind, FieldBeam> beams = BeamsUnder(host);
        bool[] air = Reaching(LightFields.Kind.Air);
        outlines.Changed += followed.ShadowsChanged;
        ShadowOutlines[] casting = [outlines];

        void Look()
        {
            outlines.Follow();
            followed.Follow(light, picture, Transform2D.Identity, Field, casting, air, beams);
        }

        Variant Read() => followed.BeamIn(LightFields.Kind.Air)!.Look.GetShaderParameter("row");

        Look();
        Expect.Equal(1, followed.RowsMade);
        Variant first = Read();
        Look();
        Expect.Equal(1, followed.RowsMade);

        // The rock is thrown aside, as a shake throws it: a second row. Back and aside again: each place has its row.
        rock.Position = new Vector2(3, 3);
        Look();
        Expect.Equal(2, followed.RowsMade);
        Variant second = Read();
        Expect.True(first.AsGodotObject() != second.AsGodotObject());
        rock.Position = Vector2.Zero;
        Look();
        Expect.True(first.AsGodotObject() == Read().AsGodotObject());
        rock.Position = new Vector2(3, 3);
        Look();
        Expect.True(second.AsGodotObject() == Read().AsGodotObject());
        Expect.Equal(2, followed.RowsMade);

        // A third place takes the row made longer ago; the light moving makes one too.
        rock.Position = new Vector2(6, 0);
        Look();
        Expect.Equal(3, followed.RowsMade);
        light.Position = new Vector2(1, 0);
        Look();
        Expect.Equal(4, followed.RowsMade);

        // An outline told again within its reach lets go of both rows; one told far from it of neither.
        outlines.Tell(0, [new ShadowOutlines.Line([new Vector2(25, -10), new Vector2(25, 10)], Closed: false, OccluderPolygon2D.CullModeEnum.Disabled, 1)]);
        Look();
        Expect.Equal(5, followed.RowsMade);
        outlines.Tell(1, [new ShadowOutlines.Line([new Vector2(5000, -10), new Vector2(5000, 10)], Closed: false, OccluderPolygon2D.CullModeEnum.Disabled, 1)]);
        Look();
        Expect.Equal(5, followed.RowsMade);

        // What casts within its reach hidden: made again, from nothing.
        rock.Visible = false;
        Look();
        Expect.Equal(6, followed.RowsMade);
    });

    [Check]
    public void ALightsRectanglesReadOneRowAndOneThatCastsNoShadowThereReadsNone() => InTheTree(host =>
    {
        // It casts on the rock and not on the air.
        ImageTexture picture = Picture(64, 64);
        var light = new PointLight2D { Texture = picture, ShadowEnabled = true, ShadowItemCullMask = 1 };
        host.AddChild(light);
        var followed = new FieldLight();
        followed.Follow(light, picture, Transform2D.Identity, Field, [], Reaching(LightFields.Kind.Air, LightFields.Kind.Over, LightFields.Kind.Way), BeamsUnder(host));

        Expect.Equal(1, followed.RowsMade);
        GodotObject over = followed.BeamIn(LightFields.Kind.Over)!.Look.GetShaderParameter("row").AsGodotObject();
        Expect.True(over is ImageTexture);
        Expect.True(over == followed.BeamIn(LightFields.Kind.Way)!.Look.GetShaderParameter("row").AsGodotObject());
        Expect.True(followed.BeamIn(LightFields.Kind.Air)!.Look.GetShaderParameter("row").VariantType == Variant.Type.Nil);
    });

    [Check]
    public void ALightThatCastsNoShadowOnAnythingItReachesMakesNoRow() => InTheTree(host =>
    {
        ImageTexture picture = Picture(64, 64);
        var light = new PointLight2D { Texture = picture, ShadowEnabled = true, ShadowItemCullMask = 1 };
        host.AddChild(light);
        var followed = new FieldLight();
        followed.Follow(light, picture, Transform2D.Identity, Field, [], Reaching(LightFields.Kind.Air), BeamsUnder(host));
        Expect.Equal(0, followed.RowsMade);
    });

    [Check]
    public void ALightsRectangleStandsAndTurnsAsTheLightDoes() => InTheTree(host =>
    {
        ImageTexture picture = Picture(64, 32);
        var light = new PointLight2D { Texture = picture, TextureScale = 2, Offset = new Vector2(5, -3), Position = new Vector2(100, 40), Rotation = Mathf.Pi / 2 };
        host.AddChild(light);
        var followed = new FieldLight();
        Func<LightFields.Kind, FieldBeam> beams = BeamsUnder(host);
        bool[] air = Reaching(LightFields.Kind.Air);
        followed.Follow(light, picture, Transform2D.Identity, Field, [], air, beams);
        FieldBeam beam = followed.BeamIn(LightFields.Kind.Air)!;

        Expect.True(beam.Visible);
        Expect.Equal(new Rect2(-59, -35, 128, 64), beam.Drawn);
        Expect.Equal(light.GlobalTransform, beam.Transform);

        // A quarter turn about the light: the rectangle's first corner, 59 left of the light and 35 above it, lies 35
        // right of it and 59 above.
        Vector2 corner = beam.Transform * beam.Drawn.Position;
        Expect.True(corner.DistanceTo(new Vector2(135, -19)) < 0.001f);

        // The light moves and its offset changes: so does the rectangle.
        light.Position = new Vector2(-20, 7);
        light.Offset = Vector2.Zero;
        followed.Follow(light, picture, Transform2D.Identity, Field, [], air, beams);
        Expect.Equal(new Rect2(-64, -32, 128, 64), beam.Drawn);
        Expect.Equal(light.GlobalTransform, beam.Transform);

        followed.Rest();
        Expect.False(beam.Visible);
    });

    [Check]
    public void ALightsEnergyIsNotInWhatItsRectangleDraws() => InTheTree(host =>
    {
        ImageTexture picture = Picture(64, 32);
        var light = new PointLight2D { Texture = picture, Color = new Color(0.5f, 0.25f, 1f), Energy = 1 };
        host.AddChild(light);
        var followed = new FieldLight();
        Func<LightFields.Kind, FieldBeam> beams = BeamsUnder(host);
        bool[] rock = Reaching(LightFields.Kind.Over);
        followed.Follow(light, picture, Transform2D.Identity, Field, [], rock, beams);
        FieldBeam beam = followed.BeamIn(LightFields.Kind.Over)!;
        Rect2 drawn = beam.Drawn;
        Transform2D at = beam.Transform;
        Expect.Equal(new Vector3(0.5f, 0.25f, 1f), beam.Look.GetShaderParameter("light_colour").AsVector3());

        light.Energy = 7;
        followed.Follow(light, picture, Transform2D.Identity, Field, [], rock, beams);
        Expect.Equal(new Vector3(0.5f, 0.25f, 1f), beam.Look.GetShaderParameter("light_colour").AsVector3());
        Expect.Equal(drawn, beam.Drawn);
        Expect.Equal(at, beam.Transform);

        // Its colour is.
        light.Color = new Color(1f, 0f, 0f);
        followed.Follow(light, picture, Transform2D.Identity, Field, [], rock, beams);
        Expect.Equal(new Vector3(1f, 0f, 0f), beam.Look.GetShaderParameter("light_colour").AsVector3());
    });

    [Check]
    public void ALightsRectangleIsToldWhereTheLightStandsInTheFieldAndHowHighOverTheCanvas() => InTheTree(host =>
    {
        ImageTexture picture = Picture(64, 32);
        var light = new PointLight2D { Texture = picture, Position = new Vector2(100, 40), Height = 30 };
        host.AddChild(light);
        var followed = new FieldLight();

        // The canvas shown a quarter the size and 8 of the field's pixels to the right: the light stands at 33, 10
        // there, and one of the field's pixels spans four of the canvas's.
        var quarter = new Transform2D(new Vector2(0.25f, 0), new Vector2(0, 0.25f), new Vector2(8, 0));
        followed.Follow(light, picture, quarter, Field, [], Reaching(LightFields.Kind.Way), BeamsUnder(host));
        ShaderMaterial look = followed.BeamIn(LightFields.Kind.Way)!.Look;
        Expect.Equal(new Vector2(33, 10), look.GetShaderParameter("light_at").AsVector2());
        Expect.Equal(4f, look.GetShaderParameter("to_canvas").AsSingle());
        Expect.Equal(30f, look.GetShaderParameter("height").AsSingle());
    });

    [Check]
    public void ALightWhosePictureIsAPieceOfAnotherThrows() => InTheTree(host =>
    {
        var piece = new AtlasTexture { Atlas = Picture(64, 64), Region = new Rect2(0, 0, 32, 32) };
        var light = new PointLight2D { Texture = piece };
        host.AddChild(light);
        var followed = new FieldLight();
        Expect.Throws<InvalidOperationException>(() => followed.Follow(light, piece, Transform2D.Identity, Field, [], Reaching(LightFields.Kind.Air), BeamsUnder(host)));
    });

    [Check]
    public void ALightsShadowIsReadWithItsFiltersTapsAndNotAtAllWhereItCastsNoneThere()
    {
        var light = new PointLight2D { ShadowEnabled = false, ShadowItemCullMask = AirLight.Mask | 1 };
        try
        {
            Expect.Equal(0, FieldBeam.TapsOf(light, AirLight.Mask));
            light.ShadowEnabled = true;
            light.ShadowFilter = Light2D.ShadowFilterEnum.None;
            Expect.Equal(1, FieldBeam.TapsOf(light, AirLight.Mask));
            light.ShadowFilter = Light2D.ShadowFilterEnum.Pcf5;
            Expect.Equal(5, FieldBeam.TapsOf(light, AirLight.Mask));
            light.ShadowFilter = Light2D.ShadowFilterEnum.Pcf13;
            Expect.Equal(13, FieldBeam.TapsOf(light, AirLight.Mask));
            Expect.Equal(13, FieldBeam.TapsOf(light, BehindFront.Lit));

            // The air's bit is not among what it casts shadows for: none on the air, whatever its filter; on the rock still.
            light.ShadowItemCullMask = 1 | 8;
            Expect.Equal(0, FieldBeam.TapsOf(light, AirLight.Mask));
            Expect.Equal(13, FieldBeam.TapsOf(light, BehindFront.Lit));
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
        ShadowRow.Weigh(row, [new ShadowOutlines.Length(new Vector2(50, -20), new Vector2(50, 20), OccluderPolygon2D.CullModeEnum.Disabled, 1)], Transform2D.Identity, 0.1, 100);
        Expect.Equal(1f, row[153]);
        Expect.True(Math.Abs(row[154] - 0.5f) < 1e-6f);
        Expect.True(Math.Abs(row[256] - 0.5f) < 1e-6f);
        Expect.True(Math.Abs(row[357] - 0.5f) < 1e-6f);
        Expect.Equal(1f, row[358]);
        for (int texel = 512; texel < 2048; texel++)
            Expect.Equal(1f, row[texel]);

        // The nearer of two is held, and one past the far distance is not.
        ShadowRow.Weigh(row, [new ShadowOutlines.Length(new Vector2(25, -1), new Vector2(25, 1), OccluderPolygon2D.CullModeEnum.Disabled, 1),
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
        ShadowRow.Weigh(row, [new ShadowOutlines.Length(new Vector2(50, -20), new Vector2(50, 20), OccluderPolygon2D.CullModeEnum.Disabled, 1)], Transform2D.Identity, 0.1, 100);
        ShadowRow.Weigh(moved, [new ShadowOutlines.Length(new Vector2(0, -20), new Vector2(0, 20), OccluderPolygon2D.CullModeEnum.Disabled, 1)], new Transform2D(0, new Vector2(50, 0)), 0.1, 100);
        for (int texel = 0; texel < 2048; texel++)
            Expect.Equal(row[texel], moved[texel]);
    }

    [Check]
    public void AnOutlineCulledOnOneSideCastsFromTheOtherAlone()
    {
        var down = new ShadowOutlines.Length(new Vector2(50, -20), new Vector2(50, 20), OccluderPolygon2D.CullModeEnum.Clockwise, 1);
        float[] row = Row(2048);
        ShadowRow.Weigh(row, [down], Transform2D.Identity, 0.1, 100);
        Expect.Equal(1f, row[256]);
        ShadowRow.Weigh(row, [down with { Cull = OccluderPolygon2D.CullModeEnum.CounterClockwise }], Transform2D.Identity, 0.1, 100);
        Expect.True(Math.Abs(row[256] - 0.5f) < 1e-6f);

        // The same wall wound the other way: the other of the two casts.
        var up = new ShadowOutlines.Length(new Vector2(50, 20), new Vector2(50, -20), OccluderPolygon2D.CullModeEnum.CounterClockwise, 1);
        row = Row(2048);
        ShadowRow.Weigh(row, [up], Transform2D.Identity, 0.1, 100);
        Expect.Equal(1f, row[256]);
        ShadowRow.Weigh(row, [up with { Cull = OccluderPolygon2D.CullModeEnum.Clockwise }], Transform2D.Identity, 0.1, 100);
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
