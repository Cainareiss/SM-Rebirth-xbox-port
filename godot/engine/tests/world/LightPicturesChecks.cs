using Engine.World;
using Godot;

namespace Engine.Tests.World;

/// <summary>
/// A light's picture fitted to what of it is lit (#4714): nothing lit is lost, nothing cut was lit, and a light handed
/// it lays every pixel where the whole picture laid it. Checks run headless, where a texture keeps no pixels, so they
/// read the pictures the textures are made from.
/// </summary>
public sealed class LightPicturesChecks
{
    /// <summary>The visor's cone, as wide as <c>VisorLight</c> casts it.</summary>
    private const float VisorCone = 104;

    /// <summary>Each width the Morph Ball eye's wedge is cast at: one to four steps a side, of 360/256 of a degree.</summary>
    private static readonly float[] EyeWedges = [.. Enumerable.Range(1, 4).Select(steps => steps * 2 * 360f / 256)];

    [Check]
    public void TheVisorsConeKeepsEveryLitPixelWhereItWasAndCutsOnlyBlack() =>
        KeepsEveryLitPixelAndCutsOnlyBlack(LightPictures.DrawCone(VisorCone), LightPictures.Cone(VisorCone));

    [Check]
    public void TheEyesWedgeAtEachWidthKeepsEveryLitPixelWhereItWasAndCutsOnlyBlack()
    {
        foreach (float across in EyeWedges)
            KeepsEveryLitPixelAndCutsOnlyBlack(LightPictures.DrawWedge(across), LightPictures.Wedge(across));
    }

    [Check]
    public void TheConeAndEachWedgeHoldTheirPoint()
    {
        Expect.True(LightPictures.Cone(VisorCone).HoldsPoint);
        Expect.Equal(LightPictures.Point.X, (float)LightPictures.Cone(VisorCone).Within.Position.X + 1);
        foreach (float across in EyeWedges)
            Expect.True(LightPictures.Wedge(across).HoldsPoint);
    }

    [Check]
    public void ALightHandedTheConeAtEitherOfTheVisorsScalesIsMovedByItsMiddleFromThePointAtThatScale()
    {
        FittedPicture cone = LightPictures.Cone(VisorCone);
        Vector2 middle = cone.Within.Position + (Vector2)cone.Within.Size / 2;
        foreach (float scale in (float[])[1.7f, 1.36f])
        {
            var light = new PointLight2D();
            try
            {
                LightPictures.Cast(light, cone, scale);
                Expect.Equal((middle - LightPictures.Point) * scale, light.Offset);
                Expect.Equal(scale, light.TextureScale);
                Expect.True(light.Texture == cone.Texture);
            }
            finally
            {
                light.Free();
            }
        }
    }

    [Check]
    public void ASoftenedGlowLitInOneCornerKeepsEveryLitPixelAndItsLightLaysEachWhereItWas()
    {
        // A heat glow's softening as it is read back: the room's size, its alpha whole, its light in one corner.
        var softened = Image.CreateEmpty(768, 256, false, Image.Format.Rgba8);
        softened.Fill(new Color(0, 0, 0, 1));
        for (int y = 200; y < 256; y++)
        {
            for (int x = 700; x < 768; x++)
                softened.SetPixel(x, y, new Color((x - 699) / 69f, 0, (y - 199) / 57f, 1));
        }

        Vector2 point = new Vector2(768, 256) / 2;
        FittedPicture lit = LightPictures.Fitted(softened, point) ?? throw new InvalidOperationException("The softened glow lights nothing.");
        Expect.Equal(new Rect2I(699, 199, 69, 57), lit.Within);
        var light = new PointLight2D();
        try
        {
            LightPictures.Cast(light, lit, 1);
            // Godot lays a light's picture at its rectangle, the picture's size about the light, moved by its offset.
            Vector2 laid = -(Vector2)lit.Picture.GetSize() / 2 + light.Offset, wholeLaid = -new Vector2(768, 256) / 2;
            for (int y = 0; y < 256; y++)
            {
                for (int x = 0; x < 768; x++)
                {
                    Color seen = softened.GetPixel(x, y);
                    if (seen.R == 0 && seen.G == 0 && seen.B == 0)
                        continue;
                    var at = new Vector2I(x, y) - lit.Within.Position;
                    Expect.Equal(seen, lit.Picture.GetPixel(at.X, at.Y));
                    Expect.Equal(wholeLaid + new Vector2(x, y), laid + at);
                }
            }
        }
        finally
        {
            light.Free();
        }
    }

    [Check]
    public void ASoftenedGlowWithNothingLitIsNotFitted()
    {
        var softened = Image.CreateEmpty(768, 256, false, Image.Format.Rgba8);
        softened.Fill(new Color(0, 0, 0, 1));
        Expect.True(LightPictures.Fitted(softened, new Vector2(384, 128)) is null);
    }

    /// <summary>
    /// Every pixel of <paramref name="fitted"/> is the whole picture's pixel at the same place from the point, and
    /// every pixel of the whole picture outside what was kept is exactly black.
    /// </summary>
    private static void KeepsEveryLitPixelAndCutsOnlyBlack(Image whole, FittedPicture fitted)
    {
        Expect.Equal(whole.GetWidth() > fitted.Picture.GetWidth() || whole.GetHeight() > fitted.Picture.GetHeight(), true);
        byte[] kept = fitted.Picture.GetData(), all = whole.GetData();
        int width = whole.GetWidth(), keptWidth = fitted.Picture.GetWidth();
        for (int y = 0; y < whole.GetHeight(); y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = (y * width + x) * 4;
                if (fitted.Within.HasPoint(new Vector2I(x, y)))
                {
                    int keptAt = ((y - fitted.Within.Position.Y) * keptWidth + x - fitted.Within.Position.X) * 4;
                    for (int channel = 0; channel < 4; channel++)
                        Expect.Equal(all[at + channel], kept[keptAt + channel]);
                }
                else
                {
                    for (int channel = 0; channel < 4; channel++)
                        Expect.Equal((byte)0, all[at + channel]);
                }
            }
        }
    }
}
