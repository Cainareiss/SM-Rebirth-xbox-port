using Rebirth.Values;

namespace Game.Randomizer;

/// <summary>
/// What an item gives as the randomizer's logic judges it (<see cref="Holdings.With"/>): the equipment it grants and the
/// capacity it raises, by how much; the game's item type's own, read from its data file.
/// </summary>
/// <param name="GrantsEquipment">The equipment it grants, by name; empty for none.</param>
/// <param name="Expands">The amount whose capacity it raises, by name; empty for none.</param>
/// <param name="ExpandsBy">How much it raises that capacity by.</param>
public sealed record ItemGrant(string GrantsEquipment, string Expands, int ExpandsBy)
{
    /// <summary>What the item type <paramref name="data"/> writes gives.</summary>
    public static ItemGrant Of(ItemTypeData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new ItemGrant(data.GrantsEquipment ?? "", data.Expands ?? "", data.ExpandsBy ?? 0);
    }
}
