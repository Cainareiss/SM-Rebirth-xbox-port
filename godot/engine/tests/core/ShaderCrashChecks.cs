using System.Text;
using Engine.Content;
using Engine.Core;
using Engine.Shared;
using Engine.Tests.Content;
using Godot;

namespace Engine.Tests.Core;

/// <summary>Checks of what a start that ended drawing a shader leaves for the next (#4970).</summary>
public sealed class ShaderCrashChecks
{
    /// <summary>What was kept of the shader being drawn is there for the next start until it is cleared; a file that says nothing known leaves each fact empty.</summary>
    [Check]
    public void WhatWasBeingDrawnIsLeftUntilItIsCleared()
    {
        using var folder = new TempAssets();
        string file = Path.Combine(folder.Folder, "deeper", "drawing.txt");
        var crash = new ShaderCrash(file);
        Expect.True(crash.Left() is null, "nothing is left before anything is drawn");
        crash.Keep(ShaderCrash.Facts.ToDictionary(fact => fact, fact => $"the {fact}\nof it"));
        Expect.Equal("the shader of it", crash.Left()![ShaderCrash.Shader]);
        Expect.Equal("the system of it", crash.Left()![ShaderCrash.System]);
        crash.Clear();
        Expect.True(crash.Left() is null, "cleared, nothing is left");

        File.WriteAllText(file, "not what is kept");
        Expect.True(ShaderCrash.Facts.All(fact => crash.Left()![fact].Length == 0), "a file of something else gives no fact, and is a crash all the same");
    }

    /// <summary>A fault is found on the card the player's crash screen named, and on no other (#4960).</summary>
    [Check]
    public void AFaultIsOnTheCardsItNamesAlone()
    {
        Expect.True(CardFault.LightingIn3D.IsOn("PowerVR B-Series BXM-8-256"), "the card that crashed has it");
        foreach (string card in new[] { "", "Adreno (TM) 740", "Mali-G78", "PowerVR Rogue GE8320", "NVIDIA GeForce RTX 3090/PCIe/SSE2" })
            Expect.False(CardFault.LightingIn3D.IsOn(card));
    }

    /// <summary>The screen of a crash shows its facts, and continuing takes them and itself away and goes on once.</summary>
    [Check]
    public void TheScreenShowsTheFactsAndContinuingGoesOn()
    {
        using TempAssets assets = new TempAssets().With("languages/test.json", $$"""
            { "{{ShaderCrashScreen.AskWords}}": "ask", "{{ShaderCrashScreen.UnknownWords}}": "unknown", "{{ShaderCrashScreen.ContinueWords}}": "go on",
              "{{ShaderCrashScreen.FactsWords}}": "{step}/{steps} {shader} {version} {shaders} {card} {driver} {renderer} {device} {system} {reason}" }
            """);
        var crash = new ShaderCrash(Path.Combine(assets.Folder, "drawing.txt"));
        crash.Keep(ShaderCrash.Facts.ToDictionary(fact => fact, fact => fact == ShaderCrash.Version ? "" : fact.ToUpperInvariant()));
        int wentOn = 0;
        var screen = ShaderCrashScreen.Of(GameText.Read(assets.Library, "languages/test.json"), crash, () => wentOn++);
        TestRunner.Stage.AddChild(screen);
        Expect.Equal("ask\n\nSTEP/STEPS SHADER unknown SHADERS CARD DRIVER RENDERER DEVICE SYSTEM unknown", screen.GetNode<Label>("Words").Text);
        screen._Input(new InputEventKey { Keycode = Key.Print, Pressed = true });
        Expect.Equal(0, wentOn);
        screen._Input(new InputEventKey { Keycode = Key.Enter, Pressed = true });
        Expect.Equal(1, wentOn);
        Expect.True(crash.Left() is null, "continuing takes the facts away");
        Expect.True(screen.GetParent() is null, "and the screen");
    }

    /// <summary>A native crash's report, Android's tombstone, is read for its signal, what the program said, and the calls of the thread that crashed alone.</summary>
    [Check]
    public void ANativeCrashsReportIsReadForTheThreadThatCrashed()
    {
        byte[] frame = [.. Field(1, 0x1234UL), .. Field(4, "glCompileShader"), .. Field(5, 16UL), .. Field(6, "/vendor/lib64/libGLESv2.so")];
        byte[] crashed = [.. Field(1, 42UL), .. Field(2, "GLThread"), .. Field(4, frame)], other = [.. Field(1, 7UL), .. Field(2, "main")];
        byte[] report =
        [
            .. Field(6, 42UL), .. Field(10, (byte[])[.. Field(1, 11UL), .. Field(2, "SIGSEGV"), .. Field(4, "SEGV_MAPERR"), .. Field(9, 0x20UL)]), .. Field(14, "gave up"),
            .. Field(16, (byte[])[.. Field(1, 7UL), .. Field(2, other)]), .. Field(16, (byte[])[.. Field(1, 42UL), .. Field(2, crashed)]),
        ];
        Expect.Equal(
            "signal SIGSEGV (SEGV_MAPERR), fault address 0x20\nabort message: gave up\nthread 42 \"GLThread\"\n  #00 /vendor/lib64/libGLESv2.so pc 1234 glCompileShader+16",
            LastExit.Summary(report).ReplaceLineEndings("\n"));
    }

    /// <summary>Why a run ended is taken out of what Android says of it, as a handheld said it.</summary>
    [Check]
    public void WhyARunEndedIsTakenOutOfWhatAndroidSays()
    {
        Expect.Equal("USER REQUESTED, status 0, stop org.supermetroid.rebirth due to installPackageLI", LastExit.Why(
            "ApplicationExitInfo(timestamp=12/15/26, 10:56 AM pid=27685 realUid=10163 packageUid=10163 definingUid=10163 user=0 process=org.supermetroid.rebirth reason=10 (USER REQUESTED) subreason=21 (FORCE STOP) status=0 importance=100 pss=310MB rss=404MB description=stop org.supermetroid.rebirth due to installPackageLI state=empty trace=null"));
        Expect.Equal("CRASH(NATIVE), status 11, crash", LastExit.Why(
            "ApplicationExitInfo(timestamp=12/15/26, 10:56 AM pid=1 realUid=1 packageUid=1 definingUid=1 user=0 process=p reason=5 (CRASH(NATIVE)) subreason=0 (UNKNOWN) status=11 importance=100 pss=1MB rss=2MB description=crash state=empty trace=android.os.ParcelFileDescriptor$AutoCloseInputStream@1"));
        Expect.Equal("said otherwise", LastExit.Why("said otherwise"));
    }

    private static byte[] Varint(ulong value)
    {
        var bytes = new List<byte>();
        for (; value > 0x7F; value >>= 7)
            bytes.Add((byte)(value | 0x80));
        bytes.Add((byte)value);
        return [.. bytes];
    }

    private static byte[] Field(int field, ulong value) => [.. Varint((ulong)field << 3), .. Varint(value)];

    private static byte[] Field(int field, string text) => Field(field, Encoding.UTF8.GetBytes(text));

    private static byte[] Field(int field, byte[] bytes) => [.. Varint(((ulong)field << 3) | 2), .. Varint((ulong)bytes.Length), .. bytes];

    /// <summary>The renderer Godot starts with is put into its file of settings, changed and taken out again, whatever else the file holds left as it is (#4791).</summary>
    [Check]
    public void TheRendererIsSetAmongGodotsOtherSettings()
    {
        using var settings = new ConfigFile();
        settings.SetValue("rendering", "textures/vram_compression/import_s3tc_bptc", true);
        Expect.True(Renderer.SetIn(settings, Renderer.Vulkan));
        Expect.False(Renderer.SetIn(settings, Renderer.Vulkan), "the same one changes nothing");
        Expect.Equal("forward_plus", settings.GetValue("rendering", "renderer/rendering_method").AsString());
        Expect.True(Renderer.SetIn(settings, Renderer.OpenGl));
        Expect.Equal(4, settings.GetSectionKeys("rendering").Length);
        Expect.True(Renderer.SetIn(settings, null));
        Expect.Equal("textures/vram_compression/import_s3tc_bptc", string.Join(" ", settings.GetSectionKeys("rendering")));
    }
}
