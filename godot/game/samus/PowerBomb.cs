using Engine.Actors;
using Engine.Collision;
using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Game;

/// <summary>
/// One of Samus's power bombs: it lies where it was laid until its fuse runs out, and then its blast spreads out from
/// it as an oval wider than it is tall. On every update of the blast its hit lands on everything the blast reaches
/// that it has not hit lately, and on the blocks along the border of its reach; so what stays inside a blast long
/// enough is hit twice. An enemy is reached by its middle, as the cartridge's sweep of the enemies reaches it; a
/// door or gate only as the border of the reach passes over it, as the cartridge's react to the blocks the blast
/// bombs; anything else by the rectangle of the reach, but that what the enemies have launched is passed by: the few
/// of those the cartridge's blast catches ask it themselves (<see cref="Catches"/>).
/// </summary>
/// <remarks>
/// Its data gives how far the blast reaches across on each of its updates, one after another, from the update after
/// the fuse runs out; nought is an update on which it reaches nothing but the terrain where it lies, as while it
/// gathers. The blast ends on the update after the last of them.
/// <code>{ "fuse_updates": 60, "blast_reaches": [0, 0, 4, 4, 5, 6], "flash_blast_reaches": [4, 4, 5], "height_parts": 3, "width_parts": 4, "rehit_after": 48 }</code>
/// What is seen of a blast is given beside its reaches, update for update: the oval shown ("blast_ovals", how far
/// across, nought for none) and the colour it adds to everything inside it ("blast_glows", as red, green and blue
/// in one number), and the same for a crystal flash's blast ("flash_blast_ovals", "flash_blast_glows"). The ovals
/// are the cartridge's own, close to the blast's reach but not it, and the glow goes on fading after the blast has
/// done growing.
/// A blast that ends where the Samus who laid it lies may start a crystal flash. The bomb is then kept, holding its
/// place among her power bombs, until the flash's rise is done and the flash's own blast begins: that blast is this
/// bomb's too, from where she has risen to, by "flash_blast_reaches", the first of which it reaches on the update it
/// begins. It strikes no terrain and offers no flash.
/// </remarks>
public partial class PowerBomb : Projectile, IOpeningStep, IClosingStep
{
    private PowerBombValues? _values;

    /// <summary>The values its data file gives it.</summary>
    public PowerBombValues Values => _values ?? throw new InvalidOperationException($"{Name} has not read its data file.");

    /// <inheritdoc/>
    [Export(PropertyHint.File)]
    public string DataFile { get; set; } = "";

    /// <summary>A power bomb is not tried against the enemies' shots as her shots are.</summary>
    protected override bool MeetsShots => false;

    /// <summary>How many points the oval's outline is drawn with.</summary>
    private const int OvalPoints = 128;

    /// <summary>
    /// How far the blast reaches across, for the rest of an update's sweep of the enemies, once it has killed one that
    /// comes back: the cartridge's sweep keeps its reach across where a death leaves that enemy's mark of coming back,
    /// which is this much, or nothing for an enemy that stays dead.
    /// </summary>
    private const int ReachAfterRespawningKill = 1 << 14;

    private readonly Dictionary<IHittable, int> _reachedAt = [];
    private int _blastUpdate;
    private int _reach;
    private bool _blasting;

    /// <summary>Whether its blast is done and it waits to learn whether a crystal flash takes it.</summary>
    private bool _awaiting;

    /// <summary>Whether the blast it plays is a crystal flash's.</summary>
    private bool _flash;

    /// <summary>Whether the last reach of the blast it plays is done.</summary>
    private bool _over;

    /// <summary>
    /// Whether its blast, or the blast of the crystal flash it started, is under way: from the fuse's end, once the
    /// blast's own sound has been asked for, until its last reach is done. While it waits for a flash's rise no blast
    /// is under way.
    /// </summary>
    public bool IsExploding => _blasting && !_awaiting && !_over;

    /// <summary>
    /// The step of the blast's ovals and glows (<see cref="ShownOvals"/>, <see cref="ShownGlows"/>) shown now: the
    /// update the blast last played, from nought; -1 while none is, before the fuse is out, through a crystal flash's
    /// rise and once the blast is over.
    /// </summary>
    public int BlastShown => _blasting && !_awaiting && !_over ? _blastUpdate - 1 : -1;

    /// <summary>The ovals of the blast it plays, its own or a crystal flash's.</summary>
    public IReadOnlyList<int> ShownOvals => _flash ? Values.FlashBlastOvals : Values.BlastOvals;

    /// <summary>The glows of the blast it plays, its own or a crystal flash's.</summary>
    public IReadOnlyList<int> ShownGlows => _flash ? Values.FlashBlastGlows : Values.BlastGlows;

    /// <summary>
    /// How many updates it lies there before its blast begins: its values' fuse, unless a game's rule has laid it with a
    /// shorter one (<see cref="ShortenFuse"/>).
    /// </summary>
    public int FuseUpdates { get; private set; }

    /// <summary>Leaves its fuse no more than <paramref name="updates"/> updates long, as a game's rule that lays it with a shorter fuse does.</summary>
    public void ShortenFuse(int updates) => FuseUpdates = Math.Min(FuseUpdates, updates);

    /// <summary>How many updates are left of its fuse; nought once it is out.</summary>
    public int FuseLeft => _blasting ? 0 : Math.Max(0, FuseUpdates - Age);

    /// <summary>How far down an oval reaches that reaches <paramref name="across"/> across.</summary>
    public float DownOf(float across) => across * Values.HeightParts / Math.Max(1, Values.WidthParts);

    /// <summary>
    /// Whether the blast as it stands catches what lies at <paramref name="at"/>: nearer than its reach across, and
    /// than its reach down, as the cartridge's test that the few enemy shots which ask make (<c>$86:8D5C</c>, Draygon's
    /// goop among them). No blast under way catches nothing.
    /// </summary>
    public bool Catches(PixelPosition at)
    {
        if (!IsExploding || _blastUpdate == 0 || _reach <= 0)
            return false;
        int parts = Math.Max(1, Values.WidthParts);
        int down = (_reach * Values.HeightParts + (parts - 1) / 2) / parts;
        return Math.Abs(Position.X.Whole - at.X.Whole) < _reach && Math.Abs(Position.Y.Whole - at.Y.Whole) < down;
    }

    /// <inheritdoc/>
    protected override void OnLaunched(Room room)
    {
        // Its purple glows as it pulses, lighting nothing (the experiment of #3999): the extractor's map of its pictures
        // holds that purple alone, as pictured. Presentation alone.
        AddChild(new Engine.Actors.Components.SurfaceEmission { Name = "Glow", GlowsByMap = true, FollowsColours = true, Strength = 0 });
        LoadValues(room.Content);
        FuseUpdates = Values.FuseUpdates;

        // The blast's oval adds its colour to what lies beneath it, over everything of the room; or its explosion is
        // drawn anew, with effects in depth.
        Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        ZIndex = RoomDepth.Overlay;
        AddChild(new Effects.PowerBombInDepth());
    }

    /// <inheritdoc/>
    protected override void BeforeTravel(Room room)
    {
        // Blasting, it strikes the terrain along the border of its reach here, in the shots' own step.
        if (_blasting)
        {
            if (StrikesItsBorder)
                StrikeBorder(room, Hit);
            return;
        }

        Bomb.ThrowBall(this, FuseUpdates - Age);
        if (Age < FuseUpdates)
            return;

        // The fuse is out: the bomb is gone, and its blast takes its first step as the next update opens.
        // Its own sound is asked for before the blast is under way, which turns every other sound away.
        room.Session.Sounds.Request(Data.Sounds.PowerBombExplosion, channel: "explosions", priority: SoundPriority.Essential);
        // The blast is felt, heavy, for as long as it reaches out: one reach an update.
        room.Session.Sounds.RequestRumble(new Rumble(RumbleStrength.Heavy, Values.BlastReaches.Length));
        _blasting = true;
        StopShowing();
    }

    /// <summary>
    /// Plays one update of the blast as the update opens, before anyone acts: it reaches further, and once its
    /// reaches are done the bomb leaves. Its hit lands on the terrain along the border of its reach in the shots'
    /// own step, and on what it reaches as the update ends, as the cartridge's does.
    /// </summary>
    public void StepOpening(Room room)
    {
        if (!_blasting || _awaiting)
            return;

        int[] reaches = _flash ? Values.FlashBlastReaches : Values.BlastReaches;
        if (_blastUpdate >= reaches.Length)
        {
            // The blast is over before anything is asked for again.
            _over = true;
            _reach = 0;
            QueueRedraw();
            if (Launcher is not Samus samus)
            {
                Leave(room);
                return;
            }

            if (_flash)
            {
                samus.CrystalFlashBlastEnded();
                Leave(room);
                return;
            }

            // The blast's end offers a crystal flash to the Samus who laid it, should she lie exactly where it lay.
            // She says on this update whether one begins: the bomb waits for that, and leaves if none does.
            _awaiting = true;
            samus.PowerBombBlastEnded(this);
            return;
        }

        _reach = reaches[_blastUpdate];
        _blastUpdate++;
        QueueRedraw();
    }

    /// <summary>No crystal flash takes the bomb whose blast is done: it leaves.</summary>
    public void LeaveAfterBlast(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (_awaiting)
            Leave(room);
    }

    /// <summary>
    /// The crystal flash this bomb's blast started has finished its rise: the flash's own blast begins from
    /// <paramref name="at"/>, reaching its first reach on this update.
    /// </summary>
    /// <exception cref="InvalidOperationException">The bomb does not wait for a crystal flash, or its data gives the flash's blast no reach.</exception>
    public void BeginFlashBlast(PixelPosition at)
    {
        if (!_awaiting || Values.FlashBlastReaches.Length == 0)
            throw new InvalidOperationException("A power bomb begins a crystal flash's blast only while it waits for one, with reaches to give it.");
        Position = at;
        (_awaiting, _flash, _over, _reach, _blastUpdate) = (false, true, false, Values.FlashBlastReaches[0], 1);
        QueueRedraw();
    }

    /// <summary>
    /// As the update ends the blast's hit lands on what it reaches; a blast that has not grown from nothing reaches
    /// nothing.
    /// </summary>
    public void StepClosing(Room room)
    {
        if (!_blasting || _awaiting || _blastUpdate == 0 || _reach <= 0)
            return;
        int parts = Math.Max(1, Values.WidthParts);
        int across = _reach, down = (across * Values.HeightParts + (parts - 1) / 2) / parts;
        var blast = PixelRect.Around(Position.X.Whole, Position.Y.Whole, _reach, down);
        var lately = new HashSet<IHittable> { this };
        foreach ((IHittable reached, int at) in _reachedAt)
        {
            if (_blastUpdate - at < Values.RehitAfter)
                lately.Add(reached);
        }

        // An enemy the blast harms makes no cry, as on the cartridge.
        Hit hit = Hit with { Quiet = true };

        // The enemies are swept in the reverse of the order they take their turns in. One is reached when its middle
        // lies nearer than the reach both across and up and down, and from then on takes its turns however far from
        // the view it is. A kill changes the reach across for the rest of this update's sweep. One still in its own
        // wait after a hit is passed, as the cartridge's sweep passes an enemy whose invincibility runs: the blast's
        // own hit leaves it that wait (a power bomb's reaction's unhittable updates).
        foreach (Enemy enemy in room.Enemies.Reverse().ToList())
        {
            if (enemy.IsDead || enemy.IsSafeFromHits || !(enemy.IsHitBy(hit.Side) || enemy is Enemies.IReachedByBlast { IsReachedByBlast: true }))
                continue;
            if (Math.Abs(Position.X.Whole - enemy.Position.X.Whole) >= across || Math.Abs(Position.Y.Whole - enemy.Position.Y.Whole) >= down)
                continue;
            Collider? hurtbox = EntityNode.CollidersOf(enemy).FirstOrDefault(collider => collider.Enabled && collider.Role == ColliderRole.Hurtbox);
            if (hurtbox is null)
                continue;
            HitResult result = enemy.TakeHit(hit, hurtbox);
            if (result == HitResult.Ignored)
                continue;
            enemy.AlwaysActive = true;
            if (result == HitResult.Destroyed)
            {
                across = enemy.RespawnsWhenKilled ? ReachAfterRespawningKill : 0;
                Effects.DustCrumble.Begin(enemy);
            }
        }

        // What is neither an enemy nor a door or gate is reached by the rectangle of the reach. What the enemies
        // have launched is passed by: the few of it that a blast catches ask it themselves (Catches).
        foreach ((IHittable target, Collider _, HitResult result) in room.DeliverHit(
            hit, blast, from: Launcher, skipping: lately,
            landsOn: target => target is not (Enemy or Engine.World.Objects.Barrier or Projectile { Side: HitSide.Enemies })))
        {
            if (result != HitResult.Ignored)
                _reachedAt[target] = _blastUpdate;
        }
    }

    /// <summary>
    /// As the cartridge's blast does on every update it runs, strikes only the blocks on the border of its reach, held
    /// to the room: the top row left to right, the left column top to bottom, the bottom row left to right, the right
    /// column top to bottom, so each corner is struck twice and a reach of nought strikes the block it lies in four
    /// times. Its reach up and down here is its reach across in proportion, rounded down.
    /// </summary>
    /// <summary>
    /// Whether the blast strikes the border of its reach on this update: it has grown, and it is no crystal flash's,
    /// which strikes no terrain, nor a bomb's that waits.
    /// </summary>
    public bool StrikesItsBorder => _blasting && _blastUpdate > 0 && !_flash && !_awaiting;

    /// <summary>
    /// Strikes the border of the blast's reach as it stands with <paramref name="hit"/>, as its own strike does: what a
    /// Chainsaw shot does while the blast goes on, as the cartridge's Chainsaw runs the Power Bomb's own step (#4374).
    /// </summary>
    public void StrikeBorder(Room room, Hit hit)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(hit);
        StrikeBorder(room, Math.Max(0, _reach), hit);
    }

    private void StrikeBorder(Room room, int across, Hit hit)
    {
        Terrain terrain = room.Terrain;
        int tile = terrain.TileSize, down = across * Values.HeightParts / Math.Max(1, Values.WidthParts);
        int left = Math.Max(0, Position.X.Whole - across) / tile;
        int right = Math.Min(terrain.WidthInPixels / tile - 1, (Position.X.Whole + across) / tile);
        int top = Math.Max(0, Position.Y.Whole - down) / tile;
        int bottom = Math.Min(terrain.HeightInPixels / tile - 1, (Position.Y.Whole + down) / tile);
        for (int column = left; column <= right; column++)
            StrikeTile(room, column, top, hit);
        for (int row = top; row <= bottom; row++)
            StrikeTile(room, left, row, hit);
        for (int column = left; column <= right; column++)
            StrikeTile(room, column, bottom, hit);
        for (int row = top; row <= bottom; row++)
            StrikeTile(room, right, row, hit);
    }

    /// <summary>
    /// Lands the blast's hit on whatever block covers the tile at <paramref name="column"/>, <paramref name="row"/>, and
    /// on a door, a gate or an item that stands in that tile, which the cartridge's blast reaches only so.
    /// </summary>
    private void StrikeTile(Room room, int column, int row, Hit hit)
    {
        int tile = room.Terrain.TileSize;
        room.Terrain.TakeHit(hit, new PixelRect(column * tile, row * tile, 1, 1));
        var square = new PixelRect(column * tile, row * tile, tile, tile);
        room.DeliverHit(hit, square, from: Launcher, landsOn: target => target is Engine.World.Objects.Barrier);
        Engine.World.Objects.Item.StrikeIn(room, hit, square);
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        // What is shown is the oval and the colour of the update the blast last played; a bomb that waits through a
        // crystal flash's rise shows nothing, and with effects in depth its explosion is drawn anew (PowerBombInDepth).
        int shown = BlastShown;
        IReadOnlyList<int> ovals = ShownOvals, glows = ShownGlows;
        if (shown < 0 || shown >= ovals.Count || shown >= glows.Count || ovals[shown] <= 0
            || (GetParent() is Room room && room.Session.Light.Shows(Look.InDepth)))
            return;
        int glow = glows[shown];
        var colour = new Color(((glow >> 16) & 255) / 255f, ((glow >> 8) & 255) / 255f, (glow & 255) / 255f);
        float across = ovals[shown], down = DownOf(ovals[shown]);
        var points = new Vector2[OvalPoints];
        for (int point = 0; point < points.Length; point++)
        {
            float angle = Mathf.Tau * point / points.Length;
            points[point] = new Vector2(Mathf.Cos(angle) * across, Mathf.Sin(angle) * down);
        }

        DrawColoredPolygon(points, colour);
    }

    /// <summary>Reads its values from its data file.</summary>
    private void LoadValues(ContentLibrary content)
    {
        var values = new PowerBombValues();
        content.ReadData(DataFile, values.Deserialize);
        _values = values;
    }
}
