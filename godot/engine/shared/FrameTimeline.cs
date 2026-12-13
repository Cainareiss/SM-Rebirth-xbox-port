using Engine.Content;

namespace Engine.Shared;

/// <summary>
/// A timed sequence gameplay follows: ordered steps, each with a picture, a length in updates and any cues, and what
/// happens after the last step. Animations whose timing matters to play are these, stepped by their owner once per
/// update; Godot's own animation playback is never the clock.
/// </summary>
/// <remarks>
/// <code>
/// { "steps": [ { "picture": "a.png", "updates": 4 }, { "picture": "b.png", "updates": 4, "cues": ["fire"] } ],
///   "loops_to": 0, "offset": { "x": -8, "y": -8 } }
/// </code>
/// "offset" is where the top-left corner of each of its pictures lies from the place of the thing shown; when not
/// given the pictures lie where the thing itself puts them. A step may have an "offset" of its own, which is added
/// to the timeline's for that step: a picture that moves about as the timeline plays.
/// </remarks>
public sealed class FrameTimeline
{
    /// <summary>A timeline of <paramref name="steps"/> that loops back to step <paramref name="loopsTo"/>, or ends when that is null.</summary>
    /// <exception cref="ArgumentException">There are no steps, a step lasts no updates, or the loop names no step.</exception>
    public FrameTimeline(IReadOnlyList<TimelineStep> steps, int? loopsTo)
    {
        if (steps.Count == 0)
            throw new ArgumentException("A timeline has at least one step.", nameof(steps));
        if (steps.Any(step => step.Updates <= 0))
            throw new ArgumentException("Every step of a timeline lasts at least one update.", nameof(steps));
        if (loopsTo is < 0 || loopsTo >= steps.Count)
            throw new ArgumentException("A timeline loops back to one of its own steps.", nameof(loopsTo));
        Steps = steps;
        LoopsTo = loopsTo;
    }

    /// <summary>The steps, in order.</summary>
    public IReadOnlyList<TimelineStep> Steps { get; }

    /// <summary>How many updates its steps last, played once through.</summary>
    public int Updates => Steps.Sum(step => step.Updates);

    /// <summary>The step played after the last one; null when the timeline ends there.</summary>
    public int? LoopsTo { get; }

    /// <summary>The timeline <paramref name="data"/> writes.</summary>
    /// <exception cref="InvalidDataException">It is not a usable timeline.</exception>
    public static FrameTimeline From(TimelineData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        (int X, int Y) offset = data.Offset is { } given ? (given.X, given.Y) : (0, 0);
        var steps = data.Steps.Select(step => new TimelineStep(step.Picture ?? "", step.Updates, step.Cues ?? [])
        {
            Offset = step.Offset is { } own ? (offset.X + own.X, offset.Y + own.Y) : offset,
        }).ToList();
        try
        {
            return new FrameTimeline(steps, data.LoopsTo);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException($"A timeline is not usable: {exception.Message}", exception);
        }
    }

    /// <summary>Reads the timeline in the data file at <paramref name="path"/>.</summary>
    /// <exception cref="ContentException">The file is not a usable timeline.</exception>
    public static FrameTimeline Read(ContentLibrary content, string path)
    {
        ArgumentNullException.ThrowIfNull(content);
        var data = new TimelineData();
        content.ReadData(path, data.Deserialize);
        return ContentLibrary.Made(path, () => From(data));
    }
}
