using Engine.Actors;
using Engine.Collision;
using Engine.Shared;
using Rebirth.Scripting;

namespace Engine.Mods;

/// <summary>
/// An enemy whose behaviour is a mod's code (#4979): everything an enemy has is the base's, and each thing a particular
/// enemy adds is asked of the code, by the function of its name. A function the code leaves out does as the base does.
/// </summary>
/// <remarks>
/// The functions are <c>on_enter_room</c>, <c>behave</c>, <c>while_hurt</c>, <c>while_frozen</c>, <c>on_cue</c>,
/// <c>on_hurt</c>, <c>on_died</c>, <c>on_status_began</c>, <c>on_status_ended</c> and <c>on_touched_player</c>; each is
/// given the enemy, and what the base's gives beside it where that is text.
/// </remarks>
public partial class ScriptedEnemy : Enemy
{
    private const string Kind = "enemy";

    private ModThings? _mod;
    private ModHandle _self;
    private readonly Dictionary<string, int?> _functions = new(StringComparer.Ordinal);
    private int _module;

    /// <inheritdoc/>
    public override ScriptedEnemyValues Values => (ScriptedEnemyValues)base.Values;

    /// <inheritdoc/>
    protected override ScriptedEnemyValues NewValues() => new();

    /// <summary>What an enemy's code may do with it. Distances are numbers of pixels, held exactly to a 65536th.</summary>
    internal static void Offer(ModThings mod)
    {
        mod.Offer<ScriptedEnemy>(Kind, "number", (enemy, given) => ModValue.Of(enemy.NumberOf(given[0].Text)));
        mod.Offer<ScriptedEnemy>(Kind, "facing", (enemy, _) => ModValue.Of(enemy.Facing == Facing.Left ? -1.0 : 1.0));
        mod.Offer<ScriptedEnemy>(Kind, "turn_round", (enemy, _) => { enemy.Facing = enemy.Facing.Opposite(); });
        mod.Offer<ScriptedEnemy>(Kind, "play", (enemy, given) => { enemy.Play(given[0].Text); });
        mod.Offer<ScriptedEnemy>(Kind, "is_playing", (enemy, given) => ModValue.Of(enemy.Playing == given[0].Text));
        mod.Offer<ScriptedEnemy>(Kind, "animation_is_over", (enemy, _) => ModValue.Of(enemy.AnimationIsOver));
        mod.Offer<ScriptedEnemy>(Kind, "move_across", (enemy, given) =>
            ModValue.Of(enemy.Room.Mover.MoveAcross(enemy.Moving, Pixels.FromNumber(given[0].Number), MoveOptions.AmongBlocks).Blocked));
        mod.Offer<ScriptedEnemy>(Kind, "move_down", (enemy, given) =>
            ModValue.Of(enemy.Room.Mover.MoveDown(enemy.Moving, Pixels.FromNumber(given[0].Number), MoveOptions.AmongBlocks).Blocked));
    }

    private Collider Moving => Body ?? throw new InvalidOperationException($"The enemy \"{Name}\" has no body collider.");

    private double NumberOf(string name) =>
        Values.Numbers is { } numbers && numbers.TryGetValue(name, out double number)
            ? number
            : throw new ArgumentException($"{DataFile} gives no number \"{name}\".");

    /// <inheritdoc/>
    protected override void OnEnterRoom()
    {
        (_mod, _module) = Room.Content.LoadCode(Values.Code);
        _functions.Clear();
        _self = _mod.Add(_module, Kind, this);
        Ask("on_enter_room");
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        base._ExitTree();
        _mod?.Remove(_self);
        _mod = null;
    }

    /// <inheritdoc/>
    protected override void Behave() => Ask("behave");

    /// <inheritdoc/>
    protected override void WhileHurt()
    {
        if (!Ask("while_hurt"))
            base.WhileHurt();
    }

    /// <inheritdoc/>
    protected override void WhileFrozen()
    {
        if (!Ask("while_frozen"))
            base.WhileFrozen();
    }

    /// <inheritdoc/>
    protected override void OnCue(string cue)
    {
        if (!Ask("on_cue", cue))
            base.OnCue(cue);
    }

    /// <inheritdoc/>
    protected override void OnHurt(Hit hit, Collider part)
    {
        if (!Ask("on_hurt"))
            base.OnHurt(hit, part);
    }

    /// <inheritdoc/>
    protected override void OnDied()
    {
        if (!Ask("on_died"))
            base.OnDied();
    }

    /// <inheritdoc/>
    protected override void OnStatusBegan(string status)
    {
        if (!Ask("on_status_began", status))
            base.OnStatusBegan(status);
    }

    /// <inheritdoc/>
    protected override void OnStatusEnded(string status)
    {
        if (!Ask("on_status_ended", status))
            base.OnStatusEnded(status);
    }

    /// <inheritdoc/>
    protected override void OnTouchedPlayer()
    {
        if (!Ask("on_touched_player"))
            base.OnTouchedPlayer();
    }

    /// <summary>Calls the code's function of a name; false where it has none.</summary>
    private bool Ask(string name, string? word = null)
    {
        ModThings mod = _mod ?? throw new InvalidOperationException($"The enemy \"{Name}\" has not entered a room.");
        if (!_functions.TryGetValue(name, out int? function))
            _functions[name] = function = mod.Code.Find(_module, name);
        if (function is not { } found)
            return false;
        if (word is null)
            mod.Code.Call(found, [ModValue.Of(_self)], []);
        else
            mod.Code.Call(found, [ModValue.Of(_self), ModValue.Of(word)], []);
        return true;
    }
}
