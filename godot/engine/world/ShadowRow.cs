using Godot;

namespace Engine.World;

/// <summary>
/// One light's row of shadow distances for the light's fields (<see cref="FieldLight"/>, #4737), laid out as a row of Godot's
/// own shadow atlas is: four quarters of <c>rendering/2d/shadow_atlas/size</c> / 4 texels, each texel holding the
/// distance along its quarter's axis, as a share of the light's far distance, to the nearest outline its middle looks
/// along (Godot 4.7.2: rasterizer_canvas_gles3.cpp, light_update_shadow; canvas_occlusion.glsl), or the far distance
/// itself where it looks at none, as Godot's row is cleared to. It is made on the CPU from the outlines within the
/// light's far distance (<see cref="ShadowOutlines"/>) and sent to a texture; nothing is read back. Made as Godot makes
/// its own, to the texel: the air's light drawn with it the display's size was Godot's within 1 of 255 (#4737, step 4a).
/// Presentation alone: nothing of play reads it.
/// </summary>
internal sealed class ShadowRow
{
    /// <summary>How many texels a row holds: Godot's own, four whole quarters.</summary>
    internal static readonly int Width = WidthSet();

    private static int WidthSet()
    {
        int width = (int)ProjectSettings.GetSetting("rendering/2d/shadow_atlas/size");
        if (width < 4 || width % 4 != 0)
            throw new InvalidOperationException($"rendering/2d/shadow_atlas/size is {width}: a row of shadow distances has no four whole quarters.");
        return width;
    }

    private readonly float[] _depths = new float[Width];
    private readonly byte[] _bytes = new byte[Width * sizeof(float)];
    private readonly List<ShadowOutlines.Length> _near = [];
    private Image? _picture;

    /// <summary>The row as a texture, one float a texel; none before it is first made.</summary>
    internal ImageTexture? Texture { get; private set; }

    /// <summary>The rectangle of the canvas whose outlines it was last made from: about its light, its far distance each way.</summary>
    internal Rect2 Reached { get; private set; }

    /// <summary>
    /// Godot's far distance of a light whose rectangle is <paramref name="size"/> pixels: its diagonal and a tenth more
    /// (renderer_viewport.cpp).
    /// </summary>
    internal static float Far(Vector2 size) => size.Length() * 1.1f;

    /// <summary>
    /// The rectangle of the canvas a row is made from, for a light that stands at <paramref name="light"/> and whose
    /// rectangle is <paramref name="size"/> pixels: about the light, its far distance each way. A texel holds the
    /// nearest outline its middle looks along out to the far distance, and a pixel reads its own texel's neighbours with
    /// it: so every outline within the far distance along either axis is weighed, not those within the light's
    /// rectangle alone.
    /// </summary>
    internal static Rect2 Reach(Transform2D light, Vector2 size)
    {
        float far = Far(size);
        return light * new Rect2(-far, -far, 2 * far, 2 * far);
    }

    /// <summary>
    /// Makes it for a light that stands at <paramref name="light"/> on the canvas, whose rectangle is
    /// <paramref name="size"/> pixels and which casts shadows for <paramref name="mask"/>, from every outline of
    /// <paramref name="casting"/> that is shown, casts for that mask and lies within the light's far distance; the
    /// canvas shown on the display by <paramref name="toDisplay"/>. Then sends it to its texture.
    /// </summary>
    internal void Make(Transform2D light, Transform2D toDisplay, Vector2 size, int mask, IReadOnlyList<ShadowOutlines> casting)
    {
        float radius = size.Length(), far = Far(size);
        Array.Fill(_depths, far);
        Reached = Reach(light, size);

        // Godot's own matrices, worked out as it works them out, in single floats: the light's on the display turned
        // about, by the occluder's on the display (renderer_viewport.cpp; rasterizer_canvas_gles3.cpp).
        Transform2D toLight = (toDisplay * light).AffineInverse();
        foreach (ShadowOutlines outlines in casting)
        {
            if (!outlines.Shown)
                continue;
            _near.Clear();
            outlines.Near(Reached, mask, _near);
            if (_near.Count > 0)
                Weigh(_depths, _near, toLight * (toDisplay * outlines.At), radius / 1000.0, far);
        }

        Buffer.BlockCopy(_depths, 0, _bytes, 0, _bytes.Length);
        if (Texture is null || _picture is null)
        {
            _picture = Image.CreateFromData(Width, 1, false, Image.Format.Rf, _bytes);
            Texture = ImageTexture.CreateFromImage(_picture);
        }
        else
        {
            _picture.SetData(Width, 1, false, Image.Format.Rf, _bytes);
            Texture.Update(_picture);
        }
    }

    /// <summary>
    /// Lowers each texel of <paramref name="row"/> to the nearest of <paramref name="lengths"/> its middle looks
    /// along, as a share of <paramref name="far"/>; <paramref name="model"/> puts a length's ends in the light's own
    /// space, and nothing nearer than <paramref name="near"/> (Godot's: a thousandth of the light's diagonal) or farther
    /// than <paramref name="far"/> is held. A length is filled as a GPU fills the triangles Godot draws for it: each
    /// end's place in the quarter snapped to 1/256 of a texel, a texel filled when its middle is at or past the left
    /// end and before the right, its distance worked out between the two snapped ends.
    /// </summary>
    internal static void Weigh(float[] row, IReadOnlyList<ShadowOutlines.Length> lengths, Transform2D model, double near, float far)
    {
        int quarter = row.Length / 4;
        foreach (ShadowOutlines.Length length in lengths)
        {
            Vector2 a = length.From, b = length.To;

            // The shader's own sum (canvas_occlusion.glsl): the corner by the matrix's row, single floats.
            float ax = a.X * model.X.X + a.Y * model.Y.X + model.Origin.X, ay = a.X * model.X.Y + a.Y * model.Y.Y + model.Origin.Y;
            float bx = b.X * model.X.X + b.Y * model.Y.X + model.Origin.X, by = b.X * model.X.Y + b.Y * model.Y.Y + model.Origin.Y;
            for (int q = 0; q < 4; q++)
            {
                // The quarter's axis (the distance held) and what the slope is measured across it by.
                (double da, double sa, double db, double sb) = q switch
                {
                    0 => (ax, ay, bx, by),
                    1 => (ay, -ax, by, -bx),
                    2 => (-ax, -ay, -bx, -by),
                    _ => (-ay, ax, -by, bx),
                };
                if (da < near && db < near)
                    continue;
                if (da < near)
                {
                    sa += (near - da) / (db - da) * (sb - sa);
                    da = near;
                }
                else if (db < near)
                {
                    sb += (near - db) / (da - db) * (sa - sb);
                    db = near;
                }

                // Each end's place across the row, in texels, as OpenGL places it in the quarter's part of the row (half
                // the part's width by the slope, and the part's middle; single floats); an end outside the quarter is cut
                // at its edge.
                int from = q * quarter;
                double xa = (float)((float)sa / (float)da * (quarter / 2f) + (from + quarter / 2f)), xb = (float)((float)sb / (float)db * (quarter / 2f) + (from + quarter / 2f));
                if ((xa <= from && xb <= from) || (xa >= from + quarter && xb >= from + quarter))
                    continue;
                Cut(ref xa, ref da, ref sa, db, sb, from, quarter);
                Cut(ref xb, ref db, ref sb, da, sa, from, quarter);

                // To 1/256 of a texel, a place half way between two going to the even one.
                xa = Math.Round(xa * 256, MidpointRounding.ToEven) / 256;
                xb = Math.Round(xb * 256, MidpointRounding.ToEven) / 256;

                // Seen from the light, a length whose second end lies further across the quarter faces it as OpenGL
                // counts a front; a polygon culled clockwise drops those, one culled counter-clockwise the others.
                if (xa == xb || (length.Cull == OccluderPolygon2D.CullModeEnum.Clockwise && xb > xa) || (length.Cull == OccluderPolygon2D.CullModeEnum.CounterClockwise && xb < xa))
                    continue;
                double left = Math.Min(xa, xb), right = Math.Max(xa, xb);
                int first = Math.Max((int)Math.Ceiling(left - 0.5), from), last = Math.Min((int)Math.Ceiling(right - 0.5) - 1, from + quarter - 1);
                for (int texel = first; texel <= last; texel++)
                {
                    // Between the two ends the distance's inverse runs evenly across the quarter.
                    double share = (texel + 0.5 - xa) / (xb - xa);
                    double depth = 1 / ((1 - share) / da + share / db);
                    if (depth < near || depth > far)
                        continue;
                    float held = (float)(depth / far);
                    if (held < row[texel])
                        row[texel] = held;
                }
            }
        }
    }

    /// <summary>An end outside its quarter (its place <paramref name="x"/> before the quarter's first texel or past its last) moved along its length to the quarter's edge.</summary>
    private static void Cut(ref double x, ref double d, ref double s, double otherD, double otherS, int from, int quarter)
    {
        if (x >= from && x <= from + quarter)
            return;

        // On the edge the slope is -1 or 1: s = edge × d.
        double edge = x < from ? -1 : 1;
        double along = (edge * d - s) / (otherS - s - edge * (otherD - d));
        (d, s) = (d + along * (otherD - d), s + along * (otherS - s));
        x = x < from ? from : from + quarter;
    }
}
