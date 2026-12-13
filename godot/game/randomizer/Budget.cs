using System.Diagnostics;

namespace Game.Randomizer;

/// <summary>
/// The processor time the randomizer may take, counted as VARIA counts it: the process's own, from when it began.
/// </summary>
public sealed class Budget
{
    private readonly TimeSpan _began;
    private readonly TimeSpan _allowed;

    /// <summary>A budget of <paramref name="seconds"/> of processor time from now.</summary>
    public Budget(double seconds)
    {
        _began = Spent;
        _allowed = TimeSpan.FromSeconds(seconds);
    }

    /// <summary>Whether it has run out.</summary>
    public bool IsSpent => Spent - _began > _allowed;

    private static TimeSpan Spent
    {
        get
        {
            using var process = Process.GetCurrentProcess();
            return process.TotalProcessorTime;
        }
    }
}
