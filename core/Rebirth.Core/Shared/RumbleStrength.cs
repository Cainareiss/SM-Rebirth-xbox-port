namespace Rebirth.Shared;

/// <summary>How hard something is felt in the player's hands: a controller's weak motor or its strong one.</summary>
public enum RumbleStrength
{
    /// <summary>Light: the weak motor, as a missile's explosion is felt.</summary>
    Light,

    /// <summary>Heavy: the strong motor, as a super missile's, a power bomb's and the escapes' explosions are felt.</summary>
    Heavy,
}
