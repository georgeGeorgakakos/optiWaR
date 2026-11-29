using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>
/// Marks the war leaves on the map: tank tracks in the dirt, scorch marks where things
/// blew up, and burnt-out wrecks and rubble that smoke for a while before clearing.
/// Purely cosmetic; nothing here touches the simulation.
/// </summary>
public partial class Battlefield : Node3D
{
    public static Battlefield Instance { get; private set; }

    private const int MaxTracks = 1600;
    private const float TrackLife = 30f;
    private const float ScorchLife = 120f;
    private const float WreckLife = 45f;

    private TerrainView _terrain;
    private MultiMesh _tracks;
    private readonly float[] _trackBorn = new float[MaxTracks];
    private int _nextTrack;
    private float _time, _fadeTimer;
    private readonly List<(Node3D node, float born, float life)> _temporary = new();
    /// <summary>Rubble of destroyed buildings: stays for the rest of the battle unless something is built on it.</summary>
    private readonly List<(Node3D node, Rect2 cells)> _rubble = new();
    private const int MaxDecals = 160;
    private int _decals;
    private static Texture2D _scorchAlb, _scorchOrm;
    private static StandardMaterial3D _charred;

    public static Battlefield Create(TerrainView terrain)
    {
        var b = new Battlefield { Name = "Battlefield", _terrain = terrain };
        b._tracks = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new PlaneMesh { Size = new Vector2(0.34f, 0.2f) },
            InstanceCount = MaxTracks,
            VisibleInstanceCount = 0,
        };
        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.16f, 0.13f, 0.09f),
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 1f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        b.AddChild(new MultiMeshInstance3D
        {
            Name = "Tracks",
            Multimesh = b._tracks,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        Instance = b;
        return b;
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        _fadeTimer += (float)delta;
        if (_fadeTimer > 0.5f)
        {
            _fadeTimer = 0f;
            int count = _tracks.VisibleInstanceCount;
            for (int i = 0; i < count; i++)
            {
                float age = _time - _trackBorn[i];
                float a = Mathf.Clamp(1f - age / TrackLife, 0f, 1f) * 0.55f;
                _tracks.SetInstanceColor(i, new Color(1, 1, 1, a));
            }
        }
        for (int i = _temporary.Count - 1; i >= 0; i--)
        {
            var (node, born, life) = _temporary[i];
            float age = _time - born;
            if (!IsInstanceValid(node)) { _temporary.RemoveAt(i); continue; }
            if (age > life)
            {
                if (node is Decal) _decals--;
                node.QueueFree();
                _temporary.RemoveAt(i);
            }
            else if (node is Decal d && life < 10000f)
            {
                d.Modulate = new Color(1, 1, 1, Mathf.Clamp((life - age) / 10f, 0f, 1f));
            }
            else if (age > life - 3f)
            {
                // Wrecks sink into the ground before disappearing.
                node.Position += Vector3.Down * (float)delta * 0.5f;
            }
        }
    }

    /// <summary>Height of the ground under a world-space point.</summary>
    public float GroundAt(Vector3 world) => _terrain.GroundAt(new Vec2(world.X, world.Z));

    /// <summary>A pair of tread prints under a tracked vehicle.</summary>
    public void AddTrack(Vector3 centre, float yaw, float halfWidth)
    {
        if (Rts.UI.Settings.Quality == 0) return;
        var basis = new Basis(Vector3.Up, yaw);
        foreach (float side in new[] { -1f, 1f })
        {
            var p = centre + basis * new Vector3(0, 0, side * halfWidth);
            p.Y = _terrain.GroundAt(new Vec2(p.X, p.Z)) + 0.025f;
            int i = _nextTrack;
            _nextTrack = (_nextTrack + 1) % MaxTracks;
            _tracks.SetInstanceTransform(i, new Transform3D(basis, p));
            _tracks.SetInstanceColor(i, new Color(1, 1, 1, 0.55f));
            _trackBorn[i] = _time;
            if (_tracks.VisibleInstanceCount < MaxTracks) _tracks.VisibleInstanceCount = Mathf.Max(_tracks.VisibleInstanceCount, i + 1);
        }
    }

    /// <summary>Blackened ground where something exploded.</summary>
    public void AddScorch(Vector3 at, float radius, float life = ScorchLife)
    {
        if (_decals >= MaxDecals) RemoveOldestDecal();
        _decals++;
        EnsureScorch();
        var d = new Decal
        {
            TextureAlbedo = _scorchAlb,
            TextureOrm = _scorchOrm,
            Size = new Vector3(radius * 2f, 3f, radius * 2f),
            Position = new Vector3(at.X, _terrain.GroundAt(new Vec2(at.X, at.Z)), at.Z),
            RotationDegrees = new Vector3(0, GD.Randf() * 360f, 0),
            UpperFade = 0.3f,
            LowerFade = 0.3f,
        };
        AddChild(d);
        _temporary.Add((d, _time, life));
    }

    /// <summary>
    /// Crater where a shell or bomb hit the ground: a dark blasted bowl with a ring of thrown-up
    /// earth (the normal map makes it read as a dent). Bomb craters stay for the whole battle.
    /// </summary>
    public void AddCrater(Vector3 at, float radius)
    {
        if (Rts.UI.Settings.Quality == 0) return;
        bool lasting = radius >= 1.2f;
        if (lasting) { AddLastingCrater(at, radius); return; }
        if (_decals >= MaxDecals) RemoveOldestDecal();
        _decals++;
        var d = CraterDecal(at, radius, GD.Randf() * 360f);
        AddChild(d);
        _temporary.Add((d, _time, 90f));
    }

    private int _lasting;

    /// <summary>Adds a node that stays for the whole battle (old wrecks from map battle damage).</summary>
    public void AddLasting(Node3D node) => AddChild(node);
    private const int MaxLasting = 220;

    /// <summary>A crater that stays for the rest of the battle (also used for the map's old craters).</summary>
    public void AddLastingCrater(Vector3 at, float radius, float yawDegrees = -1f)
    {
        if (_lasting >= MaxLasting) return;
        _lasting++;
        AddChild(CraterDecal(at, radius, yawDegrees < 0f ? GD.Randf() * 360f : yawDegrees));
    }

    /// <summary>An old scorch mark that never fades (map battle damage).</summary>
    public void AddLastingScorch(Vector3 at, float radius, float yawDegrees)
    {
        if (_lasting >= MaxLasting) return;
        _lasting++;
        EnsureScorch();
        AddChild(new Decal
        {
            TextureAlbedo = _scorchAlb,
            TextureOrm = _scorchOrm,
            Size = new Vector3(radius * 2f, 3f, radius * 2f),
            Position = new Vector3(at.X, _terrain.GroundAt(new Vec2(at.X, at.Z)), at.Z),
            RotationDegrees = new Vector3(0, yawDegrees, 0),
            UpperFade = 0.3f,
            LowerFade = 0.3f,
            AlbedoMix = 0.7f,
        });
    }

    private Decal CraterDecal(Vector3 at, float radius, float yaw)
    {
        EnsureCrater();
        return new Decal
        {
            TextureAlbedo = _craterAlb,
            TextureNormal = _craterNor,
            TextureOrm = _scorchOrm,
            Size = new Vector3(radius * 2.4f, 3f, radius * 2.4f),
            Position = new Vector3(at.X, _terrain.GroundAt(new Vec2(at.X, at.Z)), at.Z),
            RotationDegrees = new Vector3(0, yaw, 0),
            UpperFade = 0.3f,
            LowerFade = 0.3f,
        };
    }

    private static Texture2D _craterAlb, _craterNor;

    /// <summary>Procedural crater: charred centre, churned earth, a raised lighter rim and spatter.</summary>
    private static void EnsureCrater()
    {
        if (_craterAlb != null) return;
        EnsureScorch();
        const int size = 128;
        var noise = new FastNoiseLite { Seed = 73, Frequency = 0.07f, FractalOctaves = 3 };
        var rays = new FastNoiseLite { Seed = 9, Frequency = 0.9f };
        var alb = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var hgt = new float[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x - size / 2f) / (size / 2f), dy = (y - size / 2f) / (size / 2f);
            float n = noise.GetNoise2D(x, y);
            float d = Mathf.Sqrt(dx * dx + dy * dy) * (1f + n * 0.18f);
            float ang = Mathf.Atan2(dy, dx);
            float spatter = Mathf.Clamp(rays.GetNoise1D(ang * 20f) * 0.8f + 0.35f, 0f, 1f);
            // Height: bowl inside 0.55, rim peak at ~0.62, fading out by ~0.95.
            float h = d < 0.6f ? -Mathf.Cos(d / 0.6f * Mathf.Pi * 0.5f) * 0.9f + 0.25f * (d / 0.6f)
                     : Mathf.Max(0f, 0.25f * (1f - (d - 0.6f) / 0.35f));
            hgt[y * size + x] = h;
            Color c;
            float a;
            if (d < 0.6f)
            {
                c = new Color(0.05f, 0.042f, 0.035f).Lerp(new Color(0.16f, 0.12f, 0.08f), Mathf.Clamp(d / 0.6f + n * 0.3f, 0f, 1f));
                a = 0.95f;
            }
            else
            {
                float t = Mathf.Clamp((d - 0.6f) / 0.38f, 0f, 1f);
                c = new Color(0.26f, 0.2f, 0.13f).Lerp(new Color(0.1f, 0.08f, 0.06f), spatter * 0.6f);
                a = Mathf.Clamp((1f - t) * (0.55f + 0.45f * spatter), 0f, 1f) * 0.9f;
            }
            alb.SetPixel(x, y, new Color(c, a));
        }
        var nor = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        for (int y = 1; y < size - 1; y++)
        for (int x = 1; x < size - 1; x++)
        {
            float hx = hgt[y * size + x + 1] - hgt[y * size + x - 1];
            float hy = hgt[(y + 1) * size + x] - hgt[(y - 1) * size + x];
            var v = new Vector3(-hx * 6f, -hy * 6f, 1f).Normalized();
            nor.SetPixel(x, y, new Color(v.X * 0.5f + 0.5f, v.Y * 0.5f + 0.5f, v.Z * 0.5f + 0.5f, 1f));
        }
        alb.GenerateMipmaps();
        nor.GenerateMipmaps();
        _craterAlb = ImageTexture.CreateFromImage(alb);
        _craterNor = ImageTexture.CreateFromImage(nor);
    }

    private void RemoveOldestDecal()
    {
        for (int i = 0; i < _temporary.Count; i++)
        {
            if (_temporary[i].node is not Decal) continue;
            if (IsInstanceValid(_temporary[i].node)) _temporary[i].node.QueueFree();
            _temporary.RemoveAt(i);
            _decals--;
            return;
        }
    }

    // ------------------------------------------------------------- collapse

    /// <summary>
    /// A destroyed building comes down: it shudders, then sinks and leans into a cloud of dust while
    /// secondary explosions go off, and ends as a burning, then smoking, heap of charred rubble that
    /// stays on the battlefield (until something new is built on the spot).
    /// </summary>
    public void AddCollapse(EntityView dead, string style, Color teamColour, GameRoot root)
    {
        var model = ModelFactory.Build(dead.Def, style, teamColour);
        var ruin = new Node3D { Name = "Ruin_" + dead.Def.Id };
        ruin.AddChild(model.Root);
        ruin.Transform = dead.Transform;
        // Copy the facing of the original model (shipyards turn to face the water).
        var original = dead.GetChildOrNull<Node3D>(0);
        if (original != null) model.Root.Rotation = original.Rotation;
        if (model.Root.FindChild("TeamRing", true, false) is Node ring) ring.QueueFree();
        AddChild(ruin);

        float w = dead.Def.FootW * dead.Def.BuildingVisualScale, d = dead.Def.FootH * dead.Def.BuildingVisualScale;
        float height = Mathf.Max(1.5f, dead.BarHeight);
        var anim = new CollapseAnimation
        {
            Model = model.Root,
            Height = height,
            Width = w,
            Depth = d,
            Root = root,
            OnFinished = () => Char(model.Root),
        };
        ruin.AddChild(anim);
        ruin.AddChild(Effects.CollapseDust(w, d, 2.8f));

        // Burns for a while, then only smoke rises from the ruin.
        int points = Mathf.Clamp(dead.Def.FootW * dead.Def.FootH / 6, 1, 4);
        for (int i = 0; i < points; i++)
        {
            var at = new Vector3((GD.Randf() - 0.5f) * w * 0.6f, 0.4f, (GD.Randf() - 0.5f) * d * 0.6f);
            var smoke = Effects.Smoke(1.3f, true);
            smoke.Position = at;
            ruin.AddChild(new SmokeFade { Smoke = smoke, Life = 90f + GD.Randf() * 30f });
            ruin.AddChild(smoke);
            var fire = new SelfDestruct { Life = 18f + GD.Randf() * 10f, Position = at };
            fire.AddChild(Effects.Smoke(0.9f, false, fire: true));
            fire.AddChild(Effects.Sparks(0.6f));
            ruin.AddChild(fire);
        }
        if (Rts.UI.Settings.Quality >= 2)
        {
            var glow = new SelfDestruct { Life = 26f, Position = new Vector3(0, 0.8f, 0) };
            glow.AddChild(new FireLight { LightColor = new Color(1f, 0.5f, 0.18f), LightEnergy = 2.2f, OmniRange = Mathf.Max(w, d) + 3f, ShadowEnabled = false });
            ruin.AddChild(glow);
        }
        AddScorch(dead.Position, Mathf.Max(w, d) * 0.85f, 100000f);

        var cells = new Rect2(dead.Position.X - dead.Def.FootW / 2f, dead.Position.Z - dead.Def.FootH / 2f, dead.Def.FootW, dead.Def.FootH);
        _rubble.Add((ruin, cells));
    }

    /// <summary>Removes rubble where a new building is going up.</summary>
    public void ClearRubble(int cellX, int cellY, int w, int h)
    {
        var area = new Rect2(cellX, cellY, w, h);
        for (int i = _rubble.Count - 1; i >= 0; i--)
        {
            if (!_rubble[i].cells.Intersects(area)) continue;
            if (IsInstanceValid(_rubble[i].node)) _rubble[i].node.QueueFree();
            _rubble.RemoveAt(i);
        }
    }

    public int RubbleCount => _rubble.Count;

    /// <summary>A burnt-out copy of a destroyed vehicle or building, smoking for a while.</summary>
    public void AddWreck(EntityView dead, string style)
    {
        var model = ModelFactory.Build(dead.Def, style, new Color(0.2f, 0.2f, 0.2f));
        var wreck = new Node3D { Name = "Wreck" };
        wreck.AddChild(model.Root);
        Char(model.Root);
        // Remove the team ring from imported models.
        if (model.Root.FindChild("TeamRing", true, false) is Node ring) ring.QueueFree();

        // Views live in a layer at the world origin, so their local transform is the world one.
        wreck.Transform = dead.Transform;
        if (dead.IsBuilding)
        {
            // Collapsed: squashed down, slightly tilted.
            model.Root.Scale = new Vector3(model.Root.Scale.X * 1.05f, model.Root.Scale.Y * 0.3f, model.Root.Scale.Z * 1.05f);
            model.Root.RotationDegrees = new Vector3(GD.Randf() * 6f - 3f, 0, GD.Randf() * 6f - 3f);
        }
        else
        {
            if (model.Turret != null) model.Turret.RotationDegrees = new Vector3(0, GD.Randf() * 120f - 60f, 0);
            model.Root.RotationDegrees = new Vector3(GD.Randf() * 8f - 4f, 0, GD.Randf() * 8f - 4f);
        }
        var smoke = Effects.Smoke(dead.IsBuilding ? 1.4f : 0.7f, true);
        smoke.Position = new Vector3(0, dead.IsBuilding ? 0.6f : 0.5f, 0);
        wreck.AddChild(smoke);
        // Burns for a while before only smoke is left.
        var burning = new SelfDestruct { Life = dead.IsBuilding ? 20f : 12f, Position = smoke.Position };
        burning.AddChild(Effects.Smoke(dead.IsBuilding ? 0.9f : 0.45f, false, fire: true));
        if (Rts.UI.Settings.Quality >= 2)
            burning.AddChild(new OmniLight3D { LightColor = new Color(1f, 0.55f, 0.2f), LightEnergy = 1.2f, OmniRange = dead.IsBuilding ? 5f : 3f, Position = new Vector3(0, 0.4f, 0) });
        wreck.AddChild(burning);
        AddChild(wreck);
        _temporary.Add((wreck, _time, dead.IsBuilding ? WreckLife * 1.5f : WreckLife));

        // Ammunition cook-off: two in three tanks throw their turret into the air.
        if (!dead.IsBuilding && model.Turret != null && dead.EntityId % 3 != 0) TossTurret(wreck, model.Turret, dead.EntityId);
    }

    private static void TossTurret(Node3D wreck, Node3D turret, int seed)
    {
        var gt = turret.GlobalTransform;
        turret.GetParent().RemoveChild(turret);
        var toss = new TossedPart { Name = "TossedTurret" };
        wreck.AddChild(toss);
        toss.GlobalTransform = new Transform3D(gt.Basis.Orthonormalized(), gt.Origin);
        turret.Transform = new Transform3D(Basis.FromScale(gt.Basis.Scale), Vector3.Zero);
        toss.AddChild(turret);
        var rng = new RandomNumberGenerator { Seed = (ulong)(seed * 977 + 13) };
        float a = rng.RandfRange(0, Mathf.Tau);
        toss.Velocity = new Vector3(Mathf.Cos(a) * rng.RandfRange(1.2f, 2.6f), rng.RandfRange(6.5f, 9f), Mathf.Sin(a) * rng.RandfRange(1.2f, 2.6f));
        toss.Spin = new Vector3(rng.RandfRange(-5f, 5f), rng.RandfRange(-3f, 3f), rng.RandfRange(-5f, 5f));
        var trail = Effects.Smoke(0.35f, true);
        trail.LocalCoords = false;
        toss.AddChild(trail);
        toss.Trail = trail;
        var fire = Effects.Smoke(0.3f, false, fire: true);
        toss.AddChild(fire);
    }

    internal static void Char(Node node)
    {
        _charred ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(0.07f, 0.065f, 0.06f),
            AlbedoTexture = Materials.Grime,
            Uv1Triplanar = true,
            Roughness = 0.95f,
        };
        if (node is GeometryInstance3D g) g.MaterialOverride = _charred;
        if (node is CpuParticles3D p) p.Emitting = false;
        foreach (var c in node.GetChildren()) Char(c);
    }

    private static void EnsureScorch()
    {
        if (_scorchAlb != null) return;
        const int size = 128;
        var noise = new FastNoiseLite { Seed = 41, Frequency = 0.05f, FractalOctaves = 4 };
        var alb = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var orm = Image.CreateEmpty(size, size, false, Image.Format.Rgb8);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x - size / 2f) / (size / 2f), dy = (y - size / 2f) / (size / 2f);
            float d = Mathf.Sqrt(dx * dx + dy * dy) + noise.GetNoise2D(x, y) * 0.35f;
            float a = Mathf.Clamp((0.95f - d) / 0.55f, 0f, 1f);
            alb.SetPixel(x, y, new Color(0.04f, 0.035f, 0.03f, a * 0.9f));
            orm.SetPixel(x, y, new Color(1f, 1f, 0f));
        }
        alb.GenerateMipmaps();
        orm.GenerateMipmaps();
        _scorchAlb = ImageTexture.CreateFromImage(alb);
        _scorchOrm = ImageTexture.CreateFromImage(orm);
    }
}

/// <summary>Drives a building collapse: shudder, then sink, lean and flatten; secondary blasts on the way down.</summary>
public partial class CollapseAnimation : Node
{
    public Node3D Model;
    public float Height = 3f, Width = 3f, Depth = 3f;
    public GameRoot Root;
    public System.Action OnFinished;

    private const float ShakeTime = 0.35f, FallTime = 2.4f;
    private float _t;
    private Vector3 _basePos, _baseScale, _baseRot, _lean;
    private float[] _blasts;
    private int _nextBlast;
    private bool _done;

    public override void _Ready()
    {
        _basePos = Model.Position;
        _baseScale = Model.Scale;
        _baseRot = Model.Rotation;
        _lean = new Vector3((GD.Randf() - 0.5f) * 0.22f, 0f, (GD.Randf() - 0.5f) * 0.22f);
        _blasts = new[] { 0.15f, 0.55f, 1.0f, 1.6f };
    }

    public override void _Process(double delta)
    {
        if (_done) return;
        _t += (float)delta;
        if (_nextBlast < _blasts.Length && _t >= _blasts[_nextBlast])
        {
            _nextBlast++;
            var parent = GetParent<Node3D>();
            var at = parent.GlobalPosition + new Vector3((GD.Randf() - 0.5f) * Width * 0.7f, Height * (0.3f + GD.Randf() * 0.5f), (GD.Randf() - 0.5f) * Depth * 0.7f);
            Root?.AddEffect(Effects.Explosion(at, 0.7f + GD.Randf() * 0.5f, shockwave: false));
            Sound.At("explosion", at, -6f, 120);
        }

        if (_t < ShakeTime)
        {
            float j = 0.06f * (1f - _t / ShakeTime);
            Model.Position = _basePos + new Vector3((GD.Randf() - 0.5f) * j, 0, (GD.Randf() - 0.5f) * j);
            return;
        }
        float k = Mathf.Clamp((_t - ShakeTime) / FallTime, 0f, 1f);
        // Slow at first, then gives way.
        float fall = k * k * (3f - 2f * k);
        Model.Position = _basePos + Vector3.Down * Height * 0.55f * fall + new Vector3((GD.Randf() - 0.5f) * 0.03f, 0, (GD.Randf() - 0.5f) * 0.03f) * (1f - k);
        Model.Scale = new Vector3(_baseScale.X * (1f + 0.08f * fall), _baseScale.Y * (1f - 0.68f * fall), _baseScale.Z * (1f + 0.08f * fall));
        Model.Rotation = _baseRot + _lean * fall;
        if (k >= 1f)
        {
            _done = true;
            Model.Position = _basePos + Vector3.Down * Height * 0.12f;
            OnFinished?.Invoke();
            QueueFree();
        }
    }
}

/// <summary>Stops a smoke emitter after a while (rubble smoulders out).</summary>
public partial class SmokeFade : Node
{
    public CpuParticles3D Smoke;
    public float Life = 60f;
    private float _t;

    public override void _Process(double delta)
    {
        _t += (float)delta;
        if (_t < Life) return;
        if (IsInstanceValid(Smoke)) Smoke.Emitting = false;
        QueueFree();
    }
}

/// <summary>A part thrown by an explosion: flies, tumbles, lands and stays put.</summary>
public partial class TossedPart : Node3D
{
    public Vector3 Velocity;
    public Vector3 Spin;
    public CpuParticles3D Trail;
    private bool _landed;
    private float _age;

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _age += dt;
        if (Trail != null && _age > 4f && IsInstanceValid(Trail) && Trail.IsInsideTree()) { Trail.Emitting = false; Trail = null; }
        if (_landed) return;
        Velocity += Vector3.Down * 15f * dt;
        GlobalPosition += Velocity * dt;
        Rotation += Spin * dt;
        float ground = Battlefield.Instance?.GroundAt(GlobalPosition) ?? 0f;
        if (Velocity.Y < 0f && GlobalPosition.Y <= ground + 0.12f)
        {
            _landed = true;
            GlobalPosition = new Vector3(GlobalPosition.X, ground + 0.12f, GlobalPosition.Z);
            // Come to rest roughly upside down or on its side.
            var r = Rotation;
            Rotation = new Vector3(Mathf.Round(r.X / (Mathf.Pi / 2)) * (Mathf.Pi / 2) * 0.9f, r.Y, Mathf.Round(r.Z / (Mathf.Pi / 2)) * (Mathf.Pi / 2) * 0.9f);
            var puff = Effects.Dust(0.8f);
            puff.OneShot = true;
            puff.Explosiveness = 1f;
            AddChild(puff);
            puff.Position = Vector3.Zero;
            puff.Emitting = true;
        }
    }
}
