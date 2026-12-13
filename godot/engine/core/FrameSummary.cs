namespace Engine.Core;

/// <summary>
/// The frames of a diagnostic run summed up (<see cref="FrameTimes"/>): for the whole run and for each place it was
/// in, in the order first come to, how many frames there were and how many were late, the time from frame to frame
/// (its mean, middle, 95th and 99th hundredths, and worst), and the mean of each part of a frame; then the slowest
/// frames, each part of each.
/// </summary>
public static class FrameSummary
{
    /// <summary>The name of the line that sums up the whole run.</summary>
    public const string Whole = "(whole run)";

    /// <summary>What a place's frames, or the whole run's, cost.</summary>
    public sealed record Place(
        string Name,
        int Frames,
        int Late,
        double MeanMs,
        double MiddleMs,
        double Ms95,
        double Ms99,
        double WorstMs,
        double UpdateMs,
        double ProcessMs,
        double CpuDrawMs,
        double GpuMs,
        double GcMs,
        double DrawCalls,
        double LightsOn);

    /// <summary>
    /// The whole run's line, then each place's in the order first come to, a frame late when it came more than
    /// <paramref name="lateMs"/> after the one before; none for no frames.
    /// </summary>
    public static IReadOnlyList<Place> Places(IReadOnlyList<FrameTime> frames, double lateMs)
    {
        ArgumentNullException.ThrowIfNull(frames);
        if (frames.Count == 0)
            return [];
        return [Of(Whole, frames, lateMs), .. frames.GroupBy(frame => frame.Place).Select(place => Of(place.Key, [.. place], lateMs))];
    }

    /// <summary>
    /// The value <paramref name="fraction"/> of the way through <paramref name="sorted"/>, by nearest rank: the
    /// smallest that at least that fraction of them are no greater than.
    /// </summary>
    public static double Percentile(IReadOnlyList<double> sorted, double fraction)
    {
        ArgumentNullException.ThrowIfNull(sorted);
        if (sorted.Count == 0)
            throw new ArgumentException("There are no values.", nameof(sorted));
        int rank = (int)Math.Ceiling(fraction * sorted.Count);
        return sorted[Math.Clamp(rank - 1, 0, sorted.Count - 1)];
    }

    /// <summary>The summary's lines: how many frames and how many late, a line for each place, then the <paramref name="slowest"/> slowest frames.</summary>
    public static IReadOnlyList<string> Lines(IReadOnlyList<FrameTime> frames, double lateMs, int slowest)
    {
        ArgumentNullException.ThrowIfNull(frames);
        var lines = new List<string>
        {
            FormattableString.Invariant($"Frames: {frames.Count}; late (more than {lateMs:0.0} ms after the frame before): {frames.Count(frame => frame.FrameMs > lateMs)}"),
            "All times in milliseconds; each part is its mean over the place's frames. GPU is read a frame or two late.",
            "",
            FormattableString.Invariant($"{"place",-34}{"frames",8}{"late",7}{"mean",8}{"p50",8}{"p95",8}{"p99",8}{"worst",8}{"update",8}{"process",9}{"cpu draw",9}{"gpu",8}{"gc",8}{"draws",7}{"lights",7}"),
        };
        foreach (Place place in Places(frames, lateMs))
        {
            lines.Add(FormattableString.Invariant(
                $"{place.Name,-34}{place.Frames,8}{place.Late,7}{place.MeanMs,8:0.00}{place.MiddleMs,8:0.00}{place.Ms95,8:0.00}{place.Ms99,8:0.00}{place.WorstMs,8:0.00}{place.UpdateMs,8:0.00}{place.ProcessMs,9:0.00}{place.CpuDrawMs,9:0.00}{place.GpuMs,8:0.00}{place.GcMs,8:0.00}{place.DrawCalls,7:0}{place.LightsOn,7:0.0}"));
        }

        lines.Add("");
        lines.Add(FormattableString.Invariant($"The {Math.Min(slowest, frames.Count)} slowest frames:"));
        lines.Add(FormattableString.Invariant($"{"frame",7}  {"place",-34}{"mode",-22}{"frame",8}{"updates",8}{"update",8}{"process",9}{"cpu draw",9}{"gpu",8}{"gc",8}{"draws",7}{"lights",7}"));
        foreach (FrameTime frame in frames.OrderByDescending(frame => frame.FrameMs).Take(slowest))
        {
            lines.Add(FormattableString.Invariant(
                $"{frame.Frame,7}  {frame.Place,-34}{frame.Mode,-22}{frame.FrameMs,8:0.00}{frame.Updates,8}{frame.UpdateMs,8:0.00}{frame.ProcessMs,9:0.00}{frame.CpuDrawMs,9:0.00}{frame.GpuMs,8:0.00}{frame.GcMs,8:0.00}{frame.DrawCalls,7}{frame.LightsOn,7}"));
        }

        return lines;
    }

    private static Place Of(string name, IReadOnlyList<FrameTime> frames, double lateMs)
    {
        List<double> sorted = [.. frames.Select(frame => frame.FrameMs).Order()];
        return new Place(
            name,
            frames.Count,
            frames.Count(frame => frame.FrameMs > lateMs),
            sorted.Average(),
            Percentile(sorted, 0.5),
            Percentile(sorted, 0.95),
            Percentile(sorted, 0.99),
            sorted[^1],
            frames.Average(frame => frame.UpdateMs),
            frames.Average(frame => frame.ProcessMs),
            frames.Average(frame => frame.CpuDrawMs),
            frames.Average(frame => frame.GpuMs),
            frames.Average(frame => frame.GcMs),
            frames.Average(frame => frame.DrawCalls),
            frames.Average(frame => frame.LightsOn));
    }
}
