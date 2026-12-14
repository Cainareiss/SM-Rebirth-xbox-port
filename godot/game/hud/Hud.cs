using Engine.Actors;
using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Ui;
using Engine.World;
using Game.Data;
using Godot;

namespace Game;

/// <summary>
/// The strip across the top of the screen during play: Samus's energy tanks and energy, her missiles, super missiles
/// and power bombs, which of her selectable things is selected, whether her reserves refill by themselves, the map
/// around where she is, and, during an escape, the countdown. It shows; it changes none of them.
/// </summary>
/// <remarks>
/// Its data names its pictures and places. "template" is its background. "digits" and "ammo_digits" are ten pictures
/// each, nought to nine. "tank_full" and "tank_empty" are an energy tank, and "tank_places" where each of the
/// fourteen goes. "energy_at" is where the two digits of her energy go. "counters" gives, for "missiles",
/// "super_missiles" and "power_bombs", where its digits go ("x", "y"), how many "digits", and the "most_digits" it
/// widens to, a digit to the left, for a count that needs them. "max_counters" gives the same for the most she can
/// carry of each, VARIA's max ammo display (#3031), drawn in "max_digits" or, while it is what she has selected,
/// "selected_max_digits", ten pictures each. "icons" gives, for each of those three, "grapple_beam" and
/// "xray_scope", where it goes and its "picture" and "selected_picture".
/// "auto_reserve" gives where the reserves' sign goes and its "full" and "empty" pictures, and "cleared", shown
/// when she has reserves that do not refill by themselves. "minimap_at" is the top-left of the map, whose areas'
/// files are in "area_folder"; "minimap_backing" is the picture of a cell of it that shows nothing, which lies under
/// every cell, and is all that shows of the map in a room whose map is hidden. "timer" gives the countdown: its "label", the words written over it ("label_words"), the lettering of
/// its "figures", and where each lies from the countdown's place ("label_at", "minutes_at", "seconds_at",
/// "hundredths_at": the first of each pair of figures). Its child "Canvas" draws the pictures, its child "Timer" the
/// countdown's words and figures (#4829); its child "Minimap" is the map.
/// Its controls, which the pointer presses (#4627), are its parts: her energy's part of the strip pauses on the equipment
/// page, the map's part pauses as the pause button does, and each of her items' icons chooses that item.
/// </remarks>
public partial class Hud : GameHud
{
    private HudValues? _values;

    /// <summary>The values its data file gives it.</summary>
    public HudValues Values => _values ?? throw new InvalidOperationException($"{Name} has not read its data file.");

    /// <inheritdoc/>
    [Export(PropertyHint.File)]
    public string DataFile { get; set; } = "";

    private sealed record Counter(string Amount, Vector2I At, int Digits, int MostDigits);

    private sealed record Icon(string Selects, Vector2I At, string Picture, string SelectedPicture);

    /// <summary>How much energy a tank holds, how many tanks are shown, and how wide a digit is.</summary>
    private const int EnergyPerTank = 100, MostTanks = 14, DigitWidth = 8;

    /// <summary>How many cells of the map are shown, across and down, and how many updates its mark of where Samus is shows and hides for.</summary>
    private static readonly Vector2I MinimapCells = new(5, 3);

    private const int BlinkUpdates = 8;

    private readonly List<string> _digits = [];
    private readonly List<string> _ammoDigits = [];
    private readonly List<Vector2I> _tankPlaces = [];
    private readonly List<Counter> _counters = [];
    private readonly List<Counter> _maxCounters = [];
    private readonly List<string> _maxDigits = [];
    private readonly List<string> _selectedMaxDigits = [];
    private readonly List<Icon> _icons = [];
    private List<Rebirth.Values.PlacedWordsData> _timerLabelWords = [];
    private string _timerFigures = "";
    private Node2D? _timer;
    private Engine.Ui.PixelText? _minutes, _seconds, _hundredths;
    private string _template = "";

    /// <summary>How tall the HUD's strip at the top of the screen is, in pixels: its background's height.</summary>
    public int StripHeight => _template.Length == 0 ? 0 : _content?.LoadTexture(_template).GetHeight() ?? 0;
    private string _tankFull = "";
    private string _tankEmpty = "";
    private Vector2I _energyAt;
    private Vector2I _reserveAt;
    private string _reserveFull = "";
    private string _reserveEmpty = "";
    private string _reserveCleared = "";
    private Vector2I _minimapAt;
    private string _minimapBacking = "";
    private string _timerLabel = "";
    private Vector2I _timerLabelAt, _minutesAt, _secondsAt, _hundredthsAt;
    private ContentLibrary? _content;

    /// <summary>The strip's picture cut where its three parts begin, made the first time it is drawn.</summary>
    private (Texture2D Picture, int From)[]? _templateParts;

    /// <summary>The strip's controls (#4627): her energy's part of the strip, the map's, and each item's icon by the item.</summary>
    private readonly AreaControl _energyControl = new() { Name = "EnergyControl", Presses = new HashSet<GameAction> { GameAction.Pause, Actions.PauseOnEquipment } };
    private readonly AreaControl _mapControl = new() { Name = "MapControl", Presses = new HashSet<GameAction> { GameAction.Pause } };
    private readonly Dictionary<string, AreaControl> _iconControls = new(StringComparer.Ordinal);

    /// <summary>The controls laid over play on a touch screen (#4814).</summary>
    private TouchOverlay? _overlay;

    /// <inheritdoc/>
    protected override IEnumerable<ScreenControl> Controls =>
        [_energyControl, _mapControl, .. _iconControls.Values, .. _overlay?.Controls ?? []];

    /// <summary>
    /// How many digits a count of <paramref name="value"/> is shown in, where it has <paramref name="digits"/> and
    /// widens, for a count that needs them, as far as <paramref name="mostDigits"/>: VARIA's max ammo display (#3031)
    /// shows a Super Missile or Power Bomb count in two digits and a third from a hundred.
    /// </summary>
    public static int DigitsShown(int value, int digits, int mostDigits)
    {
        int shown = digits;
        for (int reach = (int)Math.Pow(10, digits); shown < mostDigits && value >= reach; reach *= 10)
            shown++;
        return shown;
    }

    /// <summary>
    /// The countdown's words and figures, written in text nodes over the HUD (#4829): TIME and the marks of its minutes
    /// and seconds over its label, and its figures in their lettering. Made when first shown.
    /// </summary>
    private Node2D Timer(GameSession session)
    {
        if (_timer is not null)
            return _timer;
        _timer = new Node2D { Name = "Timer" };
        var label = new Node2D { Name = "Label", Position = _timerLabelAt };
        Engine.Ui.PlacedWords.Lay(label, _timerLabelWords, session.Content, session.Text);
        _timer.AddChild(label);
        Engine.Ui.PixelFont figures = Engine.Ui.PixelFont.Read(session.Content, _timerFigures);
        Engine.Ui.PixelText Figures(string name, Vector2I at)
        {
            var written = new Engine.Ui.PixelText { Name = name, Font = figures, Position = at };
            _timer!.AddChild(written);
            return written;
        }

        (_minutes, _seconds, _hundredths) = (Figures("Minutes", _minutesAt), Figures("Seconds", _secondsAt), Figures("Hundredths", _hundredthsAt));
        AddChild(_timer);
        return _timer;
    }

    /// <summary><paramref name="value"/> in two figures.</summary>
    private static string TwoFigures(int value) => (value % 100).ToString("00", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Takes what it shows from its values, once they are read.</summary>
    private void ReadValues()
    {
        HudValues data = Values;
        _template = data.Template;
        Fill(_digits, data.Digits, "digits");
        Fill(_ammoDigits, data.AmmoDigits, "ammo_digits");
        _tankFull = data.TankFull;
        _tankEmpty = data.TankEmpty;
        _tankPlaces.Clear();
        _tankPlaces.AddRange(data.TankPlaces.Select(Place));
        if (_tankPlaces.Count != MostTanks)
            throw new InvalidDataException($"The HUD must place {MostTanks} energy tanks.");
        _energyAt = Place(data.EnergyAt);
        _counters.Clear();
        foreach ((string amount, HudCounterData counter) in data.Counters)
            _counters.Add(new Counter(amount, new Vector2I(counter.X, counter.Y), counter.Digits, counter.MostDigits));
        _maxCounters.Clear();
        foreach ((string amount, HudCounterData counter) in data.MaxCounters)
            _maxCounters.Add(new Counter(amount, new Vector2I(counter.X, counter.Y), counter.Digits, counter.MostDigits));
        Fill(_maxDigits, data.MaxDigits, "max_digits");
        Fill(_selectedMaxDigits, data.SelectedMaxDigits, "selected_max_digits");
        _icons.Clear();
        foreach ((string selects, HudIconData icon) in data.Icons)
            _icons.Add(new Icon(selects, new Vector2I(icon.X, icon.Y), icon.Picture, icon.SelectedPicture));
        HudReserveData reserve = data.AutoReserve;
        (_reserveAt, _reserveFull, _reserveEmpty, _reserveCleared) = (new Vector2I(reserve.X, reserve.Y), reserve.Full, reserve.Empty, reserve.Cleared);
        (_minimapAt, _minimapBacking) = (Place(data.MinimapAt), data.MinimapBacking);
        HudTimerData timer = data.Timer;
        (_timerLabel, _timerLabelWords, _timerFigures, _timerLabelAt) = (timer.Label, timer.LabelWords, timer.Figures, Place(timer.LabelAt));
        if (_timer is not null)
        {
            RemoveChild(_timer);
            _timer.QueueFree();
            _timer = null;
        }
        (_minutesAt, _secondsAt, _hundredthsAt) = (Place(timer.MinutesAt), Place(timer.SecondsAt), Place(timer.HundredthsAt));

        static void Fill(List<string> pictures, List<string> given, string name)
        {
            pictures.Clear();
            pictures.AddRange(given);
            if (pictures.Count != 10)
                throw new InvalidDataException($"The HUD must list ten pictures as its \"{name}\".");
        }

        static Vector2I Place(Point at) => new(at.X, at.Y);
    }

    /// <inheritdoc/>
    public override void Present(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _content = session.Content;
        LoadValues(session.Content);
        if (GetNodeOrNull<MapView>("Minimap") is { } minimap)
            minimap.Window = MinimapCells;

        // The strip is black all the way across a display wider than it, as nothing of the room shows beside it.
        var band = new ScreenCover { Name = "StripBand", Color = Colors.Black, RowsOnly = true, Size = new Vector2(0, StripHeight) };
        AddChild(band);
        MoveChild(band, 0);

        AddChild(_energyControl);
        AddChild(_mapControl);
        foreach (Icon icon in _icons)
        {
            GameAction chooses = Actions.HudChoices.Single(choice => choice.Item == icon.Selects).Action;
            var control = new AreaControl
            {
                Name = $"{icon.Selects}Control", Presses = new HashSet<GameAction> { chooses },
                Size = session.Content.LoadTexture(icon.Picture).GetSize(), Position = icon.At,
            };
            _iconControls[icon.Selects] = control;
            AddChild(control);
        }

        // The controls over play on a touch screen lie under the screens laid over play, as play does: on the HUD's own
        // layer, which they keep when the pause raises the strip over its screen.
        _overlay = new TouchOverlay(session) { Name = "TouchOverlay", Layer = Layer };
        AddChild(_overlay);
    }

    /// <inheritdoc/>
    public override void Refresh(GameSession session, Room room)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(room);
        ContentLibrary content = _content ?? throw new InvalidOperationException("The HUD has not been presented.");

        // The strip keeps to the display's top, above the rows a taller display shows more of the room in.
        Offset = new Vector2(0, -session.Shown.Margin.Y);
        Player samus = room.Player;
        Inventory inventory = samus.Inventory;
        var pictures = new List<(Texture2D, Vector2I, Color)>();
        var marks = new List<(Rect2I, Color)>();
        void Draw(string picture, Vector2I at) => pictures.Add((content.LoadTexture(picture), at, Colors.White));

        // On a display wider than the standard screen her energy keeps to its left edge and the map to its right;
        // what she carries stays in the middle. Each part of the strip moves with what lies on it.
        ShownView display = session.Shown;
        var left = new Vector2I(-display.Margin.X, 0);
        var right = new Vector2I(display.Size.X - display.Standard.X - display.Margin.X, 0);
        Vector2I[] sides = [left, Vector2I.Zero, right];
        (Texture2D Picture, int From)[] parts = _templateParts ??= CutTemplate(content);
        for (int part = 0; part < parts.Length; part++)
            pictures.Add((parts[part].Picture, new Vector2I(parts[part].From, 0) + sides[part], Colors.White));

        // Her energy's part of the strip and the map's are controls, where they lie on the display.
        (_energyControl.Position, _energyControl.Size) = (new Vector2I(parts[0].From, 0) + sides[0], parts[0].Picture.GetSize());
        (_mapControl.Position, _mapControl.Size) = (new Vector2I(parts[2].From, 0) + sides[2], parts[2].Picture.GetSize());

        // Her selectable things: each she has shows, and the one selected shows lit.
        string selected = (samus as Samus)?.ShownSelected ?? "";
        foreach (Icon icon in _icons)
        {
            bool has = Amounts.All.Contains(icon.Selects) ? inventory.Capacity(icon.Selects) > 0 : inventory.Owns(icon.Selects);
            if (has)
                Draw(icon.Selects == selected ? icon.SelectedPicture : icon.Picture, icon.At);

            // An icon is a control while it shows.
            _iconControls[icon.Selects].Visible = has;
        }


        // Her energy: a tank for each hundred she can hold beyond the first, and what is left over as two digits.
        int energy = inventory.Amount(Inventory.Energy);
        int tanks = Math.Min(inventory.Capacity(Inventory.Energy) / EnergyPerTank, MostTanks);
        for (int tank = 0; tank < tanks; tank++)
            Draw(tank < energy / EnergyPerTank ? _tankFull : _tankEmpty, _tankPlaces[tank] + left);
        DrawNumber(energy % EnergyPerTank, _energyAt + left, 2, _digits, DigitWidth);

        foreach (Counter counter in _counters)
        {
            if (inventory.Capacity(counter.Amount) > 0)
                DrawCount(inventory.Amount(counter.Amount), counter, _ammoDigits);
        }

        // The most she can carry of each, over its icon, lit with it while it is selected.
        foreach (Counter counter in _maxCounters)
        {
            if (inventory.Capacity(counter.Amount) > 0)
                DrawCount(inventory.Capacity(counter.Amount), counter, counter.Amount == selected ? _selectedMaxDigits : _maxDigits);
        }

        // Reserves that refill by themselves show their sign, full or empty; reserves that do not show its place cleared.
        if (inventory.IsOn(Equipment.ReserveTank))
            Draw(inventory.Amount(Amounts.ReserveEnergy) > 0 ? _reserveFull : _reserveEmpty, _reserveAt + left);
        else if (inventory.Capacity(Amounts.ReserveEnergy) > 0)
            Draw(_reserveCleared, _reserveAt + left);

        // Under the map lies a cell that shows nothing, in every place of it.
        Texture2D backing = content.LoadTexture(_minimapBacking);
        for (int row = 0; row < MinimapCells.Y; row++)
        {
            for (int column = 0; column < MinimapCells.X; column++)
                pictures.Add((backing, _minimapAt + right + new Vector2I(column * backing.GetWidth(), row * backing.GetHeight()), Colors.White));
        }

        ShowMinimap(session, room, _minimapAt + right);

        Escape escape = session.Service<Escape>();
        if (escape.IsShown)
        {
            // On a display larger than the standard screen it waits in the display's middle and settles under the map,
            // which keeps to the display's right edge: each way, it moves as far on the display as it moves between the
            // two on the standard screen.
            (int x, int y) = escape.ScreenPlace;
            var at = new Vector2I(
                x + right.X * (x - Escape.CentreX) / (Escape.SettledX - Escape.CentreX),
                y + display.Margin.Y * (y - Escape.SettledY) / (Escape.CentreY - Escape.SettledY));
            Draw(_timerLabel, at + _timerLabelAt);
            Node2D timer = Timer(session);
            timer.Position = at;
            (_minutes ?? throw new InvalidOperationException("The timer has no minutes.")).Text = TwoFigures(escape.Minutes);
            (_seconds ?? throw new InvalidOperationException("The timer has no seconds.")).Text = TwoFigures(escape.Seconds);
            (_hundredths ?? throw new InvalidOperationException("The timer has no hundredths.")).Text = TwoFigures(escape.Hundredths);
        }

        if (_timer is not null)
            _timer.Visible = escape.IsShown;

        GetNode<HudCanvas>("Canvas").Show(pictures, marks);
        (_overlay ?? throw new InvalidOperationException("The HUD has not been presented.")).Refresh(session, ShowsControls);
        ShowWhiteOut(escape.Whitened);

        // A count is drawn in its digits, or in more, as far as its most, a digit further left for each it needs.
        void DrawCount(int value, Counter counter, List<string> numerals)
        {
            int digits = DigitsShown(value, counter.Digits, counter.MostDigits);
            DrawNumber(value, counter.At - new Vector2I((digits - counter.Digits) * DigitWidth, 0), digits, numerals, DigitWidth);
        }

        void DrawNumber(int value, Vector2I at, int digits, List<string> numerals, int width)
        {
            int divisor = 1;
            for (int place = 1; place < digits; place++)
                divisor *= 10;
            for (int digit = 0; digit < digits; digit++)
            {
                // A count drained below nought shows the digits of the word it stands for, as on the cartridge.
                Draw(numerals[(value < 0 ? value + 65536 : value) / divisor % 10], at + new Vector2I(digit * width, 0));
                divisor /= 10;
            }
        }
    }

    /// <summary>
    /// The strip's picture cut into its three parts: under her energy, up to the first of what she carries; under what
    /// she carries, up to the map; and under the map.
    /// </summary>
    private (Texture2D Picture, int From)[] CutTemplate(ContentLibrary content)
    {
        Texture2D template = content.LoadTexture(_template);
        int carried = Math.Min(_icons.Min(icon => icon.At.X), _counters.Min(counter => counter.At.X));
        int[] from = [0, carried, _minimapAt.X, template.GetWidth()];
        if (from[1] <= from[0] || from[2] <= from[1] || from[3] <= from[2])
            throw new InvalidOperationException($"The HUD's strip cannot be cut at {from[1]} and {from[2]}: its parts must lie left to right within its {from[3]} pixels.");
        return [.. Enumerable.Range(0, 3).Select(part => ((Texture2D)new AtlasTexture
        {
            Atlas = template,
            Region = new Rect2(from[part], 0, from[part + 1] - from[part], template.GetHeight()),
        }, from[part]))];
    }

    private ScreenFade? _whiteOut;

    /// <summary>
    /// Shows how far time running out has whitened the screen, in parts of <see cref="Escape.WhiteOutParts"/>: all of
    /// it, this included. It is shown here, over play, and not by the time up, because it stays as it stood when
    /// something takes play from beneath the time up.
    /// </summary>
    private void ShowWhiteOut(int parts)
    {
        if (_whiteOut is null)
        {
            if (parts == 0)
                return;
            _whiteOut = new ScreenFade { Name = "WhiteOut", Colour = Colors.White, Layer = Layer + 1 };
            AddChild(_whiteOut);
        }

        _whiteOut.Cover(parts, Escape.WhiteOutParts);
    }

    /// <summary>Shows the map around the cell Samus is in, that cell shown as hers every other while.</summary>
    private void ShowMinimap(GameSession session, Room room, Vector2I at)
    {
        if (GetNodeOrNull<MapView>("Minimap") is not { } minimap)
            return;
        minimap.Position = at;
        // A room whose map is hidden, as a boss's may be, explores none of it, and its every cell shows blank: the
        // backing beneath, which is the cartridge's own picture of a hidden cell.
        RoomPlace place = room.Place;
        minimap.Visible = room.MapShown && place.Area.Length > 0;
        if (!minimap.Visible)
            return;
        minimap.Reveals = Assists.TesterAssists.Of(session).Now(session).MapReveal;
        // The map shown is the whole world's where it lies on one map (#4928), Samus's cell where her area lies on it.
        Area area = Maps.AreaMaps.Shown(session, Values.AreaFolder, place.Area);
        Player samus = room.Player;
        var within = new Vector2I(samus.Position.X.Whole / room.MapCellSize.X, samus.Position.Y.Whole / room.MapCellSize.Y);
        minimap.Centre = Maps.AreaMaps.ShownCell(session, place) + within;

        // In the lower floor piece of a sloped hallway the cell above is explored with hers, as the cartridge has it
        // as it reads the map around her: the hallway's upper corner is no place she can stand in. Progress keeps her
        // cells as her area's own map has them.
        Vector2I here = place.MapCell + within;
        if (here.Y > 0 && session.Progress.IsExplored(place.Area, here.X, here.Y)
            && area.CellAt(minimap.Centre.X, minimap.Centre.Y) is { ExploresAbove: true })
        {
            session.Progress.MarkExplored(place.Area, here.X, here.Y - 1);
        }
        // The mark blinks by the short count, which a door's scroll starts over.
        minimap.Here = session.Clock.ShortUpdates / BlinkUpdates % 2 == 0 ? minimap.Centre : null;
        minimap.Present(area, session.Progress, session.Content, session.Text);
    }

    /// <summary>Reads its values from its data file.</summary>
    private void LoadValues(ContentLibrary content)
    {
        var values = new HudValues();
        content.ReadData(DataFile, values.Deserialize);
        _values = values;
        ContentLibrary.Made(DataFile, ReadValues);
    }
}
