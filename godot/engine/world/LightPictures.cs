using Godot;

namespace Engine.World;

/// <summary>
/// The shapes a light can be cast in, made once and shared (the experiment of #3999): a soft round glow, and a cone
/// thrown forward from a point, as a lamp or a visor casts it. Each is white, its strength falling off smoothly to
/// nothing at its edge; a light gives it its colour.
/// </summary>
public static class LightPictures
{
    private static ImageTexture? _round;
    private static readonly Dictionary<float, FittedPicture> Cones = [];
    private static readonly Dictionary<float, FittedPicture> Wedges = [];

    /// <summary>A round glow 256 pixels across, brightest at its middle.</summary>
    public static ImageTexture Round => _round ??= ImageTexture.CreateFromImage(Draw(256, 256, (x, y) =>
    {
        float apart = new Vector2(x - 127.5f, y - 127.5f).Length() / 128f;
        return Falloff(apart);
    }));

    /// <summary>
    /// A cone 256 pixels long thrown rightward from its point, <paramref name="across"/> degrees wide, brightest along
    /// its middle and near its point, drawn whole (<see cref="DrawCone"/>) and fitted to what of it is lit: a light
    /// casting it stands where the cone starts, and casts its shadows from there; a light turned turns it about its
    /// point. One is made for each width asked for, and kept.
    /// </summary>
    public static FittedPicture Cone(float across)
    {
        if (!Cones.TryGetValue(across, out FittedPicture? cone))
            Cones[across] = cone = AboutPoint(DrawCone(across), $"A cone {across} degrees wide");
        return cone;
    }

    /// <summary>
    /// A wedge 256 pixels long thrown rightward from its point, <paramref name="across"/> degrees wide, as bright
    /// everywhere within it as at its middle, its sides sharp but for a pixel's softening and its end sharp: a beam
    /// drawn as one even wedge of light, as a searchlight's, drawn whole (<see cref="DrawWedge"/>) and fitted to what
    /// of it is lit, its point where a cone's is. One is made for each width asked for, and kept.
    /// </summary>
    public static FittedPicture Wedge(float across)
    {
        if (!Wedges.TryGetValue(across, out FittedPicture? wedge))
            Wedges[across] = wedge = AboutPoint(DrawWedge(across), $"A wedge {across} degrees wide");
        return wedge;
    }

    /// <summary>
    /// Where a cone's or a wedge's point lies in the 512 by 512 picture it is drawn whole in: its middle, so the
    /// picture's left half is empty.
    /// </summary>
    public static readonly Vector2 Point = new(256, 256);

    /// <summary>A cone as <see cref="Cone"/> fits it, drawn whole in a picture 512 pixels square about its point.</summary>
    public static Image DrawCone(float across) =>
        Draw(512, 512, (x, y) => ConeAt(x + 0.5f - Point.X, y + 0.5f - Point.Y, Mathf.DegToRad(across / 2)));

    /// <summary>A wedge as <see cref="Wedge"/> fits it, drawn whole in a picture 512 pixels square about its point.</summary>
    public static Image DrawWedge(float across)
    {
        float half = Mathf.DegToRad(across / 2);
        return Draw(512, 512, (x, y) =>
        {
            float ahead = x + 0.5f - Point.X, aside = y + 0.5f - Point.Y;
            if (ahead <= 0 || new Vector2(ahead, aside).Length() > 256f)
                return 0;
            // How far inside its side the place lies, in pixels, out to one: the side softened by a pixel.
            float inside = (half - Mathf.Abs(Mathf.Atan2(aside, ahead))) * new Vector2(ahead, aside).Length();
            return Math.Clamp(inside + 0.5f, 0f, 1f);
        });
    }

    /// <summary>
    /// <paramref name="whole"/> cut to the smallest rectangle that holds every pixel of it that is not exactly black
    /// (a pixel lights nothing where it is black: a light's pictures are added), grown by a pixel on each side where
    /// the picture has room, so the light's filtering still fades its edge to black where it did; or null where every
    /// pixel of it is black. Godot pays for every pixel of a light's picture that falls on what it lights, black or not,
    /// and casts its shadows over all of it (#4714). <paramref name="point"/> is where the light stands in the whole
    /// picture (<see cref="FittedPicture.HoldsPoint"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">The picture is not held as 8-bit colours with their alpha.</exception>
    public static FittedPicture? Fitted(Image whole, Vector2 point)
    {
        ArgumentNullException.ThrowIfNull(whole);
        if (whole.GetFormat() != Image.Format.Rgba8)
            throw new InvalidOperationException($"A light's picture to fit is held as {whole.GetFormat()}, not {Image.Format.Rgba8}.");
        int width = whole.GetWidth(), height = whole.GetHeight();
        byte[] pixels = whole.GetData();
        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = (y * width + x) * 4;
                if (pixels[at] == 0 && pixels[at + 1] == 0 && pixels[at + 2] == 0)
                    continue;
                (left, right) = (Math.Min(left, x), Math.Max(right, x));
                (top, bottom) = (Math.Min(top, y), Math.Max(bottom, y));
            }
        }

        if (right < 0)
            return null;
        (left, top) = (Math.Max(0, left - 1), Math.Max(0, top - 1));
        (right, bottom) = (Math.Min(width - 1, right + 1), Math.Min(height - 1, bottom + 1));
        var within = new Rect2I(left, top, right - left + 1, bottom - top + 1);
        return new FittedPicture(whole.GetRegion(within), within, point);
    }

    /// <summary>
    /// A cone or a wedge drawn whole, fitted about its <see cref="Point"/>, which must lie within what is kept: a light
    /// casting one casts shadows, from where it stands out across its picture, and takes only what lies across that.
    /// </summary>
    /// <exception cref="InvalidOperationException">It lights nothing, or its point lies outside what of it is kept.</exception>
    private static FittedPicture AboutPoint(Image whole, string named)
    {
        FittedPicture fitted = Fitted(whole, Point) ?? throw new InvalidOperationException($"{named} lights nothing.");
        if (!fitted.HoldsPoint)
            throw new InvalidOperationException($"{named} keeps {fitted.Within} of its picture, which leaves out its point {Point}: it would cast its shadows from outside its picture.");
        return fitted;
    }

    /// <summary>
    /// Hands <paramref name="light"/> <paramref name="picture"/> at <paramref name="scale"/>, placed so each of its
    /// pixels falls where it fell in the whole picture about the light's point: the light stays where it stands, and
    /// its picture is moved by its <see cref="Light2D.Offset"/>, which Godot does not scale by the picture's
    /// (<see cref="FittedPicture.MiddleFromPoint"/> × <paramref name="scale"/>). A light's place and height shape how it
    /// falls on rock (<see cref="TerrainLight"/>), so its picture is the one thing moved.
    /// </summary>
    public static void Cast(PointLight2D light, FittedPicture picture, float scale)
    {
        ArgumentNullException.ThrowIfNull(light);
        ArgumentNullException.ThrowIfNull(picture);
        light.Texture = picture.Texture;
        light.TextureScale = scale;
        light.Offset = picture.MiddleFromPoint * scale;
    }

    /// <summary>A cone's strength at a place ahead of its point and across from its middle line, for a cone <paramref name="half"/> to each side.</summary>
    private static float ConeAt(float ahead, float aside, float half)
    {
        if (ahead <= 0)
            return 0;
        float along = new Vector2(ahead, aside).Length() / 256f;
        float across = Mathf.Abs(Mathf.Atan2(aside, ahead)) / half;
        return across >= 1 ? 0 : Falloff(along) * Falloff(across);
    }

    /// <summary>A strength from one at nothing apart to none at one apart, smooth at both ends.</summary>
    private static float Falloff(float apart) => apart >= 1 ? 0 : (1 - apart) * (1 - apart) * (1 + 2 * apart) * (1 - apart * 0.25f);

    private static Image Draw(int width, int height, Func<int, int, float> strength)
    {
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float s = Math.Clamp(strength(x, y), 0f, 1f);
                image.SetPixel(x, y, new Color(s, s, s, s));
            }
        }

        return image;
    }
}

/// <summary>
/// A light's picture cut to what of it is lit (<see cref="LightPictures.Fitted"/>, #4714): its pixels (<see cref="Picture"/>),
/// where in the whole picture they were cut from (<see cref="Within"/>), and where the light stands in the whole picture
/// (<see cref="Point"/>). <see cref="LightPictures.Cast"/> hands it to a light.
/// </summary>
public sealed class FittedPicture
{
    public FittedPicture(Image picture, Rect2I within, Vector2 point)
    {
        Picture = picture;
        Within = within;
        Point = point;
        Texture = ImageTexture.CreateFromImage(picture);
    }

    /// <summary>The pixels kept, as they were in the whole picture.</summary>
    public Image Picture { get; }

    /// <summary>Where in the whole picture <see cref="Picture"/> was cut from.</summary>
    public Rect2I Within { get; }

    /// <summary>Where the light stands in the whole picture.</summary>
    public Vector2 Point { get; }

    /// <summary>The picture as a light is handed it.</summary>
    public ImageTexture Texture { get; }

    /// <summary>
    /// Whether the light's point lies within what was kept or on its edge. Godot casts a light's shadows from where it
    /// stands out across its picture, so a light that casts shadows must; one that casts none, as a heat glow's, need not.
    /// </summary>
    public bool HoldsPoint => Point.X >= Within.Position.X && Point.X <= Within.End.X && Point.Y >= Within.Position.Y && Point.Y <= Within.End.Y;

    /// <summary>How far the middle of what was kept lies from the light's point, in the whole picture's pixels.</summary>
    public Vector2 MiddleFromPoint => Within.Position + (Vector2)Within.Size / 2 - Point;
}
