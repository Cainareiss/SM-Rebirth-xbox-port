using Engine.Content;
using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// What a projectile leaves behind it as it flies, as a missile leaves its smoke and a beam its sparkles: effects that
/// stay where they are left, so many updates apart, which they are and where they lie by the step of its timeline the
/// projectile shows. Its settings name its data file, a file for each way it flies where the ways differ.
/// </summary>
/// <remarks>
/// <code>
/// { "first_after": 4, "every": 4,
///   "steps": [ { "leaves": [ { "effect": "shots/sparkle.json", "at": { "x": 0, "y": -8 } } ] }, { "leaves": [] } ] }
/// </code>
/// </remarks>
/// <param name="FirstAfter">On which of the projectile's updates it leaves the first.</param>
/// <param name="Every">How many updates pass from one to the next.</param>
/// <param name="Steps">What it leaves while each step of its timeline shows: the effect's data file, and where from the projectile.</param>
public sealed record ProjectileTrail(int FirstAfter, int Every, IReadOnlyList<IReadOnlyList<(string Effect, PixelOffset At)>> Steps)
{
    /// <summary>The trail the data file <paramref name="path"/> writes.</summary>
    /// <exception cref="ContentException">It is left after no updates.</exception>
    public static ProjectileTrail Read(ContentLibrary content, string path)
    {
        ArgumentNullException.ThrowIfNull(content);
        var data = new ProjectileTrailData();
        content.ReadData(path, data.Deserialize);
        return ContentLibrary.Made(path, () => data.FirstAfter > 0 && data.Every > 0
            ? new ProjectileTrail(data.FirstAfter, data.Every,
                [.. data.Steps.Select(step => (IReadOnlyList<(string, PixelOffset)>)[.. step.Leaves.Select(left => (left.Effect, PixelOffset.FromWhole(left.At.X, left.At.Y)))])])
            : throw new InvalidDataException("It is left after no updates."));
    }
}
