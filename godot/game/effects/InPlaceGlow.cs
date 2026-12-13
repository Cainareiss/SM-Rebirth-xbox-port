using Engine.Actors.Components;
using Godot;

namespace Game.Effects;

/// <summary>
/// The glow of a picture drawn in place of an effect in depth (#4633 to #4637): with the 3D effects off, a shot, a blast,
/// what an enemy spits, a health pickup, the grapple beam or the charge flare shows the cartridge's
/// picture, and that picture gives off light as the effect it stands in for does: it shines over all of itself and
/// lights the room about it (<see cref="SurfaceEmission"/>), in the colours it is shown in: a hyper beam's shot shines
/// in the colours it cycles through, not those of the plasma beam it is pictured as. While the effect shows, its picture is made clear and the
/// glow with it, so the glow is given once and left. It gives way to a glow of the thing's own while that lights the
/// room from the picture shown (<see cref="SurfaceEmission.GivesWay"/>): a fireball's, glowing by its picture's map, but not
/// an effect's blast, whose glow goes by maps its pictures have none of. Presentation alone: nothing of play reads it.
/// </summary>
public static class InPlaceGlow
{
    /// <summary>
    /// The name a glow given to a visual takes, beside it, as Godot keeps it: a visual given no name of its own (an
    /// enemy's remains') is named by Godot with an "@" no name given may hold, which Godot changes as the glow is
    /// added; looked for by the name as given, a glow was never found and another was added every frame, a glow and a
    /// light more each frame, until a Skree killed by the Screw Attack lit the air about it white (#4890).
    /// </summary>
    private static string NameFor(ActorVisual visual) => $"{visual.Name}InPlaceGlow".ValidateNodeName();

    /// <summary>Gives <paramref name="visual"/> its glow, unless it has one.</summary>
    /// <exception cref="InvalidOperationException">The visual stands under nothing.</exception>
    public static void Give(ActorVisual visual)
    {
        ArgumentNullException.ThrowIfNull(visual);
        Node parent = visual.GetParent() ?? throw new InvalidOperationException($"The visual \"{visual.Name}\" stands under nothing to glow beside.");
        string name = NameFor(visual);
        if (parent.HasNode(name))
            return;
        parent.AddChild(new SurfaceEmission { Name = name, Visual = $"../{visual.Name}", ShinesPast = true, FollowsColours = true, GivesWay = true });
    }
}
