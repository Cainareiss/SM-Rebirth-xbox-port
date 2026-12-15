// Proves the host of mods' code (#4973), apart from the game: a Waver scripted in Luau against the same Waver in C#, in a
// box of a room, to the same places on every update; what a script may not do; and the time an update of each takes.
// Usage: ModHostProof. Exits 0 when every property holds, and 1 when one does not.
using System.Diagnostics;
using System.Runtime.InteropServices;
using Rebirth.Scripting;

return Boundary.Run(Proof.Run);

internal static partial class Boundary
{
    public static int Run(Func<int> run)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                SetErrorMode(0x0001 | 0x0002);
            return run();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.ToString());
            return 1;
        }
    }

    [LibraryImport("kernel32")]
    private static partial uint SetErrorMode(uint mode);
}

/// <summary>A Waver's body in a box, with the calls the game would offer.</summary>
internal sealed class Body
{
    public int X = 5_000_000, Y = 5_000_000, Facing = -1, Angle;
    public string Playing = "";
    public int Plays;

    public bool MoveAcross(int by) => Move(ref X, by);
    public bool MoveDown(int by) => Move(ref Y, by);
    public void Play(string name) { Playing = name; Plays++; }
    public static int Wave(int angle) => (int)(Math.Sin(angle % 256 * Math.PI / 128) * 4) << 16;

    private static bool Move(ref int place, int by)
    {
        int next = place + by;
        bool blocked = next is < 0 or > 16_000_000;
        place = Math.Clamp(next, 0, 16_000_000);
        return blocked;
    }

    public void Behave()
    {
        if (MoveAcross(Facing * 98304))
        {
            Facing = -Facing;
            Play(Facing < 0 ? "steady_left" : "steady_right");
        }
        else
        {
            bool met = MoveDown(Wave(Angle + 128));
            Angle = (met ? Angle + 128 : Angle + 2) % 256;
        }

        if (Angle % 128 == 64)
            Play(Facing < 0 ? "spin_left" : "spin_right");
    }
}

internal static class Proof
{
    private static int _failed;

    public static int Run()
    {
        const int wavers = 32, updates = 20_000;
        using var mod = new LuauMod("proof");
        var bodies = new Dictionary<int, Body>();
        Body Of(ModValue value) => bodies.TryGetValue(value.Thing.Number, out Body? body) ? body : throw new InvalidOperationException("The thing is gone.");
        mod.Offer("enemy", "facing", (given, results) => { results[0] = ModValue.Of(Of(given[0]).Facing); return 1; });
        mod.Offer("enemy", "value", (given, results) => { results[0] = ModValue.Of(given[1].Text == "speed" ? 98304 : 2); return 1; });
        mod.Offer("enemy", "move_across", (given, results) => { results[0] = ModValue.Of(Of(given[0]).MoveAcross((int)given[1].Number)); return 1; });
        mod.Offer("enemy", "move_down", (given, results) => { results[0] = ModValue.Of(Of(given[0]).MoveDown((int)given[1].Number)); return 1; });
        mod.Offer("enemy", "wave", (given, results) => { results[0] = ModValue.Of(Body.Wave((int)given[1].Number)); return 1; });
        mod.Offer("enemy", "play", (given, _) => { Of(given[0]).Play(given[1].Text); return 0; });
        mod.Offer("enemy", "turn_round", (given, _) => { Body body = Of(given[0]); body.Facing = -body.Facing; return 0; });

        int waver = mod.Load("waver.luau", File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "waver.luau")));
        int enter = mod.Find(waver, "on_enter_room")!.Value, behave = mod.Find(waver, "behave")!.Value;
        var things = new ModHandle[wavers];
        var plain = new Body[wavers];
        for (int at = 0; at < wavers; at++)
        {
            things[at] = mod.Make(waver, "enemy");
            bodies[things[at].Number] = new Body { Y = 5_000_000 + at * 1000 };
            plain[at] = new Body { Y = 5_000_000 + at * 1000 };
            mod.Call(enter, [ModValue.Of(things[at])], []);
            plain[at].Play("steady_left");
        }

        long scripted = 0, native = 0, worst = 0;
        bool same = true;
        for (int update = 0; update < updates; update++)
        {
            long start = Stopwatch.GetTimestamp();
            foreach (ModHandle thing in things)
                mod.Call(behave, [ModValue.Of(thing)], []);
            long middle = Stopwatch.GetTimestamp();
            foreach (Body body in plain)
                body.Behave();
            native += Stopwatch.GetTimestamp() - middle;
            scripted += middle - start;
            worst = Math.Max(worst, middle - start);
            for (int at = 0; at < wavers; at++)
            {
                Body a = bodies[things[at].Number], b = plain[at];
                same &= a.X == b.X && a.Y == b.Y && a.Facing == b.Facing && a.Playing == b.Playing && a.Plays == b.Plays;
            }
        }

        Check("the scripted Wavers and the C# ones agree on every update", same);
        double Micros(long ticks) => ticks * 1e6 / Stopwatch.Frequency;
        Console.WriteLine($"{wavers} Wavers: scripted {Micros(scripted) / updates:F2} us an update (worst {Micros(worst):F0}), C# {Micros(native) / updates:F2} us");

        Fails(mod, "an error names its file and line", "return { run = function()\n\n  local x = nil; return x.y end }", "bad.luau:3:");
        Fails(mod, "a file that does not compile names its line", "return {\n  run = = 1 }", "bad.luau:2:");
        Fails(mod, "a function of the game's that fails names the line that called it", "return { run = function(self)\n self:move_across('far') end }", "bad.luau:2:");
        Fails(mod, "a table the game did not make is not a thing", "return { run = function(self)\n self.move_across({}, 1) end }", "bad.luau:2:");
        Fails(mod, "the libraries are closed to a script", "math.floor = nil\nreturn {}", "bad.luau:1:");
        foreach (string name in new[] { "os", "io", "debug", "require", "loadstring", "print", "getfenv", "math.random", "collectgarbage" })
            Check($"a script has no {name}", Truth(mod, $"return {{ run = function() return {name} == nil end }}"));

        ModHandle gone = things[0];
        mod.Forget(gone);
        Check("a thing that is gone is an error, not a crash", Error(() => mod.Call(behave, [ModValue.Of(gone)], [])) is not null);

        using var hung = new LuauMod("hung");
        int loops = hung.Find(hung.Load("hang.luau", "return { run = function()\n while true do\n pcall(function() while true do end end) end end }"), "run")!.Value;
        new Thread(() => { Thread.Sleep(200); hung.Stop(); }).Start();
        string? stopped = Error(() => hung.Call(loops, [], []));
        Console.WriteLine($"  {stopped}");
        Check("a script that hangs is stopped by the player, its line named", stopped is not null && stopped.Contains("hang.luau:") && stopped.Contains("stopped by the player"));
        return _failed == 0 ? 0 : 1;
    }

    private static bool Truth(LuauMod mod, string source)
    {
        var results = new ModValue[1];
        mod.Call(mod.Find(mod.Load("asks.luau", source), "run")!.Value, [], results);
        return results[0].Boolean;
    }

    private static void Fails(LuauMod mod, string what, string source, string names)
    {
        string? error = Error(() =>
        {
            int module = mod.Load("bad.luau", source);
            mod.Call(mod.Find(module, "run")!.Value, [ModValue.Of(mod.Make(module, "enemy"))], []);
        });
        Console.WriteLine($"  {error}");
        Check(what, error is not null && error.Contains(names));
    }

    private static string? Error(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (ModCodeException exception)
        {
            return exception.Message;
        }
    }

    private static void Check(string what, bool holds)
    {
        Console.WriteLine($"{(holds ? "holds" : "FAILS")}: {what}");
        if (!holds)
            _failed++;
    }
}
