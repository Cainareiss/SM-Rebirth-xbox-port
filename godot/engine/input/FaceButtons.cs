using Engine.Core;

namespace Engine.Input;

/// <summary>What a controller's face buttons are labelled: the letters or shapes printed on them, by family.</summary>
public enum FaceLabels
{
    /// <summary>
    /// Whichever the controller's name and this platform's reading of the buttons suggest (<see cref="FaceButtons.Resolve"/>):
    /// Xbox's or PlayStation's for a controller named as one; otherwise Nintendo's where Godot reads the buttons by their
    /// letters, as Android's handhelds are labelled, and Xbox's elsewhere. The default.
    /// </summary>
    Default,

    /// <summary>A at the bottom, B to the right, X to the left, Y at the top.</summary>
    Xbox,

    /// <summary>Xbox's, its glyphs in Xbox's colours: A green, B red, X blue, Y yellow.</summary>
    XboxColoured,

    /// <summary>A to the right, B at the bottom, X at the top, Y to the left, as on the SNES pad.</summary>
    Nintendo,

    /// <summary>Cross at the bottom, circle to the right, square to the left, triangle at the top.</summary>
    PlayStation,
}

/// <summary>
/// The face buttons of a controller as the game reads them: by where they lie, Godot's 0 at the bottom, 1 to the right,
/// 2 to the left and 3 at the top. Godot reads them so on a computer (by SDL), whatever is printed on them. On Android
/// it reads them by the system's key codes, which name a button by its letter: a pad labelled as Nintendo's, the
/// AYN Thor's and other handhelds' among them, reports its right button, its A, as Godot's 0, and so comes in mirrored.
/// Such a pad is read with its face buttons swapped back to where they lie (<see cref="FacedPad"/>) unless its name says
/// it is an Xbox or PlayStation controller, which Android reads by letters that lie where they are printed. What the
/// player says a pad is labelled (<see cref="FaceLabels"/>) decides which button the menus confirm on and which glyphs
/// show, never where a button lies: an AYN Thor said to be an Xbox controller confirms on its bottom button. A binding
/// takes a face button where it lies (<see cref="Options.FaceButton"/>); one made before #4896 named it by the number
/// Godot gives it, and is read so still (<see cref="Options.IsOldFaceButton"/>).
/// </summary>
public static class FaceButtons
{
    /// <summary>How many face buttons a controller has.</summary>
    public const int Count = 4;

    /// <summary>The glyphs of each family's face buttons, by where they lie: bottom, right, left, top.</summary>
    private static readonly Dictionary<FaceLabels, string[]> FaceGlyphs = new()
    {
        [FaceLabels.Xbox] = ["a", "b", "x", "y"],
        [FaceLabels.XboxColoured] = ["xbox_a", "xbox_b", "xbox_x", "xbox_y"],
        [FaceLabels.Nintendo] = ["b", "a", "y", "x"],
        [FaceLabels.PlayStation] = ["cross", "circle", "square", "triangle"],
    };

    /// <summary>Every family of labels, in the order the setting steps through them.</summary>
    public static IReadOnlyList<FaceLabels> All { get; } = Enum.GetValues<FaceLabels>();

    /// <summary>Whether Godot on this platform reads a controller's face buttons by their letters rather than where they lie.</summary>
    public static bool ReadByLetter => Godot.OS.HasFeature("android");

    /// <summary>
    /// The family <paramref name="labels"/> stands for on a controller named <paramref name="name"/>, where Godot reads
    /// face buttons by their letters (<paramref name="byLetter"/>) or not: a chosen family is itself; the default is
    /// Xbox's or PlayStation's for a controller whose name says it is one, else Nintendo's where buttons are read by
    /// letter, as the letters then say where A lies, and Xbox's where they are read by where they lie.
    /// </summary>
    public static FaceLabels Resolve(FaceLabels labels, bool byLetter, string name)
    {
        if (labels != FaceLabels.Default)
            return labels;
        if (name.Contains("xbox", StringComparison.OrdinalIgnoreCase))
            return FaceLabels.Xbox;
        if (name.Trim().Equals(SonysOwnName, StringComparison.OrdinalIgnoreCase)
            || PlayStationNames.Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase)))
            return FaceLabels.PlayStation;
        return byLetter ? FaceLabels.Nintendo : FaceLabels.Xbox;
    }

    /// <summary>
    /// What a PlayStation controller's name holds: its maker, Sony, or the console or pad by name. Sony's own pads may
    /// name themselves no more than <see cref="SonysOwnName"/>, which other makers' names hold too, so it is matched whole.
    /// </summary>
    private static readonly string[] PlayStationNames = ["sony", "playstation", "dualsense", "dualshock", "ps4", "ps5"];

    /// <summary>The whole name Sony's own pads may give, and no other maker's alone.</summary>
    private const string SonysOwnName = "Wireless Controller";

    /// <summary>
    /// Whether a pad named <paramref name="name"/> comes in mirrored where Godot reads face buttons by their letters
    /// (<paramref name="byLetter"/>): any not named as an Xbox or PlayStation controller, taken to be printed as
    /// Nintendo's, whose A and B, and X and Y, lie the other way round from the letters' standard places. What the player
    /// says it is labelled does not change it.
    /// </summary>
    public static bool Mirrored(bool byLetter, string name) => Resolve(FaceLabels.Default, byLetter, name) == FaceLabels.Nintendo;

    /// <summary>
    /// The button Godot gives for the face button that lies where <paramref name="button"/> does on a mirrored pad: the
    /// bottom and right ones swapped, and the left and top ones; any other button is itself.
    /// </summary>
    public static int Given(int button) => button switch
    {
        0 => 1,
        1 => 0,
        2 => 3,
        3 => 2,
        _ => button,
    };

    /// <summary>
    /// The controller button, where it lies, that gives the menus' <paramref name="action"/> on a controller labelled
    /// <paramref name="labels"/>: confirming on the button labelled A (cross), cancelling on the one labelled B
    /// (circle), so the menus follow the letters printed on the controller; none for any other action, which is read
    /// by its bindings. The menus' actions are not bound to a controller's buttons.
    /// </summary>
    public static string? MenuButton(GameAction action, FaceLabels labels)
    {
        bool nintendo = labels == FaceLabels.Nintendo;
        if (action == GameAction.Confirm)
            return Options.FaceButton(nintendo ? 1 : 0);
        if (action == GameAction.Cancel)
            return Options.FaceButton(nintendo ? 0 : 1);
        return null;
    }

    /// <summary>
    /// The name of the glyph a message draws for the controller button <paramref name="button"/>, where it lies, on a
    /// controller labelled <paramref name="labels"/>: the letter or shape printed on a face button; the cartridge's
    /// Select, L and R for Back and the shoulders, whatever the controller; none for any other.
    /// </summary>
    public static string? GlyphOf(FaceLabels labels, int button) => button switch
    {
        >= 0 and <= 3 => FaceGlyphs[labels][button],
        4 => "select",
        9 => "l",
        10 => "r",
        _ => null,
    };

    /// <summary>
    /// The glyphs of a controller labelled <paramref name="labels"/>'s face buttons in the order its family names them:
    /// A, B, X and Y, or cross, circle, square and triangle.
    /// </summary>
    public static IReadOnlyList<string> GlyphsOf(FaceLabels labels) =>
        [.. (labels == FaceLabels.Nintendo ? [1, 0, 3, 2] : new[] { 0, 1, 2, 3 }).Select(button => FaceGlyphs[labels][button])];

    /// <summary>The labels written <paramref name="name"/> in the options; the default for none or one the game does not know.</summary>
    public static FaceLabels Parse(string? name) => Enum.TryParse(name, ignoreCase: false, out FaceLabels labels) && Enum.IsDefined(labels) ? labels : FaceLabels.Default;

    /// <summary>The labels <paramref name="by"/> steps on from <paramref name="labels"/>, round from the last to the first.</summary>
    public static FaceLabels Step(FaceLabels labels, int by) => All[(((int)labels + by) % All.Count + All.Count) % All.Count];
}

/// <summary>A mirrored controller (<see cref="FaceButtons"/>) read with its face buttons where they lie.</summary>
public sealed class FacedPad(IPadState given) : IPadState
{
    /// <inheritdoc/>
    public bool IsPressed(int button) => given.IsPressed(FaceButtons.Given(button));

    /// <inheritdoc/>
    public float Axis(int axis) => given.Axis(axis);
}
