using System.Collections.Concurrent;
using System.Globalization;
using Engine.Content;

namespace Engine.Core;

/// <summary>
/// The program that started a diagnostic run and works around it (#4907): the Windows build's
/// <c>SuperMetroidRebirthDiagnostic</c>, which records the CPU while the run plays and packs what it recorded once it is
/// over. The run, started with <see cref="Flag"/> beside <see cref="FrameTimes.Flag"/>, talks with it over its standard
/// input and output, a line each. It is told <c>begin</c> once the recording has started, and plays only then; it says
/// <see cref="PlayedLine"/> and the folder its frame times are written in once its play is over; and it is then told
/// how the host's work goes, <c>step</c> and the step's name (<see cref="Steps"/>), with how much of it is done in
/// hundredths where there is a measure, until <c>done</c> and the folder of what is to be sent, or <c>failed</c> and why.
/// Its input closing before then means the host went away.
/// </summary>
public sealed class DiagnosticHost
{
    /// <summary>The argument that says the run is a host's.</summary>
    public const string Flag = "--diagnose-hosted";

    /// <summary>What the run says, before the folder its frame times are in, once its play is over.</summary>
    public const string PlayedLine = "[diagnostic] played ";

    /// <summary>The host's steps, by the names it gives them, and the words that say each.</summary>
    public static readonly IReadOnlyDictionary<string, string> Steps = new Dictionary<string, string>
    {
        ["starting"] = DiagnosticWords.Starting,
        ["saving"] = DiagnosticWords.Saving,
        ["filtering"] = DiagnosticWords.Filtering,
        ["packing"] = DiagnosticWords.Packing,
    };

    /// <summary>What the host said: <see cref="Begin"/>, a step, <see cref="Done"/>, <see cref="Failed"/>, or that it went away.</summary>
    public enum Kind
    {
        Begin,
        Step,
        Done,
        Failed,
        Lost,
    }

    /// <summary>One thing the host said: its kind, the words of a step, how much of it is done, or the folder or reason.</summary>
    public sealed record Message(Kind Kind, string Words = "", double? Done = null, string Text = "");

    /// <summary>Whether <paramref name="arguments"/> say the run is a host's.</summary>
    public static bool IsAsked(IEnumerable<string> arguments) => arguments.Contains(Flag);

    /// <summary>The host's lines as they come, read off the main thread; none once its input has closed.</summary>
    private readonly ConcurrentQueue<string?> _lines = new();

    /// <summary>A failure to read the host's input, kept for the main thread to throw.</summary>
    private volatile Exception? _readFailure;

    /// <summary>Starts reading what the host says.</summary>
    public DiagnosticHost() => new System.Threading.Thread(Read) { IsBackground = true, Name = "DiagnosticHost" }.Start();

    private void Read()
    {
        try
        {
            using var input = new StreamReader(Console.OpenStandardInput());
            while (input.ReadLine() is { } line)
                _lines.Enqueue(line);
        }
        catch (Exception exception)
        {
            // The thread's boundary: the failure is handed to the main thread, which fails with it.
            _readFailure = exception;
        }
        finally
        {
            _lines.Enqueue(null);
        }
    }

    /// <summary>The next thing the host said, if it has said anything not yet taken.</summary>
    /// <exception cref="InvalidDataException">The host said something it does not say.</exception>
    /// <exception cref="IOException">Its input could not be read.</exception>
    public bool TryTake(out Message message)
    {
        message = new Message(Kind.Lost);
        if (!_lines.TryDequeue(out string? line))
            return false;
        if (line is null)
        {
            if (_readFailure is { } failure)
                throw new IOException("The diagnostic's host could not be read.", failure);
            return true;
        }

        message = Parse(line);
        return true;
    }

    /// <summary>What <paramref name="line"/> says.</summary>
    /// <exception cref="InvalidDataException">The host does not say it.</exception>
    public static Message Parse(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        string[] parts = line.Split(' ', 2);
        string rest = parts.Length > 1 ? parts[1] : "";
        switch (parts[0])
        {
            case "begin" when rest.Length == 0:
                return new Message(Kind.Begin);
            case "done" when rest.Length > 0:
                return new Message(Kind.Done, Text: rest);
            case "failed" when rest.Length > 0:
                return new Message(Kind.Failed, Text: rest);
            case "step":
                string[] step = rest.Split(' ');
                if (!Steps.TryGetValue(step[0], out string? words) || step.Length > 2)
                    break;
                if (step.Length == 1)
                    return new Message(Kind.Step, words);
                if (int.TryParse(step[1], NumberStyles.None, CultureInfo.InvariantCulture, out int percent) && percent <= 100)
                    return new Message(Kind.Step, words, percent / 100.0);
                break;
        }

        throw new InvalidDataException($"The diagnostic's host said \"{line}\", which it does not say.");
    }

    /// <summary>Tells the host the run's play is over, its frame times written in <paramref name="folder"/>.</summary>
    public static void Played(string folder)
    {
        Console.Out.WriteLine(PlayedLine + folder);
        Console.Out.Flush();
    }
}
