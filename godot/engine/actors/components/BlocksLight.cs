using Engine.Collision;
using Engine.Shared;
using Godot;

namespace Engine.Actors.Components;

/// <summary>
/// A thing light does not pass (the experiment of #3999), as a closed door does: an occluder over one of its colliders,
/// casting the room's shadows as the terrain's solid tiles do, while that collider is enabled; none while it is not, as
/// when the door has opened. It stands where its thing stands. One a glow makes for itself (<see cref="OwnGlowMask"/>,
/// <see cref="SurfaceEmission.BlockedBy"/>) stops that glow's light alone. It tells its outline, as numbers, to its
/// room's light as it shapes itself (<see cref="World.ShadowOutlines"/>), for the light's fields, which make their
/// lights' shadows themselves (<see cref="World.LightFields"/>, #4737). Presentation alone: nothing of play reads it.
/// </summary>
public partial class BlocksLight : LightOccluder2D
{
    /// <summary>
    /// The occluder mask it casts for: every light of the room stops at it (each lists it among the occluders it takes
    /// shadows from) but its own thing's glow, which lies within it and would light nothing but the door itself.
    /// </summary>
    public const int Mask = 8;

    /// <summary>
    /// The occluder mask of what stops a glow's own light alone (<see cref="SurfaceEmission.BlockedBy"/>): Spore Spawn's
    /// shells, about the lights in his mouth (#4401), which no other light stops at.
    /// </summary>
    public const int OwnGlowMask = 256;

    public BlocksLight()
    {
        OccluderLightMask = Mask;
        Outlines = new World.ShadowOutlines(this);
    }

    /// <summary>Its outline, as numbers: the rectangle it blocks light over, as its polygon holds it, and the mask it casts for.</summary>
    internal World.ShadowOutlines Outlines { get; }

    /// <summary>The light of the room it is in, which its outline is among what casts in; none before it is in a room.</summary>
    private World.WorldLight? _castsIn;

    /// <summary>The collider whose rectangle blocks the light, from the thing.</summary>
    [Export]
    public NodePath Blocking { get; set; } = "../Solid";

    private Collider? _of;

    /// <summary>The rectangle it blocks light over, in its thing's pixels.</summary>
    internal PixelRect Covers => (_of ?? throw new InvalidOperationException($"\"{Name}\" blocks light over no collider yet.")).Rect;
    private PixelRect _shaped;

    /// <inheritdoc/>
    public override void _Ready() => _of = GetNode<Collider>(Blocking);

    /// <summary>The room it is in: the nearest above it; none before its thing has joined one.</summary>
    private World.Room? FindRoom()
    {
        for (Node? node = GetParent(); node is not null; node = node.GetParent())
        {
            if (node is World.Room room)
                return room;
        }

        return null;
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_of is not { } collider)
            return;
        World.WorldLight? light = _castsIn ?? FindRoom()?.Session.Light;
        Visible = collider.Enabled && (light?.Shows(World.Look.Lighting) ?? true);
        if (_castsIn is null && light is not null)
        {
            _castsIn = light;
            light.Cast(Outlines);
        }

        PixelRect rect = collider.Rect;
        if (Occluder is not null && rect == _shaped)
            return;
        _shaped = rect;
        Vector2[] corners = [new(rect.Left, rect.Top), new(rect.Right, rect.Top), new(rect.Right, rect.Bottom), new(rect.Left, rect.Bottom)];
        using var polygon = new OccluderPolygon2D
        {
            Polygon = corners,
            // Wound with the solid on the right, as the rock's outline is, and casting only on its far side as the rock's
            // does: the light falls on the thing itself and stops behind it.
            CullMode = World.TerrainShadows.FarSide,
        };
        Occluder = polygon;
        Outlines.Tell(0, [new World.ShadowOutlines.Line(corners, polygon.Closed, polygon.CullMode, OccluderLightMask)]);
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        _castsIn?.CastNoMore(Outlines);
        _castsIn = null;
    }
}
