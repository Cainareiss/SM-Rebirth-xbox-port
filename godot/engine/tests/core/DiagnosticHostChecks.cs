using Engine.Content;
using Engine.Core;

namespace Engine.Tests.Core;

/// <summary>Checks of what a diagnostic run's host says to it (#4907): each line it says, and every other refused.</summary>
public sealed class DiagnosticHostChecks
{
    [Check]
    public void EachLineTheHostSaysIsRead()
    {
        Expect.Equal(DiagnosticHost.Kind.Begin, DiagnosticHost.Parse("begin").Kind);

        DiagnosticHost.Message saving = DiagnosticHost.Parse("step saving");
        Expect.Equal(DiagnosticHost.Kind.Step, saving.Kind);
        Expect.Equal(DiagnosticWords.Saving, saving.Words);
        Expect.True(saving.Done is null);

        DiagnosticHost.Message packing = DiagnosticHost.Parse("step packing 37");
        Expect.Equal(DiagnosticWords.Packing, packing.Words);
        Expect.Equal(0.37, packing.Done);

        DiagnosticHost.Message done = DiagnosticHost.Parse(@"done C:\Games\Rebirth\diagnostics\2026-12-13_18-40-31\send");
        Expect.Equal(DiagnosticHost.Kind.Done, done.Kind);
        Expect.Equal(@"C:\Games\Rebirth\diagnostics\2026-12-13_18-40-31\send", done.Text);

        DiagnosticHost.Message failed = DiagnosticHost.Parse("failed wpr -start failed with 5: access denied");
        Expect.Equal(DiagnosticHost.Kind.Failed, failed.Kind);
        Expect.Equal("wpr -start failed with 5: access denied", failed.Text);
    }

    [Check]
    public void ALineTheHostDoesNotSayIsRefused()
    {
        Expect.Throws<InvalidDataException>(() => DiagnosticHost.Parse("step unknown"));
        Expect.Throws<InvalidDataException>(() => DiagnosticHost.Parse("step packing 101"));
        Expect.Throws<InvalidDataException>(() => DiagnosticHost.Parse("step packing -1"));
        Expect.Throws<InvalidDataException>(() => DiagnosticHost.Parse("begin now"));
        Expect.Throws<InvalidDataException>(() => DiagnosticHost.Parse("done"));
        Expect.Throws<InvalidDataException>(() => DiagnosticHost.Parse("hello"));
    }
}
