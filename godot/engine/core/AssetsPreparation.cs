using System.Globalization;
using Engine.Content;
using Engine.Shared;

namespace Engine.Core;

/// <summary>
/// RecompLauncher's setup step for an exported game (#4672): the game started with <see cref="Flag"/> makes its assets
/// as the setup screen would (<see cref="AssetsSetup"/>), without a window and without asking anything, and ends. The
/// launcher passes the file the player chose on its own setup screen as <c>--source=</c>; without one, the file kept
/// from an earlier time is made from. What the step prints is the launcher's: <c>progress</c> lines as the making goes,
/// <c>progress 1 Already built</c> when the assets there are this version's and made from that file,
/// <c>wrong-input game</c> and the reason when the file is not one they can be made from (<c>game</c> is the launcher's
/// name for the player's copy), and on any other failure the whole of it to the error stream and the reason last. What
/// the launcher shows the player is in the setup's words (<see cref="AssetsMaker.Words"/>, #4834).
/// </summary>
public static class AssetsPreparation
{
    /// <summary>The argument that asks for the step.</summary>
    public const string Flag = "--prepare";

    /// <summary>The argument that names the file to make the assets from, the path after it.</summary>
    private const string SourceArgument = "--source=";

    /// <summary>How far the making must come before another line of progress is printed for the same step.</summary>
    private const float LineEvery = 0.01f;

    /// <summary>Whether <paramref name="arguments"/>, the game's own, ask for the step.</summary>
    public static bool IsAsked(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return arguments.Contains(Flag);
    }

    /// <summary>
    /// Makes <paramref name="assets"/> as <paramref name="arguments"/> say, writing the launcher's lines, in <paramref name="words"/>, to
    /// <paramref name="output"/> and a failure in full to <paramref name="errors"/>, and gives the exit code: 0 when the
    /// assets are there, 1 when they are not.
    /// </summary>
    public static int Run(InstalledAssets assets, GameText words, IReadOnlyList<string> arguments, TextWriter output, TextWriter errors)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(errors);
        try
        {
            string? source = arguments.LastOrDefault(argument => argument.StartsWith(SourceArgument, StringComparison.Ordinal))?[SourceArgument.Length..];
            if (source is not null)
            {
                if (!File.Exists(source))
                    throw new WrongSourceException(words.Get(SetupWords.NoFileAt, ("path", source)));
                byte[] chosen = File.ReadAllBytes(source);
                if (chosen.Length == 0)
                    throw new WrongSourceException(words.Get(SetupWords.EmptyFile, ("path", source)));
                byte[] bytes = assets.SourceIn(chosen, words);
                if (!assets.IsNeeded && assets.Keeps(bytes))
                    return AlreadyBuilt(output);
                assets.Keep(bytes);
            }
            else
            {
                if (!assets.IsNeeded)
                    return AlreadyBuilt(output);
                if (!assets.HasSource)
                    throw new WrongSourceException(words.Get(SetupWords.NothingKept));
            }

            assets.Make(words, new Lines(output));
            Line(output, $"progress 1 {words.Get(SetupWords.Made)}");
            return 0;
        }
        catch (WrongSourceException wrong)
        {
            Line(output, $"wrong-input game {OneLine(wrong.Message)}");
            return 1;
        }
        catch (Exception exception)
        {
            errors.WriteLine(exception.ToString());
            errors.Flush();
            Line(output, words.Get(SetupWords.FailedBecause, ("reason", OneLine((exception.InnerException ?? exception).Message))));
            return 1;
        }
    }

    /// <summary>Says the assets there are made already, and gives the exit code that says so.</summary>
    private static int AlreadyBuilt(TextWriter output)
    {
        Line(output, "progress 1 Already built");
        return 0;
    }

    /// <summary>Prints a line at once, for the launcher to read as it comes.</summary>
    private static void Line(TextWriter output, string line)
    {
        output.WriteLine(line);
        output.Flush();
    }

    /// <summary>The first line of <paramref name="text"/>, which the launcher shows as one.</summary>
    private static string OneLine(string text) => text.Split('\n', 2)[0].TrimEnd('\r');

    /// <summary>
    /// Prints the making's progress as the launcher's lines: one as each step starts, and another each time it has come
    /// <see cref="LineEvery"/> further.
    /// </summary>
    private sealed class Lines(TextWriter output) : IProgress<MakingProgress>
    {
        private readonly object _printing = new();
        private string _doing = "";
        private float _printed = -1;

        /// <inheritdoc/>
        public void Report(MakingProgress value)
        {
            lock (_printing)
            {
                if (value.Doing == _doing && value.Done - _printed < LineEvery)
                    return;
                (_doing, _printed) = (value.Doing, value.Done);
                string done = Math.Clamp(value.Done, 0, 1).ToString("0.000", CultureInfo.InvariantCulture);
                Line(output, $"progress {done} {OneLine(value.Doing)}: {OneLine(value.Detail)}");
            }
        }
    }
}
