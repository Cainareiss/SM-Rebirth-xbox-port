using Engine.Content;

namespace Engine.Input;

/// <summary>
/// A rumble the player feels: how hard and for how many updates. It is felt only: nothing of play reads it, and what
/// plays it is the input source the player's actions come from (<see cref="IInputSource.Feel"/>).
/// </summary>
/// <remarks><code>{ "strength": "heavy", "updates": 30 }</code></remarks>
/// <param name="Strength">How hard it is felt.</param>
/// <param name="Updates">How many updates it lasts.</param>
public sealed record Rumble(RumbleStrength Strength, int Updates)
{
    /// <summary>The rumble <paramref name="data"/> writes.</summary>
    /// <exception cref="InvalidDataException">It has no length.</exception>
    public static Rumble From(RumbleData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Updates <= 0)
            throw new InvalidDataException("A rumble has no length.");
        return new Rumble(data.Strength, data.Updates);
    }
}
