using Engine.Actors.Components;
using Engine.Tests;
using Game.Effects;
using Godot;

namespace Game.Tests;

/// <summary>Checks of the glow given a picture drawn in place of an effect in depth (<see cref="InPlaceGlow"/>).</summary>
public sealed class InPlaceGlowChecks
{
    /// <summary>
    /// A visual given its glow every frame has one glow, its own name or one Godot gave it: an enemy's remains', named by
    /// Godot, took another glow and light every frame, until a Skree killed by the Screw Attack lit the air white (#4890).
    /// </summary>
    [Check]
    public void AVisualGivenItsGlowEveryFrameHasOneNamedOrNot()
    {
        foreach (string? name in new[] { "Visual", null })
        {
            var thing = new Node2D();
            try
            {
                var visual = new ActorVisual();
                if (name is not null)
                    visual.Name = name;
                thing.AddChild(visual);
                for (int frame = 0; frame < 5; frame++)
                    InPlaceGlow.Give(visual);
                Expect.Equal(1, thing.GetChildren().OfType<SurfaceEmission>().Count());
            }
            finally
            {
                thing.Free();
            }
        }
    }
}
