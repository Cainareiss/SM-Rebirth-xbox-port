using Engine.Input;

namespace Game.Menus;

/// <summary>
/// One row of a page of the options menu (<see cref="OptionsMenuMode"/>): its name, what it now shows, what a step one way
/// or the other does to it, whether it is held as it is for now, the page it opens by its name, what confirming it does
/// alone, the action whose button it takes, on the Mapping page, whether it is a sub-item of the row above it, whether the
/// picture of the game shows blasts going off while it is chosen (#4452); whether it is on, for a row that is on or off;
/// how full it is, from none to one, for a row that is a level; the group it stands in on a page of groups (#4692);
/// whether it is the row a page is left by; and the glyphs of the message lettering shown in a line under its setting
/// where it has them, in the room before the next row.
/// </summary>
public sealed record OptionsRow(
    string Name, Func<string> Shows, Action<int>? Changes = null, Func<bool>? Locked = null, string? Opens = null,
    Action? OnConfirm = null, GameAction? Binds = null, bool Sub = false, bool Blasts = false, Func<bool>? IsOn = null,
    Func<float>? Level = null, string? Group = null, bool Leaves = false, Func<IReadOnlyList<string>>? Glyphs = null)
{
    /// <summary>The mark after the name of a row that opens a page of its own, so that it reads as one: a glyph the game's fonts have for it.</summary>
    public const string OpensMark = ">";

    /// <summary>The row's name as the menu shows it: with <see cref="OpensMark"/> after it where the row opens a page.</summary>
    public string ShownName => Opens is null ? Name : $"{Name} {OpensMark}";

    /// <summary>Whether the row is a setting stepped one way or the other, as left and right step it, and the wheel (#4627).</summary>
    public bool Steps => Changes is not null && Binds is null && !Leaves && Opens is null && OnConfirm is null;
}

/// <summary>
/// One page of the options menu: its name, by which rows open it and pages are opened from it (the name of its heading's
/// words in the game's text), its heading as shown, its rows, the page it is opened from by its name (none for the first), where a list of
/// its rows stands its settings across (the look's own place where none is given, each a letter after its own row's name
/// where they follow the names), whether it shows the picture of the
/// game beneath its rows where there is one, and a line shown under its heading and one at its foot, where it has them;
/// words shown above its rows, as many lines as they take, and the name of the row it is left by, where it has them; and
/// the row the cursor stands on as it is opened, the first where it gives none; and where a list of its rows stands their
/// names across, where they need more room than the look's own place leaves them (the Filter page's presets, #4927).
/// </summary>
public sealed record OptionsPage(
    string Name, string Heading, OptionsRow[] Rows, string? Within = null, int? Values = null, bool Previews = false, string? Subheading = null,
    string? Footnote = null, string? Notice = null, string? LeftBy = null, bool ValuesFollowNames = false, Func<int>? OpensAt = null,
    int? Names = null);

/// <summary>
/// The look a page of the options menu is drawn in: the menu decides what is on a page and what the player's presses do,
/// and its look how the page shows (<see cref="ListedOptionsLook"/>, <see cref="PauseOptionsLook"/>).
/// </summary>
public interface IOptionsLook
{
    /// <summary>Lays out <paramref name="page"/> with <paramref name="rows"/>, its rows and the row it is left by, the cursor on <paramref name="row"/>.</summary>
    void Show(OptionsPage page, IReadOnlyList<OptionsRow> rows, int row);

    /// <summary>Shows each row's setting as it now stands, and whether it is held.</summary>
    void ShowValues();

    /// <summary>Puts the cursor on <paramref name="row"/>.</summary>
    void Choose(int row);

    /// <summary>Plays one update of the look, with <paramref name="row"/> chosen.</summary>
    void Step(int row);

    /// <summary>The row the pointer stands on, of those that show, if any (#4627).</summary>
    int? RowAt(Pointer pointer);

    /// <summary>Whether the page has more rows than show at once, so that it moves through them as the cursor does.</summary>
    bool Scrolls { get; }

    /// <summary>Flashes <paramref name="row"/>, a tap's showing that it was taken (#4838).</summary>
    void Flash(int row);
}
