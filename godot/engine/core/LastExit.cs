using System.Text;
using Godot;

namespace Engine.Core;

/// <summary>
/// Why the system says the game's last run ended (#4970), where it keeps that: Android does, from version 11
/// (<c>ApplicationExitInfo</c>), and from version 13 the report of a crash in native code can be read whole, which names
/// the signal and the code that crashed, a graphics driver's among them (<see cref="Summary"/>).
/// </summary>
public static class LastExit
{
    /// <summary>The versions of Android that tell why a run ended, and that give the whole of its report to read at once.</summary>
    private const int TellsFrom = 11, ReportsFrom = 13;

    /// <summary>
    /// What the system says of how the last run ended, why on its first line and any report of a crash after it; null where
    /// it says nothing.
    /// </summary>
    public static string? Told()
    {
        if (OS.GetName() != "Android" || !int.TryParse(OS.GetVersion().Split('.')[0], out int version) || version < TellsFrom)
            return null;
        GodotObject context = Asked(Godot.Engine.GetSingleton("AndroidRuntime"), "getApplicationContext");
        GodotObject manager = Asked(context, "getSystemService", "activity");
        GodotObject exits = Asked(manager, "getHistoricalProcessExitReasons", context.Call("getPackageName"), 0, 1);
        if (exits.Call("size").AsInt32() == 0)
            return null;
        GodotObject last = Asked(exits, "get", 0);
        string told = last.Call("toString").AsString();
        if (version < ReportsFrom || last.Call("getTraceInputStream").AsGodotObject() is not { } report)
            return told;
        return $"{told}\n{Summary(report.Call("readAllBytes").AsByteArray())}";
    }

    /// <summary>The Java object <paramref name="of"/> answers <paramref name="method"/> with.</summary>
    private static GodotObject Asked(GodotObject of, string method, params Variant[] given) =>
        of.Call(method, given).AsGodotObject() ?? throw new InvalidOperationException($"Android answered {method} with nothing.");

    /// <summary>
    /// What a native crash's report says, a line each: the signal and where it struck, what the program said as it gave
    /// up if it said anything, and the calls the thread that crashed was in, the innermost first. The report is
    /// Android's tombstone, a protocol buffer (its <c>tombstone.proto</c>).
    /// </summary>
    public static string Summary(byte[] report)
    {
        ArgumentNullException.ThrowIfNull(report);
        const int crashedThread = 6, signal = 10, abortMessage = 14, threads = 16;
        List<(int Field, ulong Number, byte[] Bytes)> fields = [.. Fields(report)];
        var said = new StringBuilder();
        foreach ((int _, ulong _, byte[] bytes) in fields.Where(field => field.Field == signal))
        {
            List<(int Field, ulong Number, byte[] Bytes)> of = [.. Fields(bytes)];
            said.AppendLine($"signal {Text(of, 2)} ({Text(of, 4)}), fault address 0x{Number(of, 9):x}");
        }

        if (Text(fields, abortMessage) is { Length: > 0 } message)
            said.AppendLine($"abort message: {message}");
        ulong crashed = Number(fields, crashedThread);
        foreach ((int _, ulong _, byte[] entry) in fields.Where(field => field.Field == threads))
        {
            // An entry of a map: its key, the thread's number, and its value, the thread.
            List<(int Field, ulong Number, byte[] Bytes)> pair = [.. Fields(entry)];
            if (Number(pair, 1) != crashed)
                continue;
            List<(int Field, ulong Number, byte[] Bytes)> thread = [.. Fields(pair.First(field => field.Field == 2).Bytes)];
            said.AppendLine($"thread {crashed} \"{Text(thread, 2)}\"");
            int depth = 0;
            foreach ((int _, ulong _, byte[] frame) in thread.Where(field => field.Field == 4))
            {
                List<(int Field, ulong Number, byte[] Bytes)> call = [.. Fields(frame)];
                said.AppendLine($"  #{depth++:00} {Text(call, 6)} pc {Number(call, 1):x} {Text(call, 4)}+{Number(call, 5)}");
            }
        }

        return said.ToString().TrimEnd();
    }

    private static string Text(List<(int Field, ulong Number, byte[] Bytes)> of, int field) => Encoding.UTF8.GetString(of.FirstOrDefault(each => each.Field == field).Bytes ?? []);

    private static ulong Number(List<(int Field, ulong Number, byte[] Bytes)> of, int field) => of.FirstOrDefault(each => each.Field == field).Number;

    /// <summary>The fields of a protocol buffer's message in order, each with its number and, by its kind, the number or the bytes it holds.</summary>
    /// <exception cref="InvalidDataException">The message holds a field of a kind there is none of, or ends within one.</exception>
    private static IEnumerable<(int Field, ulong Number, byte[] Bytes)> Fields(byte[] message)
    {
        int at = 0;
        ulong Varint()
        {
            ulong value = 0;
            for (int shift = 0; ; shift += 7)
            {
                if (at >= message.Length)
                    throw new InvalidDataException("The crash report ends within a number.");
                byte part = message[at++];
                value |= (ulong)(part & 0x7F) << shift;
                if ((part & 0x80) == 0)
                    return value;
            }
        }

        byte[] Take(int count)
        {
            if (count > message.Length - at)
                throw new InvalidDataException("The crash report ends within a field.");
            byte[] taken = message[at..(at + count)];
            at += count;
            return taken;
        }

        while (at < message.Length)
        {
            ulong tag = Varint();
            int field = (int)(tag >> 3);
            yield return (tag & 7) switch
            {
                0 => (field, Varint(), []),
                1 => (field, BitConverter.ToUInt64(Take(8)), []),
                2 => (field, 0, Take((int)Varint())),
                5 => (field, BitConverter.ToUInt32(Take(4)), []),
                ulong kind => throw new InvalidDataException($"The crash report has a field of kind {kind}."),
            };
        }
    }
}
