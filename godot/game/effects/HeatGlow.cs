using Engine.Shared;
using Engine.Ui;
using Engine.World;
using Godot;

namespace Game.Effects;

/// <summary>
/// The glow of a hot room's rock (the experiment of #3999): the rock's glowing colours, which the room's heat colour
/// effects pulse, give off light. Each of those effects shows its colours on this as on the room's tiles
/// (<see cref="GlowsWith"/>). What glows of the room's tiles in an effect's colours the asset extractor works out once
/// and writes beside the room's layout ("&lt;layout&gt;.&lt;effect&gt;.glow.png" for what lies in parts of tiles drawn
/// behind the room's things, ".glow_front.png" for what lies in parts drawn in front); this loads them. The glow is
/// drawn again over the tiles, added on and unshaded, each part at its own depth (behind what stands in the room, or in
/// front of it with the tiles' front parts), so it shines whatever the world's dark; and its light, the glow softened
/// on the graphics card (<see cref="Baked"/>), falls on the rock about it and on Samus, and shows in the room's air.
/// Each effect's glow pulses with how bright its step shows its colours against the pictures' own. A tile glows only
/// while it shows what it showed as the room began: a block broken or taken away, or a tile a patch changes, glows no
/// more, and its light goes with it, until it shows that picture again (a block grown back). What glows of the room's
/// backdrops glows the same way (#4394: the veins of Double Chamber's background, which the heat pulses, give off
/// light): the extractor writes it beside a backdrop's picture ("&lt;picture&gt;.&lt;effect&gt;.glow.png",
/// ".glow_front.png") where any of it glows, and it is drawn laid as the picture is, over it, its light thrown from
/// where the picture lies, scrolling with it. Presentation alone: nothing of play reads it.
/// </summary>
public partial class HeatGlow : Node2D, IPlaced, IRecoloured
{
    /// <summary>
    /// Its looks' uniforms, each named once: a name given as text is made a new name each time it is set, an
    /// object the collector must finalize.
    /// </summary>
    private static readonly StringName GainUniform = "gain";
    private static readonly StringName WayUniform = "way";

    /// <summary>How strongly a glowing pixel shines on itself, added over the tile it is.</summary>
    private const float Glow = 0.55f;

    /// <summary>How strongly what a backdrop glows shines and throws its light, as a share of its tiles': half (the owner's, 2026-12-03, #4394: "cut the glow in half").</summary>
    private const float BackdropShare = 0.5f;

    /// <summary>The room's heat colour effects, whose colours glow.</summary>
    [Export]
    public Godot.Collections.Array<NodePath> GlowsWith { get; set; } = [];

    /// <summary>Whether its light falls on what is about it; otherwise it shines on itself alone (Mother Brain's room's red lights).</summary>
    [Export]
    public bool Throws { get; set; } = true;

    /// <summary>
    /// How strongly its light falls on what is about it. A few small lights (Tourian's throbbing red lights, #4337) throw
    /// theirs stronger than glowing rock, as their light, softened, is spread from so few pixels.
    /// </summary>
    [Export]
    public float ThrowStrength { get; set; } = 2.2f;

    /// <summary>
    /// Whether it glows red as its effects show it (<see cref="RedAsShown"/>): the escape's red flashes, which turn the
    /// room's greys red, so that the room shines red in a flash and not between (#4284). Otherwise it glows in its
    /// pictures' own colours, as brightly as its effects show them.
    /// </summary>
    [Export]
    public bool GlowsRedAsShown { get; set; }

    /// <inheritdoc/>
    [Export]
    public Condition? PresentWhen { get; set; }

    private Room? _room;
    private bool _shownOn;

    /// <summary>The name of each effect it glows with, by the name the effect shows its colours under.</summary>
    private readonly Dictionary<string, string> _effectOf = [];

    /// <summary>Each effect it glows with, by the name it shows its colours under.</summary>
    private readonly Dictionary<string, ColourEffect> _effects = [];

    /// <summary>Each effect's glow, by the name it shows its colours under.</summary>
    private readonly Dictionary<string, Glowing> _glows = [];

    /// <summary>Each effect's glows of the room's backdrops, by the name it shows its colours under.</summary>
    private readonly Dictionary<string, List<Glowing>> _backdropGlows = [];

    /// <summary>Every glow it shows now: the tiles' and the backdrops'.</summary>
    private IEnumerable<Glowing> AllGlows => _glows.Values.Concat(_backdropGlows.Values.SelectMany(glows => glows));

    /// <summary>
    /// Every tile that glows in any effect's colours, with the picture it showed as the room began and whether it
    /// glows now: it does while it shows that picture.
    /// </summary>
    private readonly Dictionary<(int Row, int Column), (string Picture, bool Glows)> _tiles = [];

    /// <inheritdoc/>
    public override void _Ready()
    {
        _room = GetParent<Room>();
        Material = new CanvasItemMaterial
        {
            BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
            LightMode = CanvasItemMaterial.LightModeEnum.Unshaded,
        };
        // Over all the room's tiles and behind what stands in the room, as its air is; what glows of the tiles' parts
        // drawn in front of the room's things shines in front with them.
        ZIndex = RoomDepth.Air;
        ZAsRelative = false;
        LightMask = 0;
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        if (_room is { } room && _shownOn)
            room.Terrain.TilesChanged -= Follow;

        // What reads a softening's first pass lets go of it first: its viewports may be freed in either order.
        foreach (Glowing glow in AllGlows)
            glow.LetGo();
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_room is not { } room)
            return;

        // The room's effects are set up with the room, before anything in it is played: each shows its colours on
        // this from its next step on. The tiles are followed from then on.
        if (!_shownOn)
        {
            if (GlowsWith.Count == 0)
                throw new InvalidOperationException($"The heat glow \"{Name}\" of \"{room.Name}\" glows with no colour effect.");
            foreach (NodePath path in GlowsWith)
            {
                ColourEffect effect = GetNode<ColourEffect>(path);
                _effectOf[effect.Name] = effect.EffectName;
                _effects[effect.Name] = effect;
                effect.ShowOn(this);
            }

            room.Terrain.TilesChanged += Follow;
            _shownOn = true;
        }

        // With glows switched off, nothing of it shows, its light with it.
        Visible = room.Session.Light.Shows(Look.Lighting);
        // It lies over the tiles that glow, wherever they are shown: thrown with them as the room shakes (#4426).
        Position = room.Terrain.Position;

        // Drawn unshaded and added on, at its own strength; one red as shown gives back what the world's dark takes, so
        // a flash shows as plainly as on the cartridge (#4283).
        // A glow of its own, beyond the red the dark took, and the light it throws are given at the share every glow and
        // light is (#4673).
        Color plain = RedAsShown.Plain(room.Session.Light);
        float given = room.Session.Light.Given;
        foreach (Glowing glow in AllGlows)
        {
            float strength = (GlowsRedAsShown ? plain.R : Glow * given) * glow.Brightness * glow.Share;
            glow.Shine.SelfModulate = glow.FrontShine.SelfModulate = new Color(strength, strength, strength);
            glow.Throw(ThrowStrength * glow.Brightness * glow.Share * given);
        }
    }

    /// <inheritdoc/>
    public void Recolour(string source, IReadOnlyList<ColourSwap> swaps)
    {
        ArgumentNullException.ThrowIfNull(swaps);
        if (_room is not { } room)
            throw new InvalidOperationException($"The heat glow \"{Name}\" is shown colours before it is in a room.");

        // Its colours taken back as the effect ends, the effect's glow goes out. A step of a running effect that changes
        // no colour shows them as pictured, at their brightest: Mother Brain's room's red orbs at the top of their pulse,
        // which went dark there.
        if (swaps.Count == 0 && !(_effects.TryGetValue(source, out ColourEffect? running) && running.IsActive))
        {
            if (_glows.Remove(source, out Glowing? gone))
                gone.Free();
            if (_backdropGlows.Remove(source, out List<Glowing>? backdrops))
            {
                foreach (Glowing backdrop in backdrops)
                    backdrop.Free();
            }

            return;
        }

        if (!_glows.TryGetValue(source, out Glowing? glow))
        {
            string effect = _effectOf.TryGetValue(source, out string? named)
                ? named
                : throw new InvalidOperationException($"The heat glow \"{Name}\" is shown colours by \"{source}\", which it does not glow with.");
            string layout = room.Terrain.LayoutFile;
            string written = $"{layout[..^".json".Length]}.{effect}";
            glow = new Glowing(this, this, source, room.Session.Content.ReadPicture($"{written}.glow.png"), room.Session.Content.ReadPicture($"{written}.glow_front.png"));
            _glows[source] = glow;
            _backdropGlows[source] = [.. BackdropGlows(room, source, effect)];
            int size = room.Terrain.TileSize;
            foreach ((int row, int column) in glow.Tiles(size))
            {
                if (!_tiles.ContainsKey((row, column)))
                {
                    string picture = room.Terrain.PictureShownAt(row, column);
                    _tiles[(row, column)] = (picture, picture.Length > 0);
                }

                if (!_tiles[(row, column)].Glows)
                    glow.Show(row, column, size, glows: false);
            }

            glow.Changed();
        }

        foreach (Glowing shown in _backdropGlows[source].Prepend(glow))
        {
            if (GlowsRedAsShown)
            {
                // Its pixels show as red as the effect shows them, at full strength.
                shown.ShowColours(swaps);
                shown.Brightness = 1;
            }
            else
            {
                shown.Brightness = swaps.Count == 0 ? 1 : BrightnessOf(swaps);
            }
        }
    }

    /// <summary>
    /// The glows, in one effect's colours, of the room's backdrops whose pictures glow in them: each drawn under its
    /// backdrop, laid as its picture is, so it scrolls with it.
    /// </summary>
    /// <exception cref="InvalidOperationException">A backdrop whose picture glows steps through pictures: its glow is of its one picture.</exception>
    private IEnumerable<Glowing> BackdropGlows(Room room, string source, string effect)
    {
        foreach (Backdrop backdrop in room.GetChildren().OfType<Backdrop>())
        {
            string named = backdrop.PictureNamed;
            if (named.Length == 0)
                continue;
            string written = $"{named[..^".png".Length]}.{effect}";
            if (!room.Session.Content.Has($"{written}.glow.png"))
                continue;
            if (backdrop.MovingFile.Length > 0)
                throw new InvalidOperationException($"The backdrop \"{backdrop.Name}\" of \"{room.Name}\" glows in \"{effect}\" and steps through pictures; its glow is of one picture.");
            yield return new Glowing(this, backdrop, $"{source}{backdrop.Name}", room.Session.Content.ReadPicture($"{written}.glow.png"),
                room.Session.Content.ReadPicture($"{written}.glow_front.png"));
        }
    }

    /// <inheritdoc/>
    public bool ShowsPicturesIn(string place) => _room is { } room && room.Terrain.ShowsPicturesIn(place);

    /// <summary>Follows the room's tiles as they change: a glowing tile glows while it shows what it showed as the room began.</summary>
    private void Follow()
    {
        if (_room is not { } room)
            return;
        int size = room.Terrain.TileSize;
        var changed = new HashSet<Glowing>();
        foreach (((int row, int column), (string picture, bool glows)) in _tiles.ToList())
        {
            string now = room.Terrain.PictureShownAt(row, column);
            bool glowsNow = now.Length > 0 && now == picture;
            if (glowsNow == glows)
                continue;
            _tiles[(row, column)] = (picture, glowsNow);
            foreach (Glowing glow in _glows.Values)
            {
                if (glow.Show(row, column, size, glowsNow))
                    changed.Add(glow);
            }
        }

        foreach (Glowing glow in changed)
            glow.Changed();
    }

    /// <summary>How bright a step shows the glowing colours, against the colours as the pictures have them.</summary>
    private static float BrightnessOf(IReadOnlyList<ColourSwap> swaps)
    {
        float from = swaps.Average(swap => swap.From.Luminance), to = swaps.Average(swap => swap.To.Luminance * swap.To.A);
        return from > 0 ? to / from : 0;
    }

    /// <summary>Draws a backdrop's glow laid as the backdrop lays its picture, again each frame as the backdrop scrolls.</summary>
    private sealed partial class LaidGlow : Node2D
    {
        public Backdrop? Of { get; init; }

        public Texture2D? Map { get; init; }

        /// <inheritdoc/>
        public override void _Process(double delta) => QueueRedraw();

        /// <inheritdoc/>
        public override void _Draw()
        {
            if (Of is null || Map is null)
                throw new InvalidOperationException($"The backdrop glow \"{Name}\" is drawn before it is given its backdrop and map.");
            Of.DrawLaid(this, Map);
        }
    }

    /// <summary>
    /// One effect's glow of the room's tiles or of one of its backdrops: what shines behind the room's things and in
    /// front of them, as written and as it is now with the tiles that glow no more taken out, and the light softened
    /// from it.
    /// </summary>
    private sealed class Glowing
    {
        private readonly Image _behind, _front, _behindNow, _frontNow;
        private readonly ImageTexture _behindShown, _frontShown;

        /// <summary>
        /// The glow of <paramref name="on"/>: the heat glow itself for the room's tiles, drawn over them where they lie;
        /// or a backdrop, drawn under it, laid as its picture is and at the depth of its part in front for what lies in front.
        /// </summary>
        public Glowing(HeatGlow of, Node2D on, string name, Image behind, Image front)
        {
            (_behind, _front) = (behind, front);
            _behindNow = (Image)behind.Duplicate();
            _frontNow = (Image)front.Duplicate();
            _behindShown = ImageTexture.CreateFromImage(_behindNow);
            _frontShown = ImageTexture.CreateFromImage(_frontNow);
            Vector2 at = Vector2.Zero;
            if (on is Backdrop backdrop)
            {
                // Over the backdrop, as it lays its picture; what lies in front with its part in front.
                Shine = new LaidGlow { Name = $"{name}Shine", Of = backdrop, Map = _behindShown, Material = of.Material };
                FrontShine = new LaidGlow
                {
                    Name = $"{name}FrontShine", Of = backdrop, Map = _frontShown, Material = of.Material,
                    ZIndex = RoomDepth.BackdropInFront, ZAsRelative = false,
                };
                at = backdrop.LaidAt;
                Share = BackdropShare;
            }
            else
            {
                Shine = new Sprite2D { Name = $"{name}Shine", Texture = _behindShown, Centered = false, UseParentMaterial = true };
                FrontShine = new Sprite2D
                {
                    Name = $"{name}FrontShine", Texture = _frontShown, Centered = false, UseParentMaterial = true,
                    ZIndex = RoomDepth.TilesInFront, ZAsRelative = false,
                };
            }

            if (of.GlowsRedAsShown)
            {
                _look = RedAsShown.Made();
                (Shine.UseParentMaterial, FrontShine.UseParentMaterial) = (false, false);
                Shine.Material = FrontShine.Material = _look;
            }

            on.AddChild(Shine);
            on.AddChild(FrontShine);

            // A glow that throws no light has none, nor anything softening one; nor has a glow whose maps, as written,
            // hold no glowing pixel: a tile only ever glows again as it was written (Show), so it can never light. Its
            // light would light nothing and cost all its picture covers, the whole room's, on every pixel it falls on
            // (#4714: two of the Magdollite Tunnel's four). Where nothing is drawn (headless) no glow throws one: its
            // softening is never drawn, and has no picture to read back (#4903).
            if (!of.Throws || !Engine.Core.Renderer.Draws || !Glows(behind) && !Glows(front))
                return;
            var bake = new Baked(of, name, _behindShown, _frontShown);
            // Dark until its first softening is finished.
            var light = new PointLight2D
            {
                Name = $"{name}Light", Position = at + new Vector2(behind.GetWidth(), behind.GetHeight()) / 2, Height = 30,
                // The light is the glowing rock's own, spread from it: no rock stands between the two.
                ShadowEnabled = false, Enabled = false,
            };
            AirLight.ShowIn(light);
            on.AddChild(light);
            _thrown = (light, bake);
        }

        /// <summary>The light it throws and what softens it; none for a glow that throws no light.</summary>
        private readonly (PointLight2D Light, Baked Bake)? _thrown;

        /// <summary>Whether a written map holds a pixel that glows: one shown, in a colour, as its softening adds it.</summary>
        private static bool Glows(Image map)
        {
            if (map.GetFormat() != Image.Format.Rgba8)
                throw new InvalidOperationException($"A glow's map is held as {map.GetFormat()}, not {Image.Format.Rgba8}.");
            byte[] pixels = map.GetData();
            for (int at = 0; at < pixels.Length; at += 4)
            {
                if (pixels[at + 3] != 0 && (pixels[at] != 0 || pixels[at + 1] != 0 || pixels[at + 2] != 0))
                    return true;
            }

            return false;
        }

        /// <summary>Throws its light, if it throws one, as strongly as <paramref name="energy"/>, softened as it is now.</summary>
        public void Throw(float energy)
        {
            if (_thrown is not { } thrown)
                return;
            thrown.Light.Energy = energy;
            if (!thrown.Bake.Step())
                return;
            // A light keeps a copy of its picture, made as it is handed one: handed the finished softening, fitted to
            // what of it is lit and laid where that lay about the map's middle, where the light stands (#4714), the
            // light copies it as it is now. A softening with nothing lit leaves the light off until one has.
            thrown.Light.Enabled = thrown.Bake.Lit is not null;
            if (thrown.Bake.Lit is { } lit)
                LightPictures.Cast(thrown.Light, lit, 1);
        }

        /// <summary>How a glow that shines red as shown is drawn; null for one in its pictures' own colours.</summary>
        private readonly ShaderMaterial? _look;

        /// <summary>Shows the colours its effect shows now on a glow that shines red as shown.</summary>
        public void ShowColours(IReadOnlyList<ColourSwap> swaps)
        {
            if (_look is null)
                throw new InvalidOperationException("A glow in its pictures' own colours is shown no colours.");
            RedAsShown.Show(_look, swaps);
        }

        public Node2D Shine { get; }

        public Node2D FrontShine { get; }

        public float Brightness { get; set; }

        /// <summary>Its share of the effect's strength: a backdrop's glow shines and throws less than the tiles'.</summary>
        public float Share { get; } = 1;

        /// <summary>The tiles, by row and column, that glow in its colours in either part.</summary>
        public IEnumerable<(int Row, int Column)> Tiles(int size)
        {
            var found = new HashSet<(int, int)>();
            foreach (Image image in (Image[])[_behind, _front])
            {
                byte[] pixels = image.GetData();
                int width = image.GetWidth();
                for (int i = 3; i < pixels.Length; i += 4)
                {
                    if (pixels[i] != 0)
                        found.Add(((i / 4) / width / size, (i / 4) % width / size));
                }
            }

            return found;
        }

        /// <summary>Shows a tile's glow as written, or takes it out; returns whether anything of it glows in its colours.</summary>
        public bool Show(int row, int column, int size, bool glows)
        {
            var area = new Rect2I(column * size, row * size, size, size);
            bool any = false;
            foreach ((Image written, Image now) in ((Image, Image)[])[(_behind, _behindNow), (_front, _frontNow)])
            {
                if (!written.GetRegion(area).IsInvisible())
                    any = true;
                if (glows)
                    now.BlitRect(written, area, area.Position);
                else
                    now.FillRect(area, new Color(0, 0, 0, 0));
            }

            return any;
        }

        /// <summary>Shows what glows as it is now, and softens its light again.</summary>
        public void Changed()
        {
            _behindShown.Update(_behindNow);
            _frontShown.Update(_frontNow);
            _thrown?.Bake.Again();
        }

        /// <summary>Has its softening's second pass let go of the first's picture, before either is freed.</summary>
        public void LetGo() => _thrown?.Bake.LetGo();

        public void Free()
        {
            LetGo();
            Shine.QueueFree();
            FrontShine.QueueFree();
            _thrown?.Light.QueueFree();
            _thrown?.Bake.Free();
        }
    }

    /// <summary>
    /// The light of a glow: what glows, both parts, softened on the graphics card in two passes, across then down
    /// (a bell's falloff some <c>Reach</c> pixels about each glowing pixel), brightened as so few pixels glow, and
    /// drawn again only when what glows changes. Each softening finished is read back, and cut to what of it is lit, into
    /// the picture its light is handed (<see cref="Lit"/>): a light handed a viewport's picture held its frame 17 to 120
    /// ms each time (#4326), one handed a picture of its own a fraction of a millisecond, and the reading back takes one
    /// to four.
    /// </summary>
    private sealed class Baked
    {
        /// <summary>How much brighter than the glowing pixels' own colours their softened light is laid down, as so few pixels glow.</summary>
        private const float Gain = 4f;

        private const string Code = "shader_type canvas_item;\n" + Body;

        /// <summary>The softening added over what the first pass has drawn: its second part's.</summary>
        private const string AddedCode = "shader_type canvas_item;\nrender_mode blend_add;\n" + Body;

        /// <summary>The softening's code but for its first lines, which say how it is laid down.</summary>
        private const string Body = """
            uniform vec2 way;
            uniform float gain = 1.0;
            void fragment() {
                vec3 sum = vec3(0.0);
                float weights = 0.0;
                for (int i = -21; i <= 21; i++) {
                    float at = float(i) * 2.0;
                    float weight = exp(-at * at / (2.0 * 14.0 * 14.0));
                    vec4 seen = texture(TEXTURE, UV + way * TEXTURE_PIXEL_SIZE * at);
                    sum += seen.rgb * seen.a * weight;
                    weights += weight;
                }
                COLOR = vec4(sum / weights * gain, 1.0);
            }
            """;

        private static readonly Shader Softening = new() { Code = Code };

        /// <summary>The softening added over what the first pass has drawn: its second part's, made once.</summary>
        private static readonly Shader AddedSoftening = new() { Code = AddedCode };

        private readonly SubViewport _across, _down;
        private int _toDraw;

        public Baked(Node of, string name, Texture2D behind, Texture2D front)
        {
            var size = new Vector2I(behind.GetWidth(), behind.GetHeight());
            _across = new SubViewport { Name = $"{name}Across", Size = size, TransparentBg = true, Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
            _down = new SubViewport { Name = $"{name}Down", Size = size, TransparentBg = true, Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
            var acrossLook = new ShaderMaterial { Shader = Softening };
            acrossLook.SetShaderParameter(WayUniform, new Vector2(1, 0));
            // Both parts are softened together: the first pass draws the part behind, and the part in front added over it.
            _across.AddChild(new Sprite2D { Texture = behind, Centered = false, Material = acrossLook });
            _across.AddChild(new Sprite2D { Texture = front, Centered = false, Material = Added(acrossLook) });
            var downLook = new ShaderMaterial { Shader = Softening };
            downLook.SetShaderParameter(WayUniform, new Vector2(0, 1));
            downLook.SetShaderParameter(GainUniform, Gain);
            _down.AddChild(new Sprite2D { Texture = _across.GetTexture(), Centered = false, Material = downLook });
            of.AddChild(_across);
            of.AddChild(_down);
        }

        /// <summary>How the softened light's picture is held: as the second pass draws it.</summary>
        private const Image.Format LightFormat = Image.Format.Rgba8;

        /// <summary>
        /// The softened light as last finished, cut to what of it is lit (<see cref="LightPictures.Fitted"/>) about the
        /// map's middle; null until the first softening is finished, and for one with nothing lit.
        /// </summary>
        public FittedPicture? Lit { get; private set; }

        /// <summary>
        /// Has the light softened again: across on the next update, down on that and the one after, so the second pass
        /// reads the first's, and finished on the update after those.
        /// </summary>
        public void Again() => _toDraw = 3;

        /// <summary>
        /// Draws what is still to be drawn of a softening, an update at a time; returns whether the softening was finished
        /// on the last update, when it is read into <see cref="Light"/>.
        /// </summary>
        public bool Step()
        {
            if (_toDraw <= 0)
                return false;
            _toDraw--;
            if (_toDraw == 0)
            {
                Image softened = _down.GetTexture().GetImage();
                if (softened.GetFormat() != LightFormat)
                    throw new InvalidOperationException($"A glow's softened light was drawn as {softened.GetFormat()}, not {LightFormat}.");
                Lit = LightPictures.Fitted(softened, new Vector2(softened.GetWidth(), softened.GetHeight()) / 2);
                return true;
            }

            if (_toDraw == 2)
                _across.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            _down.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            return false;
        }

        /// <summary>Has the second pass let go of the first's picture, before the first is freed.</summary>
        public void LetGo() => _down.GetChild<Sprite2D>(0).Texture = null;

        public void Free()
        {
            LetGo();
            _across.QueueFree();
            _down.QueueFree();
        }

        /// <summary>The second part's look: the same softening, added over the first part's.</summary>
        private static ShaderMaterial Added(ShaderMaterial softening)
        {
            var look = new ShaderMaterial { Shader = AddedSoftening };
            look.SetShaderParameter(WayUniform, softening.GetShaderParameter(WayUniform));
            return look;
        }
    }
}
