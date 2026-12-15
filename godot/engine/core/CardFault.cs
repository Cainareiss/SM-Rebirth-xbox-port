using Godot;

namespace Engine.Core;

/// <summary>
/// Something the driver of a graphics card is known to get wrong, and the cards whose driver does: what is drawn another
/// way on those cards alone, and left as it is on every other. A fault no one way of drawing avoids on every card is one
/// of these, not a change to what everyone is drawn. What draws the thing asks whether the fault is here
/// (<see cref="IsHere"/>), and so does the drawing of the shaders before play (<see cref="ShaderSetup"/>), which would
/// meet it first. A card is added by the name the screen of a crashed shader shows for it (<see cref="ShaderCrash"/>).
/// </summary>
/// <param name="Cards">The cards, each by a part of the name its driver gives.</param>
public sealed record CardFault(IReadOnlyList<string> Cards)
{
    /// <summary>
    /// Drawing anything in 3D with Godot's own lighting ends the program, in the Compatibility renderer, as its shader
    /// is compiled (#4960; godotengine/godot#91916 and #104640). A 3D shader that is <c>unshaded</c> draws.
    /// </summary>
    public static readonly CardFault LightingIn3D = new(["PowerVR B-Series BXM-8-256"]);

    private static readonly Lazy<string> Card = new(RenderingServer.GetVideoAdapterName);

    /// <summary>Whether the card the game is drawn with is one that has the fault.</summary>
    public bool IsHere => IsOn(Card.Value);

    /// <summary>Whether the card its driver names <paramref name="card"/> has the fault.</summary>
    public bool IsOn(string card) => Cards.Any(one => card.Contains(one, StringComparison.Ordinal));
}
