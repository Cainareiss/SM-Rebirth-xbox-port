using Godot;

namespace Engine.Ui;

/// <summary>
/// A screen of words over the whole display, a bar beneath them for how far some work has come: what the assets'
/// setup shows while it asks for its file and makes them (<see cref="Core.AssetsSetup"/>), and what a diagnostic run
/// shows before and after its play (<see cref="Core.FrameTimes"/>). The words fill the screen above the bar, which
/// lies across its lower part and is shown only while there is a measure to show.
/// </summary>
public partial class StatusScreen : Control
{
    private readonly Label _lines = new()
    {
        Name = "Words",
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        ClipText = true,
        AnchorRight = 1,
        AnchorBottom = 0.75f,
    };

    private readonly ProgressBar _bar = new()
    {
        Name = "Bar",
        MinValue = 0,
        MaxValue = 1,
        Step = 0,
        ShowPercentage = false,
        Visible = false,
        AnchorLeft = 0.1f,
        AnchorRight = 0.9f,
        AnchorTop = 0.8f,
        AnchorBottom = 0.85f,
    };

    /// <summary>A screen with nothing said on it yet, named <paramref name="name"/>.</summary>
    public StatusScreen(string name)
    {
        Name = name;
        _lines.AddThemeFontSizeOverride("font_size", 8);
        AddChild(_lines);
        AddChild(_bar);
    }

    /// <inheritdoc/>
    public override void _Ready() => SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

    /// <summary>Shows lines of words, a blank line between each two; an empty line is left out.</summary>
    public void Say(params string[] lines) => _lines.Text = string.Join("\n\n", lines.Where(line => line.Length > 0));

    /// <summary>Shows the bar at <paramref name="done"/>, from none to all of the work, or hides it for none.</summary>
    public void Measure(double? done)
    {
        _bar.Visible = done is not null;
        if (done is { } value)
            _bar.Value = value;
    }
}
