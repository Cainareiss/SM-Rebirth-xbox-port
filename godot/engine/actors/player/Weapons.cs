using Engine.Content;
using Engine.Input;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

/// <summary>
/// The player's weapons: which is selected, its charge and cooldown, its cost, the limit on its live shots, and
/// launching its projectiles with a hit made from the weapon and whatever equipment is switched on. The game supplies
/// each weapon.
/// </summary>
public sealed class Weapons
{
    private readonly List<WeaponStats> _weapons = [];
    private readonly Dictionary<string, List<Projectile>> _live = new(StringComparer.Ordinal);

    /// <summary>What holds places in the weapons' pools: each firing, or each projectile, with what it left on ending.</summary>
    private readonly List<Held> _held = [];

    /// <summary>Places of a pool held by a firing or a projectile: until all its projectiles have ended and what they left is gone.</summary>
    private sealed class Held(string pool, int places, IReadOnlyList<int> numbers, int? placesLeftHeld = null)
    {
        public string Pool { get; } = pool;

        /// <summary>The name of the weapon whose firing holds them; empty for a projectile no weapon fired.</summary>
        public string Weapon { get; init; } = "";

        /// <summary>Whether a projectile it holds for is still out, one that holds no place (<see cref="ProjectileSettings.HoldsNoPlace"/>) aside.</summary>
        private bool ShotsOut => Shots.Any(Holds);

        /// <summary>Whether <paramref name="shot"/> holds its place: it is still out, and its settings do not give the place up.</summary>
        private static bool Holds(Projectile shot) => GodotObject.IsInstanceValid(shot) && !shot.HasEnded && !shot.Settings.HoldsNoPlace;

        /// <summary>How many places it holds: all it took while a projectile is out, and what is left holds after.</summary>
        public int Places => ShotsOut ? places : Math.Min(places, placesLeftHeld ?? places);

        /// <summary>
        /// The places it holds, by their numbers in the pool, counted from nought: all it took while a projectile is
        /// out, and after the lowest of them that what is left holds.
        /// </summary>
        public IReadOnlyList<int> Numbers => ShotsOut ? numbers : [.. numbers.Take(Places)];

        public List<Projectile> Shots { get; } = [];

        public List<Node> Left { get; } = [];

        /// <summary>Whether nothing holds them: a firing that could not be paid for, until the player's shots are reset.</summary>
        public bool ByNothing { get; init; }

        public bool StillHolds =>
            ByNothing || ShotsOut || Left.Any(GodotObject.IsInstanceValid);
    }

    /// <summary>
    /// Has what <paramref name="projectile"/> leaves as it ends go on holding its places until it is gone too, but
    /// for what it leaves when an enemy's answer ended it (<see cref="Projectile.EndedOnEnemy"/>): its places are
    /// free as it goes.
    /// </summary>
    private static void KeepWhatIsLeft(Held held, Projectile projectile) =>
        projectile.LeftOnEnding += left =>
        {
            if (!projectile.EndedOnEnemy)
                held.Left.Add(left);
        };

    /// <summary>How many places of <paramref name="pool"/> are held.</summary>
    public int PlacesHeld(string pool) => _held.Where(held => held.Pool == pool && held.StillHolds).Sum(held => held.Places);

    /// <summary>
    /// How far the count of each pool's places stands from the places held, as a game's count of the player's shots may
    /// stand from the shots it has out: a volley put out at once may put the count at its own number whatever else is
    /// out (<see cref="CountPlacesAs"/>), and a place taken over one held counts one more without giving up the one it
    /// took (<see cref="TakePlace"/>). Nothing for a pool the count agrees with.
    /// </summary>
    private readonly Dictionary<string, int> _countedOver = new(StringComparer.Ordinal);

    /// <summary>
    /// How many places of <paramref name="pool"/> are counted as held: those held, and what the count stands over them,
    /// never fewer than none, a count that would fall below none staying at none. What may be fired, and what a game
    /// lets loose into the pool's free places, go by this.
    /// </summary>
    public int PlacesCounted(string pool)
    {
        int held = PlacesHeld(pool), over = _countedOver.GetValueOrDefault(pool);
        if (held + over >= 0)
            return held + over;
        _countedOver[pool] = -held;
        return 0;
    }

    /// <summary>Puts the count of <paramref name="pool"/>'s places at <paramref name="count"/>, whatever is held: as a volley of that many shots put out at once counts them.</summary>
    public void CountPlacesAs(string pool, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        _countedOver[pool] = count - PlacesHeld(pool);
    }

    /// <summary>
    /// The lowest-numbered places of <paramref name="pool"/> that nothing holds, as many as are wanted or as there
    /// are: a pool's places are numbered from nought, and what is fired takes the lowest free.
    /// </summary>
    private int[] FreePlaces(string pool, int wanted)
    {
        HashSet<int> taken = [.. _held.Where(held => held.Pool == pool && held.StillHolds).SelectMany(held => held.Numbers)];
        return [.. Enumerable.Range(0, PlacesIn(pool)).Where(number => !taken.Contains(number)).Take(wanted)];
    }

    /// <summary>
    /// Where what holds a numbered place of <paramref name="pool"/> stands, the places counted from nought: the
    /// first of its shots still flying, or failing that the first thing they left that is still there. Null for a
    /// place nothing holds, and, where only a shot still flying is asked for, for a place held by what one left. A
    /// game that reads one of the player's shots by its place asks this.
    /// </summary>
    public PixelPosition? StandsIn(string pool, int place, bool flyingOnly = false)
    {
        Held? holder = _held.FirstOrDefault(held => held.Pool == pool && held.StillHolds && held.Numbers.Contains(place));
        if (holder is null)
            return null;
        if (holder.Shots.FirstOrDefault(shot => GodotObject.IsInstanceValid(shot) && !shot.HasEnded) is { } flying)
            return flying.Position;
        return flyingOnly ? null : holder.Left.Where(GodotObject.IsInstanceValid).OfType<Engine.Collision.ICollisionOwner>().FirstOrDefault()?.Position;
    }

    /// <summary>
    /// The number of the place <paramref name="shot"/> holds in its pool, counted from nought: the first, where its
    /// firing holds several. Null for a shot that holds none.
    /// </summary>
    public int? PlaceOf(Projectile shot)
    {
        foreach (Held held in _held)
        {
            if (held.Shots.Contains(shot))
                return held.Numbers.Count > 0 ? held.Numbers[0] : null;
        }

        return null;
    }

    /// <summary>
    /// <paramref name="shots"/> in the order of their places: the pools in the order the weapons first name them,
    /// within each the lower place first, and after all those that hold places any that hold none, in the order
    /// given. What tries the player's shots one after another, and stops at the first that meets, tries them so.
    /// </summary>
    public IEnumerable<Projectile> InPlaceOrder(IEnumerable<Projectile> shots)
    {
        ArgumentNullException.ThrowIfNull(shots);
        List<string> pools = [.. _weapons.Select(weapon => weapon.Pool).Distinct(StringComparer.Ordinal)];
        (int Pool, int Place) KeyOf(Projectile shot)
        {
            Held? held = _held.FirstOrDefault(held => held.Shots.Contains(shot));
            if (held is null || held.Numbers.Count == 0)
                return (int.MaxValue, int.MaxValue);
            int pool = pools.IndexOf(held.Pool);
            return (pool < 0 ? int.MaxValue - 1 : pool, held.Numbers[0]);
        }

        return shots.Select((shot, index) => (Shot: shot, Index: index, Key: KeyOf(shot)))
            .OrderBy(entry => entry.Key.Pool).ThenBy(entry => entry.Key.Place).ThenBy(entry => entry.Index)
            .Select(entry => entry.Shot);
    }

    /// <summary>How many places <paramref name="pool"/> has, as the weapons that share it give it.</summary>
    /// <exception cref="InvalidOperationException">No weapon shares the pool.</exception>
    public int PlacesIn(string pool) =>
        (_weapons.FirstOrDefault(weapon => weapon.Pool == pool) ?? throw new InvalidOperationException($"No weapon shares the pool \"{pool}\".")).MaxLive;

    /// <summary>
    /// Has a projectile that no weapon fired take a numbered place of <paramref name="pool"/> over, the places
    /// counted from nought: whatever holds the place, shots still flying and what shots left alike, is taken out of
    /// <paramref name="room"/> with no ending of its own, and the projectile holds the place until it has ended and
    /// what it left is gone. What a game launches into particular places of the player's shots, whatever is there.
    /// </summary>
    public void TakePlace(string pool, int place, Projectile projectile, Room room)
    {
        ArgumentNullException.ThrowIfNull(projectile);
        ArgumentNullException.ThrowIfNull(room);
        // A place taken over one held is counted once more, and the one it held is not given up from the count.
        if (_held.Any(held => held.Pool == pool && held.StillHolds && held.Numbers.Contains(place)))
            _countedOver[pool] = _countedOver.GetValueOrDefault(pool) + 1;
        ClearPlace(pool, place, room);
        var taken = new Held(pool, 1, [place]);
        taken.Shots.Add(projectile);
        KeepWhatIsLeft(taken, projectile);
        _held.Add(taken);
    }

    /// <summary>
    /// Empties a numbered place of <paramref name="pool"/>, the places counted from nought: whatever holds it, shots
    /// still flying and what shots left alike, is taken out of <paramref name="room"/> with no ending of its own. An
    /// empty place stays empty.
    /// </summary>
    public void ClearPlace(string pool, int place, Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (place < 0 || place >= PlacesIn(pool))
            throw new ArgumentOutOfRangeException(nameof(place), place, $"The pool \"{pool}\" has places 0 through {PlacesIn(pool) - 1}.");
        foreach (Held before in _held.Where(held => held.Pool == pool && held.StillHolds && held.Numbers.Contains(place)).ToList())
        {
            foreach (Projectile shot in before.Shots.Where(shot => GodotObject.IsInstanceValid(shot) && !shot.HasEnded))
                room.Remove(shot);
            foreach (Node left in before.Left.Where(GodotObject.IsInstanceValid))
            {
                if (left is IRoomEntity entity)
                    room.Remove(entity);
                else
                    left.QueueFree();
            }

            _held.Remove(before);
        }
    }

    /// <summary>Has <paramref name="projectiles"/> hold places of <paramref name="weapon"/>'s pool: together, or each its own.</summary>
    private void HoldPlaces(WeaponStats weapon, IReadOnlyList<Projectile> projectiles)
    {
        if (weapon.PlacesTaken > 0)
        {
            var together = new Held(weapon.Pool, weapon.PlacesTaken, FreePlaces(weapon.Pool, weapon.PlacesTaken), weapon.PlacesLeftHeld) { Weapon = weapon.Name };
            foreach (Projectile projectile in projectiles)
            {
                together.Shots.Add(projectile);
                KeepWhatIsLeft(together, projectile);
            }

            _held.Add(together);
            return;
        }

        foreach (Projectile projectile in projectiles)
        {
            var alone = new Held(weapon.Pool, 1, FreePlaces(weapon.Pool, 1)) { Weapon = weapon.Name };
            alone.Shots.Add(projectile);
            KeepWhatIsLeft(alone, projectile);
            _held.Add(alone);
        }
    }
    private Countdown _cooldown = Countdown.Over;
    private int _selected;
    private int _chargedFor;
    private int _heldFor;

    /// <summary>The weapons the player has, in the order they were added.</summary>
    public IReadOnlyList<WeaponStats> All => _weapons;

    /// <summary>The selected weapon, or null when the player has none.</summary>
    public WeaponStats? Selected => _weapons.Count > 0 ? _weapons[_selected] : null;

    /// <summary>How many updates the attack has been held toward a charged shot.</summary>
    public int ChargedFor => _chargedFor;

    /// <summary>Whether a charged shot is ready to be let go.</summary>
    public bool IsCharged => Selected is { ChargeUpdates: > 0 } weapon && _chargedFor >= weapon.ChargeUpdates;

    /// <summary>Gives the player a weapon.</summary>
    public void Add(WeaponStats weapon)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        if (_weapons.FirstOrDefault(other => other.Pool == weapon.Pool && other.MaxLive != weapon.MaxLive) is { } other)
            throw new InvalidOperationException(
                $"The weapons \"{other.Name}\" and \"{weapon.Name}\" share the pool \"{weapon.Pool}\" and give it {other.MaxLive} and {weapon.MaxLive} places.");
        _weapons.Add(weapon);
    }

    /// <summary>
    /// The player's weapons as their data now gives them, read again as what is laid over the assets changed: each in
    /// place of the weapon of its name, the selection, the charge and the wait standing as they were.
    /// </summary>
    /// <exception cref="InvalidOperationException">They are not the weapons the player has, each in its place.</exception>
    public void ReadAgain(IReadOnlyList<WeaponStats> weapons)
    {
        ArgumentNullException.ThrowIfNull(weapons);
        if (!weapons.Select(weapon => weapon.Name).SequenceEqual(_weapons.Select(weapon => weapon.Name), StringComparer.Ordinal))
            throw new InvalidOperationException(
                $"The weapons read again, {string.Join(", ", weapons.Select(weapon => weapon.Name))}, are not the player's, {string.Join(", ", _weapons.Select(weapon => weapon.Name))}.");
        _weapons.Clear();
        foreach (WeaponStats weapon in weapons)
            Add(weapon);
    }

    /// <summary>The weapon of the given name.</summary>
    /// <exception cref="ArgumentException">The player has no weapon of that name.</exception>
    public WeaponStats Named(string name) =>
        _weapons.FirstOrDefault(weapon => weapon.Name == name)
        ?? throw new ArgumentException($"The player has no weapon named \"{name}\".", nameof(name));

    /// <summary>
    /// Selects the weapon of the given name. A charge being built is the player's, not the selection's: it stands
    /// through a change of weapon, counted on only while a weapon that charges is selected, until it is let go or
    /// dropped (<see cref="DropCharge"/>).
    /// </summary>
    /// <exception cref="ArgumentException">The player has no weapon of that name.</exception>
    public void Select(string name)
    {
        int index = _weapons.FindIndex(weapon => weapon.Name == name);
        if (index < 0)
            throw new ArgumentException($"The player has no weapon named \"{name}\".", nameof(name));
        if (index == _selected)
            return;
        _selected = index;
        _heldFor = 0;
    }

    /// <summary>
    /// The live shots of the weapon named <paramref name="weapon"/>. One the room has let go of is none of them, though
    /// nothing has forgotten it yet (<see cref="StepCooldown"/>): an elevator's ride takes her shots, and fires nothing.
    /// </summary>
    public IReadOnlyList<Projectile> LiveOf(string weapon) =>
        _live.TryGetValue(weapon, out List<Projectile>? live) ? [.. live.Where(GodotObject.IsInstanceValid)] : [];

    /// <summary>Throws away any charge being built, as when the player is interrupted.</summary>
    public void DropCharge()
    {
        _chargedFor = 0;
        _heldFor = 0;
    }

    /// <summary>
    /// Plays one update: the cooldown moves on, and the selected weapon fires. One that charges fires a plain shot on
    /// the first update its attack is held, and as the attack is let go a charged one, or a plain one where it had not
    /// charged and the weapon says so. One that does not charge fires on a press, and while held as its data says;
    /// where its data says a press carries over, one seen on the update before (<see cref="Player.InputBefore"/>)
    /// is a press too.
    /// </summary>
    public void Step(Player player, GameInput input)
    {
        StepCooldown();
        WeaponStats? weapon = Selected;
        // With no weapon to use nothing fires, and a charge already built stands.
        if (weapon is null || !CanUse(weapon, player.Inventory))
            return;

        bool held = input.IsHeld(GameAction.Attack);
        if (weapon.Charges(player.Inventory))
        {
            _heldFor = 0;
            if (held)
            {
                _chargedFor++;
                if (_chargedFor == 1)
                    Fire(player, weapon, charged: false);
                return;
            }

            if (_chargedFor == 0)
                return;
            bool charged = _chargedFor >= weapon.ChargeUpdates;
            _chargedFor = 0;
            if (charged || weapon.PartChargeFires)
                Fire(player, weapon, charged);
            return;
        }

        // A weapon that does not charge leaves a charge already built as it stands. Its press is this update's, or
        // the one before's where its data says a press carries over.
        bool pressed = input.WasPressed(GameAction.Attack) || (weapon.PressCarriesOver && player.InputBefore.WasPressed(GameAction.Attack));
        int heldCooldown = weapon.HeldCooldownFor(player.Inventory);
        if (heldCooldown > 0)
        {
            // One that fires for as long as it is held fires only while held, whenever the wait allows. A shot the
            // hold alone fired leaves the longer wait; one the press fired, on its own update or carried to the
            // next, leaves the plain one.
            if (pressed)
                _heldFor = 0;
            if (held && Fire(player, weapon, charged: false) && !pressed)
                _cooldown = Countdown.Of(heldCooldown);
            return;
        }

        if (pressed)
        {
            _heldFor = 0;
            Fire(player, weapon, charged: false);
            return;
        }

        if (!held || weapon.RepeatsEvery == 0)
        {
            _heldFor = 0;
            return;
        }

        _heldFor++;
        if (_heldFor >= weapon.RepeatsEvery && Fire(player, weapon, charged: false))
            _heldFor = 0;
    }

    /// <summary>Makes the player wait at least <paramref name="updates"/> before the next shot, as something that has hold of them does.</summary>
    public void WaitAtLeast(int updates)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        if (_cooldown.Remaining < updates)
            _cooldown = Countdown.Of(updates);
    }

    /// <summary>Has the player wait at most <paramref name="updates"/> before the next shot: a longer wait is cut to it, a shorter one left.</summary>
    public void WaitAtMost(int updates)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        if (_cooldown.Remaining > updates)
            _cooldown = Countdown.Of(updates);
    }

    /// <summary>
    /// Sets the wait before the next shot to exactly <paramref name="updates"/>, shorter or longer than it stood, as
    /// something that takes the weapons over for a while does.
    /// </summary>
    public void SetWait(int updates)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        _cooldown = Countdown.Of(updates);
    }

    /// <summary>
    /// Resets the player's shots as they enter a room: the places held by nothing, those of firings that could not be
    /// paid for (<see cref="WeaponStats.HoldsPlaceUnpaid"/>), come free, and each pool's count is its places held again.
    /// </summary>
    public void ResetWithRoom()
    {
        _held.RemoveAll(held => held.ByNothing);
        _countedOver.Clear();
    }

    /// <summary>Moves the cooldown on by one update and forgets shots that have ended.</summary>
    public void StepCooldown()
    {
        _cooldown = _cooldown.Stepped();
        foreach (List<Projectile> live in _live.Values)
            live.RemoveAll(shot => !GodotObject.IsInstanceValid(shot) || shot.HasEnded);
        _held.RemoveAll(held => !held.StillHolds);
    }

    /// <summary>Whether the player can use a weapon: they have its equipment switched on.</summary>
    public static bool CanUse(WeaponStats weapon, Inventory inventory) =>
        weapon.Requires.Length == 0 || inventory.IsOn(weapon.Requires);

    /// <summary>
    /// Launches a shot of <paramref name="weapon"/> if the cooldown, the live limit and the cost allow it. Returns
    /// whether it was launched.
    /// </summary>
    public bool Fire(Player player, WeaponStats weapon, bool charged)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(weapon);

        // A state that launches nothing refuses it before anything else is asked or spent.
        if (!player.State.LaunchesShots)
            return false;

        // The wait holds it back, unless it is one the wait holds only while something of its pools is out.
        if (_cooldown.IsRunning && (weapon.UnwaitedWithNoneOut.Count == 0 || weapon.UnwaitedWithNoneOut.Any(pool => PlacesHeld(pool) > 0)))
            return false;
        if (!_live.TryGetValue(weapon.Name, out List<Projectile>? live))
            _live[weapon.Name] = live = [];
        IReadOnlyList<WeaponShot> shots = weapon.ShotsFor(player.Inventory, charged);
        int places = weapon.PlacesTaken > 0 ? weapon.PlacesTaken : shots.Count;
        if (weapon.MaxLive > 0 && PlacesCounted(weapon.Pool) + places > weapon.MaxLive)
            return false;

        // A weapon with a limit of its own is held back by its own firings still out, whatever its pool has free.
        if (weapon.MostOut > 0 && _held.Count(held => held.Weapon == weapon.Name && held.StillHolds) >= weapon.MostOut)
            return false;
        if (weapon.Cost > 0 && !player.Inventory.Spend(weapon.Costs, weapon.Cost))
        {
            // One whose data says so takes its places all the same, held by nothing, and waits an update longer.
            if (weapon.HoldsPlaceUnpaid)
            {
                _held.Add(new Held(weapon.Pool, places, FreePlaces(weapon.Pool, places)) { ByNothing = true });
                _cooldown = Countdown.Of(_cooldown.Remaining + 1);
            }

            return false;
        }

        (int across, int down) = player.AimDirection;
        PixelVelocity velocity = VelocityOf(player, weapon, across, down);
        Hit hit = weapon.HitFor(player.Inventory, charged) with { Direction = velocity.OverOneUpdate, Source = player };

        var launched = new List<Projectile>();
        foreach (WeaponShot shot in shots)
        {
            // A shot's projectiles start side by side across its line of travel.
            PixelOffset side = across != 0 && down == 0
                ? PixelOffset.FromWhole(0, shot.Side)
                : down != 0 && across == 0 ? PixelOffset.FromWhole(shot.Side, 0) : PixelOffset.FromWhole(shot.Side * -across * down, shot.Side);
            Projectile projectile = Make(weapon, shot, player.Room.Content);
            projectile.Launch(hit, player.MuzzlePoint + side, velocity, shot.Projectile, player);
            player.Room.Spawn(projectile);
            live.Add(projectile);
            launched.Add(projectile);
        }

        HoldPlaces(weapon, launched);

        string sound = weapon.SoundFor(player.Inventory, charged);
        if (sound.Length > 0)
            player.Room.Session.Sounds.Request(sound, channel: "weapons");
        _cooldown = Countdown.Of(weapon.CooldownFor(player.Inventory, charged));
        player.OnFired(weapon, launched);
        return true;
    }

    /// <summary>The speed a weapon gives a shot the player fires the way <paramref name="across"/> and <paramref name="down"/> say.</summary>
    private static PixelVelocity VelocityOf(Player player, WeaponStats weapon, int across, int down)
    {
        Pixels alongAxis = across != 0 && down != 0 ? weapon.DiagonalSpeed : weapon.Speed;
        var velocity = new PixelVelocity(alongAxis * across, alongAxis * down);
        return weapon.InheritsSpeed ? player.ShotVelocity(weapon, velocity, across, down) : velocity;
    }

    /// <summary>
    /// Launches one of the player's live shots anew from where it is, the way <paramref name="across"/> and
    /// <paramref name="down"/> say, at the speed its weapon gives a shot fired that way: for a shot that what it hit
    /// turned another way (<see cref="ITurnsShots"/>). It stays the player's, in the place it holds.
    /// </summary>
    /// <exception cref="InvalidOperationException">The shot is not a live one of the player's weapons.</exception>
    public void LaunchAnew(Player player, Projectile shot, int across, int down)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(shot);
        foreach ((string weapon, List<Projectile> live) in _live)
        {
            if (!live.Contains(shot))
                continue;
            shot.LaunchAnew(VelocityOf(player, Named(weapon), across, down));
            return;
        }

        throw new InvalidOperationException($"The shot \"{shot.Name}\" is to be launched anew and is not a live shot of the player's weapons.");
    }

    /// <summary>
    /// Has a projectile of the player's that is no weapon's shot become one of <paramref name="weapon"/>'s where it
    /// is, flying the way <paramref name="across"/> and <paramref name="down"/> say at the speed the weapon gives a
    /// shot fired that way: the one projectile, the middle one of a shot of several, that the weapon launches with
    /// the equipment <paramref name="on"/> switched on, charged or not, whatever the player has on now. The shot is
    /// a live one of the weapon and holds what places <paramref name="from"/> held among the player's shots, with no
    /// change to how many are held. What becomes of <paramref name="from"/> is its own class's to say. For a
    /// projectile of its own class that what it hit turned another way (<see cref="ITurnsShots"/>) and that goes on
    /// as a plain shot. Returns the shot.
    /// </summary>
    public Projectile Become(Player player, Projectile from, WeaponStats weapon, IReadOnlyCollection<string> on, bool charged, int across, int down)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(on);
        if (!_live.TryGetValue(weapon.Name, out List<Projectile>? live))
            _live[weapon.Name] = live = [];
        PixelVelocity velocity = VelocityOf(player, weapon, across, down);
        Hit hit = weapon.HitFor(on.Contains, charged) with { Direction = velocity.OverOneUpdate, Source = player };
        IReadOnlyList<WeaponShot> shots = weapon.ShotsFor(on.Contains, charged);
        WeaponShot shot = shots.FirstOrDefault(one => one.Side == 0) ?? shots[0];
        Projectile projectile = Make(weapon, shot, player.Room.Content);
        projectile.Launch(hit, from.Position, velocity, shot.Projectile, player);
        player.Room.Spawn(projectile);
        live.Add(projectile);

        // It takes over what places the other held, in the other's stead.
        foreach (Held held in _held.Where(held => held.Shots.Contains(from)))
        {
            held.Shots[held.Shots.IndexOf(from)] = projectile;
            KeepWhatIsLeft(held, projectile);
        }

        return projectile;
    }

    /// <summary>
    /// Launches one projectile of a weapon by hand, with its own place, speed and settings, counted among that
    /// weapon's live ones. For a player whose weapon can be let loose some way firing does not cover.
    /// </summary>
    public Projectile Launch(Player player, WeaponStats weapon, PixelPosition at, PixelVelocity velocity, ProjectileSettings settings)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(settings);
        if (!_live.TryGetValue(weapon.Name, out List<Projectile>? live))
            _live[weapon.Name] = live = [];
        Hit hit = weapon.HitFor(player.Inventory, charged: false) with { Direction = velocity.OverOneUpdate, Source = player };
        Projectile projectile = Make(weapon, player.Room.Content);
        projectile.Launch(hit, at, velocity, settings, player);
        player.Room.Spawn(projectile);
        live.Add(projectile);
        HoldPlaces(weapon, [projectile]);
        return projectile;
    }

    /// <summary>
    /// Makes a weapon's projectile for <paramref name="shot"/>: one of the shot's scene, or of the weapon's, which
    /// <paramref name="content"/> loads once and keeps, or a plain one.
    /// </summary>
    private static Projectile Make(WeaponStats weapon, WeaponShot shot, ContentLibrary content) =>
        Make(weapon, shot.Scene.Length > 0 ? shot.Scene : weapon.Scene, content);

    /// <summary>Makes a weapon's projectile: one of its scene, which <paramref name="content"/> loads once and keeps, or a plain one.</summary>
    private static Projectile Make(WeaponStats weapon, ContentLibrary content) => Make(weapon, weapon.Scene, content);

    /// <summary>Makes a projectile of <paramref name="weapon"/>'s: one of <paramref name="scene"/>, or a plain one where it names none.</summary>
    private static Projectile Make(WeaponStats weapon, string scene, ContentLibrary content)
    {
        if (scene.Length == 0)
            return new Projectile { Name = "Projectile" };
        Node root = content.LoadScene(scene).Instantiate();
        return root as Projectile
            ?? throw new InvalidOperationException($"The weapon \"{weapon.Name}\"'s projectile scene \"{scene}\" has a {root.GetType().Name} at its root, not a Projectile.");
    }
}
