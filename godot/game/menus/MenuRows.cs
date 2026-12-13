using Engine.Input;
using Engine.Shared;
using Engine.Ui;
using Godot;

namespace Game.Menus;

/// <summary>
/// The rows of a page of the Godot game's own menus, top to bottom, in the cartridge's white lettering
/// (<see cref="OptionsMenuLook"/>): a page's main entries large, as the file select's SAMUS DATA, and an entry's sub-items
/// small under it, a character in, as its DATA CLEAR; each with what it is set to beside it, where the page has a column
/// for that. The rows stand a slot apart, as many as fit on the screen at once; a page with more shows the stretch of them
/// that holds the row chosen, moved on only as far as that takes. It says which row the pointer stands on (#4627), from
/// the same places it stands them in. It holds no settings and acts on nothing.
/// </summary>
public partial class MenuRows : Control
{
    /// <summary>One row: its name, and whether it is a sub-item of the row above it.</summary>
    /// <param name="Name">The row's name.</param>
    /// <param name="Sub">Whether it is a sub-item of the row above it.</param>
    /// <param name="AtFoot">
    /// Whether it stands at the foot of the page, in the last of its slots, apart from the rows above it, as the file
    /// select's EXIT does (#4849); only the last rows of a page that shows all of them at once do.
    /// </param>
    public readonly record struct Row(string Name, bool Sub = false, bool AtFoot = false);

    /// <summary>Where a page's first row's slot stands down, under its heading.</summary>
    public const int PageFirstRowY = 40;

    /// <summary>The line a page's slots stay above.</summary>
    private const int PageBottom = 216;

    /// <summary>How far apart the rows stand.</summary>
    public const int RowStep = 20;

    /// <summary>How tall a slot is: a large character's height, a small one standing in its middle.</summary>
    private const int SlotHeight = 16;

    /// <summary>How far left of a row's name the cursor stands, as the cartridge's options have it beside their rows.</summary>
    private const int CursorLeft = 8;

    /// <summary>How a greyed row's lettering is shown: at half its brightness.</summary>
    private static readonly Color GreyedOut = new(0.5f, 0.5f, 0.5f);

    private readonly Row[] _rows;
    private readonly int _nameX;
    private readonly Label[] _names;
    private readonly Label?[] _values;
    private readonly Values? _valuesAt;
    private readonly int _firstRowY;
    private readonly int _bottom;

    /// <summary>The first row shown.</summary>
    private int _top;

    /// <summary>
    /// The rows, their names standing across at <paramref name="nameX"/> (a sub-item's a character further), and what each
    /// is set to where <paramref name="values"/> stands it, or nothing where the page has no settings; the first row shown, its slot at
    /// <paramref name="firstRowY"/> down, under a page's heading unless another is given; the slots shown all above the
    /// line <paramref name="bottom"/>, the page's foot unless something stands below them.
    /// </summary>
    public MenuRows(IReadOnlyList<Row> rows, int nameX, Values? values, int firstRowY = PageFirstRowY, int bottom = PageBottom)
    {
        ArgumentNullException.ThrowIfNull(rows);
        _rows = [.. rows];
        _nameX = nameX;
        _valuesAt = values;
        _firstRowY = firstRowY;
        _bottom = bottom;
        _footFrom = Array.FindIndex(_rows, row => row.AtFoot) is var foot and >= 0 ? foot : _rows.Length;
        if (_rows.Skip(_footFrom).Any(row => !row.AtFoot) || (_footFrom < _rows.Length && _rows.Length > Fitting))
            throw new ArgumentException("Only the last rows of a page that shows all its rows at once stand at its foot.", nameof(rows));
        Name = "Rows";
        MouseFilter = MouseFilterEnum.Ignore;
        _names = new Label[_rows.Length];
        _values = new Label?[_rows.Length];
        for (int index = 0; index < _rows.Length; index++)
        {
            OptionsMenuLook.Lettering lettering = LetteringOf(index);
            _names[index] = OptionsMenuLook.Words($"Name{index + 1}", _rows[index].Name, lettering, NameXOf(index), 0);
            AddChild(_names[index]);
            if (values is not null)
            {
                _values[index] = OptionsMenuLook.Words($"Value{index + 1}", "", OptionsMenuLook.Lettering.Large, ValueXOf(index), 0);
                AddChild(_values[index]);
            }
        }

        Lay();
    }

    /// <summary>How many rows stand on the screen at once.</summary>
    private int Fitting => (_bottom - SlotHeight - _firstRowY) / RowStep + 1;

    /// <summary>Whether there are more rows than stand on the screen at once, so that the page moves through them.</summary>
    public bool Scrolls => _rows.Length > Fitting;

    /// <summary>
    /// The row shown that <paramref name="pointer"/> stands on, if any: across, from where the cursor stands beside its
    /// name to the end of its name or of what it is set to; down, its slot and half the room between it and the next
    /// either way, so that the rows meet.
    /// </summary>
    public int? RowAt(Pointer pointer)
    {
        ArgumentNullException.ThrowIfNull(pointer);
        if (!IsVisibleInTree() || pointer.On(this) is not { } at)
            return null;
        for (int row = _top; row < Math.Min(_rows.Length, _top + Fitting); row++)
        {
            if (RowArea(row).HasPoint(at))
                return row;
        }

        return null;
    }

    /// <summary>
    /// Where row <paramref name="row"/> stands, in the rows' own coordinates: across, from where the cursor stands beside
    /// its name to the end of its name or of what it is set to; down, its slot and half the room to the next either way.
    /// </summary>
    private Rect2 RowArea(int row)
    {
        float top = SlotY(row) - (RowStep - SlotHeight) / 2f;
        float left = NameXOf(row) - CursorLeft - OptionsMenuLook.CellWidth;
        float right = Math.Max(EndOf(_names[row]), _values[row] is { } value ? EndOf(value) : 0);
        return new Rect2(left, top, right - left, RowStep);

        static float EndOf(Label words) => words.Position.X + words.GetMinimumSize().X;
    }

    /// <summary>
    /// Flashes row <paramref name="row"/>, a tap's showing that it was taken (#4838): on what the rows stand on, so that
    /// the flash lasts out a page shown in their place.
    /// </summary>
    public void Flash(int row)
    {
        Rect2 area = RowArea(row);
        TapFlash.Over(GetParent(), area with { Position = area.Position + Position });
    }

    /// <summary>Where row <paramref name="row"/>'s setting begins across and the line under its slot down, in the rows' own coordinates.</summary>
    public Vector2I Under(int row) => new(ValueXOf(row), SlotY(row) + SlotHeight);

    /// <summary>Shows what row <paramref name="row"/> is set to.</summary>
    public void Show(int row, string value) =>
        OptionsMenuLook.Rewrite(_values[row] ?? throw new InvalidOperationException("These rows have no settings to show."), value);

    /// <summary>Shows row <paramref name="row"/> greyed out, its name and what it is set to, or not.</summary>
    public void Grey(int row, bool greyed)
    {
        Color shown = greyed ? GreyedOut : Colors.White;
        _names[row].Modulate = shown;
        if (_values[row] is { } value)
            value.Modulate = shown;
    }

    /// <summary>
    /// Brings row <paramref name="row"/> onto the screen, moving the rows shown no further than that takes, and says where
    /// the cursor stands beside it: in the middle of its slot, a character left of its name.
    /// </summary>
    public PixelPosition Choose(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _rows.Length);
        _top = Math.Clamp(_top, row - Fitting + 1, row);
        Lay();
        return PixelPosition.FromWhole(NameXOf(row) - CursorLeft, SlotY(row) + SlotHeight / 2);
    }

    /// <summary>Stands each row shown in its slot, and hides the others.</summary>
    private void Lay()
    {
        for (int index = 0; index < _rows.Length; index++)
        {
            bool shown = index >= _top && index < _top + Fitting;
            Stand(_names[index], LetteringOf(index), NameXOf(index), index, shown);
            if (_values[index] is { } value)
                Stand(value, OptionsMenuLook.Lettering.Large, ValueXOf(index), index, shown);
        }
    }

    /// <summary>Stands words in <paramref name="lettering"/> in row <paramref name="row"/>'s slot, in its middle, at <paramref name="x"/>.</summary>
    private void Stand(Label label, OptionsMenuLook.Lettering lettering, int x, int row, bool shown)
    {
        label.Visible = shown;
        label.Position = OptionsMenuLook.PlaceOf(lettering, x, SlotY(row) + (SlotHeight - OptionsMenuLook.CellHeight(lettering)) / 2);
    }

    /// <summary>The first of the rows that stand at the page's foot, or past the last row where none does.</summary>
    private readonly int _footFrom;

    /// <summary>Where row <paramref name="row"/>'s slot stands down the screen: the rows at the foot in the page's last slots.</summary>
    private int SlotY(int row) => _firstRowY + ((row >= _footFrom ? Fitting - (_rows.Length - row) : row) - _top) * RowStep;

    private OptionsMenuLook.Lettering LetteringOf(int row) => _rows[row].Sub ? OptionsMenuLook.Lettering.Small : OptionsMenuLook.Lettering.Large;

    private int NameXOf(int row) => _nameX + (_rows[row].Sub ? OptionsMenuLook.CellWidth : 0);

    /// <summary>Where row <paramref name="row"/>'s setting stands across: in the page's column, or a letter after its name.</summary>
    private int ValueXOf(int row) => _valuesAt switch
    {
        Column column => column.X,
        AfterNames => NameXOf(row) + (_rows[row].Name.Length + 1) * OptionsMenuLook.CellWidth,
        _ => throw new InvalidOperationException("A row has a setting and the page no place for it."),
    };

    /// <summary>Where the rows' settings stand across.</summary>
    public abstract record Values;

    /// <summary>All in one column, <paramref name="X"/> across.</summary>
    public sealed record Column(int X) : Values;

    /// <summary>Each a letter after its own row's name.</summary>
    public sealed record AfterNames : Values;
}
