using Engine.Core;

namespace Engine.Tests.Core;

/// <summary>Checks of a diagnostic run's frames summed up (#4907): the whole run, then each place in the order first come to.</summary>
public sealed class FrameSummaryChecks
{
    private static FrameTime Frame(int number, string room, double frameMs, double gpuMs = 0, string mode = "PlayingMode") =>
        new(number, mode, room, 1, 1, 2, 3, gpuMs, frameMs, 0, 0, 10, 4, 1);

    [Check]
    public void APercentileIsTheNearestRank()
    {
        double[] sorted = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100];
        Expect.Equal(50.0, FrameSummary.Percentile(sorted, 0.5));
        Expect.Equal(100.0, FrameSummary.Percentile(sorted, 0.95));
        Expect.Equal(10.0, FrameSummary.Percentile(sorted, 0.0));
        Expect.Equal(100.0, FrameSummary.Percentile(sorted, 1.0));
        Expect.Equal(7.0, FrameSummary.Percentile([7.0], 0.99));
    }

    [Check]
    public void TheWholeRunComesFirstThenEachPlaceAsFirstComeTo()
    {
        FrameTime[] frames =
        [
            Frame(1, "", 16, mode: "TitleMode"),
            Frame(2, "landing_site", 17, gpuMs: 4),
            Frame(3, "landing_site", 40, gpuMs: 8),
            Frame(4, "", 16, mode: "TitleMode"),
            Frame(5, "parlor", 30),
        ];

        IReadOnlyList<FrameSummary.Place> places = FrameSummary.Places(frames, lateMs: 25);

        Expect.Equal(4, places.Count);
        Expect.Equal(FrameSummary.Whole, places[0].Name);
        Expect.Equal(5, places[0].Frames);
        Expect.Equal(2, places[0].Late);
        Expect.Equal(40.0, places[0].WorstMs);
        Expect.Equal(17.0, places[0].MiddleMs);

        Expect.Equal("TitleMode", places[1].Name);
        Expect.Equal(2, places[1].Frames);
        Expect.Equal(0, places[1].Late);

        Expect.Equal("landing_site", places[2].Name);
        Expect.Equal(1, places[2].Late);
        Expect.Equal(28.5, places[2].MeanMs);
        Expect.Equal(6.0, places[2].GpuMs);

        Expect.Equal("parlor", places[3].Name);
    }

    [Check]
    public void NoFramesSumUpToNothing() => Expect.Equal(0, FrameSummary.Places([], lateMs: 25).Count);
}
