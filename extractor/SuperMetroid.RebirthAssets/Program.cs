using System.Runtime.InteropServices;
using Rebirth.Values;
using SuperMetroid.AssetExtraction.Engine;

namespace SuperMetroid.RebirthAssets;

/// <summary>
/// Makes the assets of Super Metroid Rebirth, the Godot game, from the player's own ROM. The game ships with none: on
/// a computer it ships with this program beside it, and when it finds no assets of this program's version it asks the
/// player for their ROM and runs this to make them. The Android game makes its own on the device, by the same door
/// (<see cref="AssetExtraction.Engine.RebirthAssets"/>).
/// </summary>
/// <remarks>
/// <para>
/// Usage: <c>SuperMetroidRebirthAssets --version</c> prints the version of the extractor, which tells the assets it
/// makes from another build's. <c>SuperMetroidRebirthAssets --setup-words</c> prints the words the game's setup shows,
/// in every language, as one object of JSON (<see cref="AssetExtraction.Engine.RebirthAssets.SetupWords"/>).
/// <c>SuperMetroidRebirthAssets &lt;rom&gt; &lt;assets folder&gt;</c> makes the assets
/// into the folder, printing each report of its progress as one line of JSON (the fields of
/// <see cref="RebirthAssetsProgress"/>). The ROM is read and never changed.
/// </para>
/// <para>
/// The game that runs it holds its input open: when that closes, because the game went away, the making is given up
/// and the program ends. What a making leaves half-done is removed by the next.
/// </para>
/// <para>
/// It exits with 0 when the assets are made; with <see cref="NotTheRom"/> when the file is not the supported ROM
/// (#4672), its error one line, the name among the setup's words of those that say why (#4834); with 1 and the whole
/// failure on any other.
/// </para>
/// </remarks>
internal static partial class Program
{
    /// <summary>Keeps Windows from putting up a dialog over an unhandled failure: the failure is printed and returned.</summary>
    [LibraryImport("kernel32.dll")]
    private static partial uint SetErrorMode(uint errorMode);

    /// <summary>The exit code that says the file given is not the supported ROM.</summary>
    private const int NotTheRom = 4;

    /// <summary>Makes the assets behind the no-dialog process boundary and returns a failing exit code on error.</summary>
    private static int Main(string[] args)
    {
        if (OperatingSystem.IsWindows())
            _ = SetErrorMode(0x0001 | 0x0002 | 0x8000);
        try
        {
            // What it prints is read by the game as UTF-8, whatever the console's own code page: the setup's words are
            // in every language (#4834).
            var utf8 = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
            Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
            if (args is ["--version"])
            {
                Console.WriteLine(AssetExtraction.Engine.RebirthAssets.Version);
                return 0;
            }

            if (args is ["--setup-words"])
            {
                Console.WriteLine(AssetExtraction.Engine.RebirthAssets.SetupWords());
                return 0;
            }

            bool refuseCopies = args is [_, _, "--refuse-copies"];
            if (args.Length != 2 && !refuseCopies)
            {
                Console.Error.WriteLine("Usage: SuperMetroidRebirthAssets --version | SuperMetroidRebirthAssets --setup-words | SuperMetroidRebirthAssets <rom> <assets folder> [--refuse-copies]");
                return 2;
            }

            new Thread(EndWhenTheGameGoes) { IsBackground = true, Name = "Game watch" }.Start();
            AssetExtraction.Engine.RebirthAssets.Make(Path.GetFullPath(args[0]), Path.GetFullPath(args[1]), new Reports(), refuseCopies);
            return 0;
        }
        catch (Exception exception)
        {
            for (Exception? cause = exception; cause is not null; cause = cause.InnerException)
            {
                if (cause is AssetExtraction.Cartridge.UnsupportedCartridgeException notTheRom)
                {
                    Console.Error.WriteLine(AssetExtraction.Engine.RebirthAssets.RefusalWords(notTheRom));
                    return NotTheRom;
                }
            }

            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    /// <summary>Waits for the game to close this program's input, and then ends the program.</summary>
    private static void EndWhenTheGameGoes()
    {
        try
        {
            _ = Console.In.ReadToEnd();
            Console.Error.WriteLine("The game that asked for the assets went away; the making is given up.");
            Environment.Exit(3);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            Environment.Exit(1);
        }
    }

    /// <summary>Prints each report of the making as a line of JSON. The reports come one at a time.</summary>
    private sealed class Reports : IProgress<RebirthAssetsProgress>
    {
        /// <inheritdoc />
        public void Report(RebirthAssetsProgress value) => Console.WriteLine(value.Serialize());
    }
}
