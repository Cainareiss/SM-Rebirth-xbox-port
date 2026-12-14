using Engine.Actors;
using Engine.Core;
using Game.Data;

namespace Game.Tests.Movies;

/// <summary>
/// What of the game is held against the cartridge's record of an update: results a player can observe, each read
/// from a member the game has for its own use. Nothing of the cartridge's own workings is compared (its poses, its
/// handlers, its places for things), and nothing is added to the game to be read here.
/// </summary>
/// <remarks>
/// <para>
/// Compared on every update of the cartridge's main loop: the random number. Compared on every update: which screen
/// the game is on where the cartridge's game state names one the game plays in a mode of its own
/// (<see cref="ModeOfState"/>). Compared on every update the cartridge
/// is in play: that the game is in play too, the room, Samus's place to the part of a pixel, her energy, reserves and
/// ammunition with their capacities, her equipment and beams owned and switched on, the view's place, and the places
/// of the enemies whose kinds are decided (<see cref="CartridgeEnemies"/>).
/// </para>
/// <para>
/// The random number is not compared on an update that goes on inside one of the cartridge's own (a door's scroll
/// while the next room loads, a wait for a frame of the display). The cartridge is then part-way through an update
/// whose length in frames is its hardware's time, and where in that stretch its main loop turns, and so draws, is
/// not something the game can know: the game draws on an update of its own choosing within the same stretch. How
/// many numbers are drawn is still held: a number too many or too few shows on the next update of the main loop.
/// </para>
/// <para>
/// Not compared yet, to be added as the movies need them: the escape's time, what enemies have launched, enemies'
/// health, and the game states not yet in <see cref="ModeOfState"/> (a door's scroll, the pause, the loading of a
/// game, the cinematics after the intro), which are added as a movie is seen to pass through each.
/// </para>
/// </remarks>
public sealed class MovieCheck
{
    /// <summary>The cartridge's amounts, each with its capacity, and the game's name for each.</summary>
    private static readonly (int Amount, int Capacity, string Name)[] AmountCells =
    [
        (Cartridge.Energy, Cartridge.EnergyCapacity, Amounts.Energy),
        (Cartridge.Reserve, Cartridge.ReserveCapacity, Amounts.ReserveEnergy),
        (Cartridge.Missiles, Cartridge.MissileCapacity, Amounts.Missiles),
        (Cartridge.SuperMissiles, Cartridge.SuperMissileCapacity, Amounts.SuperMissiles),
        (Cartridge.PowerBombs, Cartridge.PowerBombCapacity, Amounts.PowerBombs),
    ];

    /// <summary>
    /// The cartridge's game states that are a screen the game plays in a mode of its own, with that mode: the mode in
    /// control must be of that type as an update of the state ends.
    /// </summary>
    private static readonly Dictionary<int, Type> ModeOfState = new()
    {
        [0x01] = typeof(Menus.TitleMode),
        [0x02] = typeof(Menus.OptionsMode),
        [0x04] = typeof(Menus.FileSelectMode),
        [0x1e] = typeof(Cinematics.Intro),
    };

    private readonly MovieTrace _trace;
    private readonly SortedSet<int> _undecided = [];

    /// <summary>A check against <paramref name="trace"/>.</summary>
    public MovieCheck(MovieTrace trace)
    {
        ArgumentNullException.ThrowIfNull(trace);
        _trace = trace;
    }

    /// <summary>The kinds of enemy the cartridge has had in its list, in play, that <see cref="CartridgeEnemies"/> does not decide.</summary>
    public IReadOnlyCollection<int> UndecidedEnemyKinds => _undecided;

    /// <summary>The game as it stands, in a line, for a report.</summary>
    public static string Describe(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        string line = $"{ModeNames(session.Mode)}; random {RandomOf(session):X4}";
        if (PlayOf(session) is not { } playing)
            return line;
        Player samus = session.Player;
        return $"{line}; {playing.Room.SceneFilePath}; Samus {Place(samus.Position.X)},{Place(samus.Position.Y)}" +
            $" {samus.State.GetType().Name} {samus.Form} facing {samus.Facing} aim {samus.Aim}" +
            $" speed {Speed(samus.Velocity.X)},{Speed(samus.Velocity.Y)} dash {Speed(samus.DashSpeed)} {samus.Steering}" +
            $"; view {session.Camera.Left},{session.Camera.Top}";
    }

    /// <summary>
    /// What stands in the room the game is playing, each thing in a line, for a report: its enemies, and what has been
    /// launched in it. Nothing when the game is not in play.
    /// </summary>
    public static IEnumerable<string> DescribeRoom(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (PlayOf(session) is not { } playing)
            yield break;
        foreach (Enemy enemy in playing.Room.Enemies)
        {
            yield return $"  {enemy.Name} ({enemy.GetType().Name}) at {Place(enemy.Position.X)},{Place(enemy.Position.Y)}" +
                (enemy.IsDead ? ", dead" : "") + (enemy.IsFrozen ? ", frozen" : "");
        }

        foreach (Projectile projectile in playing.Room.Projectiles)
        {
            yield return $"  {projectile.Name} ({projectile.GetType().Name}, {projectile.Side}) at {Place(projectile.Position.X)},{Place(projectile.Position.Y)}" +
                $" speed {Speed(projectile.Velocity.X)},{Speed(projectile.Velocity.Y)}";
        }
    }

    /// <summary>
    /// How <paramref name="session"/> differs from the cartridge's record last read (<see cref="MovieTrace.ReadTo"/>),
    /// the record of <paramref name="update"/>, each difference in a line with both values; none when they agree.
    /// </summary>
    public IReadOnlyList<string> Differences(GameSession session, MovieUpdate update)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(update);
        var differences = new List<string>();
        int random = _trace.Word(Cartridge.Random);
        if (update.Kind != MovieUpdate.Continuation && random != RandomOf(session))
            differences.Add($"the random number: the cartridge has {random:X4}, the game {RandomOf(session):X4}");
        int state = _trace.Word(Cartridge.GameState);
        if (ModeOfState.TryGetValue(state, out Type? mode) && session.Mode.GetType() != mode)
            differences.Add($"the screen: the cartridge's game state is {state:X2}, which the game plays in {mode.Name}; the game is in {ModeNames(session.Mode)}");
        if (state != Cartridge.InPlay)
            return differences;

        if (PlayOf(session) is not { } playing)
        {
            differences.Add($"the cartridge is in play; the game is in {ModeNames(session.Mode)}");
            return differences;
        }

        string room = CartridgeRooms.SceneOf(_trace.Word(Cartridge.Room));
        if (room != playing.Room.SceneFilePath)
        {
            // Everything else of play is of another room: only the room is reported.
            differences.Add($"the room: the cartridge is in {room}, the game in {playing.Room.SceneFilePath}");
            return differences;
        }

        Player samus = session.Player;
        Compare(differences, "Samus's place across", $"{_trace.Word(Cartridge.SamusX)}.{_trace.Word(Cartridge.SamusXPart):X4}", Place(samus.Position.X));
        Compare(differences, "Samus's place down", $"{_trace.Word(Cartridge.SamusY)}.{_trace.Word(Cartridge.SamusYPart):X4}", Place(samus.Position.Y));
        foreach ((int amount, int capacity, string name) in AmountCells)
        {
            // The cartridge keeps its counts in signed words: one drained below nought is read so.
            Compare(differences, $"the amount \"{name}\"", (short)_trace.Word(amount), samus.Inventory.Amount(name));
            Compare(differences, $"the capacity of \"{name}\"", _trace.Word(capacity), samus.Inventory.Capacity(name));
        }

        foreach ((string name, bool owned, bool on) in Game.Saves.CartridgeSave.EquipmentOf(
            _trace.Word(Cartridge.EquipmentOn), _trace.Word(Cartridge.EquipmentOwned), _trace.Word(Cartridge.BeamsOn), _trace.Word(Cartridge.BeamsOwned)))
        {
            Compare(differences, $"whether \"{name}\" is owned", owned, samus.Inventory.Owns(name));
            Compare(differences, $"whether \"{name}\" is switched on", on, samus.Inventory.IsOn(name));
        }

        Compare(differences, "the view's left edge", _trace.Word(Cartridge.ViewX), session.Camera.Left);
        Compare(differences, "the view's top edge", _trace.Word(Cartridge.ViewY), session.Camera.Top);
        CompareEnemies(differences, playing);
        return differences;
    }

    /// <summary>
    /// The enemies of the kinds decided, as sets of places: the cartridge's entries of each type against the room's living
    /// enemies of it. Of a room the game plays in parts, only the cartridge's enemies on the side played are compared
    /// (<see cref="CartridgeRooms.OnSidePlayed"/>).
    /// </summary>
    private void CompareEnemies(List<string> differences, PlayingMode playing)
    {
        var kept = new SortedDictionary<string, List<(int X, int Y)>>(StringComparer.Ordinal);
        foreach (CartridgeEnemies.Kind kind in CartridgeEnemies.Kinds.Values)
        {
            if (kind.GameType is { } type)
                kept.TryAdd(type, []);
        }

        var parts = new CartridgeEnemies.PartsWalk();
        for (int place = 0; place < Cartridge.EnemyPlaces; place++)
        {
            int at = Cartridge.Enemies + place * Cartridge.EnemyStride;
            int kind = _trace.Word(at + Cartridge.EnemyKind);
            // An empty place holds none, and nor does one marked for deletion: it is emptied on the next update.
            if (kind == 0 || (_trace.Word(at + Cartridge.EnemyProperties) & Cartridge.EnemyMarkedForDeletion) != 0)
                continue;
            if (!CartridgeEnemies.Kinds.TryGetValue(kind, out CartridgeEnemies.Kind? how))
                _undecided.Add(kind);
            else if (how.GameType is { } type && !parts.IsPart(kind, how) &&
                CartridgeRooms.OnSidePlayed(playing.Room.SceneFilePath, playing.Room.Version?.LayoutFile ?? "",
                    _trace.Word(at + Cartridge.EnemyX), _trace.Word(at + Cartridge.EnemyY)))
                kept[type].Add((_trace.Word(at + Cartridge.EnemyX), _trace.Word(at + Cartridge.EnemyY)));
        }

        foreach ((string type, List<(int X, int Y)> places) in kept)
        {
            var played = playing.Room.Enemies.Where(enemy => !enemy.IsDead && enemy.GetType().Name == type)
                .Select(enemy => (X: enemy.Position.X.Whole & 0xffff, Y: enemy.Position.Y.Whole & 0xffff)).Order().ToList();
            places.Sort();
            if (!places.SequenceEqual(played))
                differences.Add($"the places of the enemies \"{type}\": the cartridge has [{string.Join(" ", places)}], the game [{string.Join(" ", played)}]");
        }
    }

    private static void Compare<T>(List<string> differences, string what, T cartridge, T game)
        where T : notnull
    {
        if (!cartridge.Equals(game))
            differences.Add($"{what}: the cartridge has {cartridge}, the game {game}");
    }

    /// <summary>A place as the cartridge writes one: whole pixels, a point, and the part of a pixel in four hexadecimal digits.</summary>
    private static string Place(Pixels place) => $"{place.Whole & 0xffff}.{place.Fraction:X4}";

    /// <summary>A speed as its size in pixels and parts of a pixel, with its sign before it.</summary>
    private static string Speed(Pixels speed)
    {
        Pixels size = speed.Abs();
        return $"{(speed.IsNegative ? "-" : "")}{size.Whole}.{size.Fraction:X4}";
    }

    /// <summary>The random number as the game has it: the sixteen bits the cartridge keeps.</summary>
    private static int RandomOf(GameSession session) => (int)(session.Random.Last.Number & 0xffff);

    /// <summary>The play the session is in or keeps beneath the mode in control; none when it is not in play.</summary>
    public static PlayingMode? PlayOf(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        for (GameMode? each = session.Mode; each is not null; each = each.Keeps)
        {
            if (each is PlayingMode playing)
                return playing;
        }

        return null;
    }

    private static string ModeNames(GameMode mode)
    {
        var names = new List<string>();
        for (GameMode? each = mode; each is not null; each = each.Keeps)
            names.Add(each.GetType().Name);
        return string.Join(" over ", names);
    }
}
