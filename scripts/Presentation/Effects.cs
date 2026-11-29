using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>Particle-based effects: explosions, smoke and fire. Purely cosmetic.</summary>
public static class Effects
{
    /// <summary>
    /// The wind on this battlefield (set per map): smoke, dust, snow and fires all drift with it.
    /// Length is the strength (about 0.4–1.2).
    /// </summary>
    public static Vector3 Wind { get; private set; } = new(0.55f, 0f, 0.22f);

    public static void SetWind(int seed)
    {
        var rng = new RandomNumberGenerator { Seed = (ulong)(seed * 31 + 7) };
        float a = rng.RandfRange(0f, Mathf.Tau);
        float strength = rng.RandfRange(0.4f, 1.2f);
        Wind = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * strength;
    }

    private static StandardMaterial3D _flashMat;

    /// <summary>A star-shaped muzzle flash pointing along the shot, gone in a few frames.</summary>
    public static Node3D MuzzleFlash(Vector3 at, Vector3 dir, float size)
    {
        _flashMat ??= new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            AlbedoTexture = Soft,
            AlbedoColor = new Color(1f, 0.75f, 0.35f),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        var root = new FlashStar { Life = 0.06f, Position = at };
        if (dir.LengthSquared() < 0.001f) dir = Vector3.Forward;
        var basis = Basis.LookingAt(dir, Mathf.Abs(dir.Y) > 0.95f ? Vector3.Right : Vector3.Up);
        root.Basis = basis;
        // Two crossed petals along the barrel plus a round core.
        foreach (float roll in new[] { 0f, 90f })
            root.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(0.22f, 0.7f) * size },
                MaterialOverride = _flashMat,
                Position = new Vector3(0, 0, -0.32f * size),
                RotationDegrees = new Vector3(90, 0, roll),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = Vector2.One * 0.35f * size },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                AlbedoTexture = Soft,
                AlbedoColor = new Color(1f, 0.9f, 0.6f),
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        return root;
    }

    /// <summary>A rising smoke column with a mushroom cap, for big blasts.</summary>
    public static Node3D SmokeColumn(Vector3 at, float size)
    {
        var root = new SelfDestruct { Life = 7f, Position = at };
        var stem = Smoke(1.0f * size, true);
        stem.OneShot = true;
        stem.Explosiveness = 0.6f;
        stem.Amount = 18;
        stem.Lifetime = 4.5f;
        stem.Direction = Vector3.Up;
        stem.Spread = 8f;
        stem.InitialVelocityMin = 3f * size;
        stem.InitialVelocityMax = 4.5f * size;
        stem.Gravity = Wind * 0.5f + new Vector3(0, -0.6f, 0);
        root.AddChild(stem);
        var cap = Smoke(1.8f * size, true);
        cap.OneShot = true;
        cap.Explosiveness = 0.9f;
        cap.Amount = 14;
        cap.Lifetime = 5f;
        cap.Position = new Vector3(0, 0.5f, 0);
        cap.Direction = Vector3.Up;
        cap.Spread = 35f;
        cap.InitialVelocityMin = 4.5f * size;
        cap.InitialVelocityMax = 5.5f * size;
        cap.Gravity = Wind * 0.5f + new Vector3(0, -1.0f, 0);
        root.AddChild(cap);
        return root;
    }

    /// <summary>A column of water thrown up by a torpedo hit.</summary>
    public static Node3D WaterSplash(Vector3 at, float size)
    {
        var root = new SelfDestruct { Life = 3f, Position = new Vector3(at.X, Terrain.WaterLevel, at.Z) };
        var p = new CpuParticles3D
        {
            Amount = 40,
            Lifetime = 1.6f,
            OneShot = true,
            Explosiveness = 0.9f,
            Mesh = new QuadMesh { Size = Vector2.One * 0.5f * size },
            MaterialOverride = SmokeMat,
            Direction = Vector3.Up,
            Spread = 18f,
            InitialVelocityMin = 5f * size,
            InitialVelocityMax = 8f * size,
            Gravity = new Vector3(0, -9f, 0),
            ScaleAmountCurve = Grow(0.6f, 1.8f),
            ColorRamp = Ramp((0f, new Color(1, 1, 1, 0.9f)), (1f, new Color(0.85f, 0.92f, 1f, 0f))),
            Emitting = true,
        };
        root.AddChild(p);
        return root;
    }

    /// <summary>A shell glancing off thick armour: a shower of sparks flying back the way it came.</summary>
    public static Node3D Ricochet(Vector3 at, Vector3 towardsShooter)
    {
        var root = new SelfDestruct { Life = 1.2f, Position = at };
        var p = new CpuParticles3D
        {
            Amount = 18,
            Lifetime = 0.45f,
            OneShot = true,
            Explosiveness = 1f,
            Mesh = new QuadMesh { Size = new Vector2(0.04f, 0.04f) },
            MaterialOverride = ParticleMat,
            Direction = (towardsShooter.Normalized() + Vector3.Up * 0.6f).Normalized(),
            Spread = 40f,
            InitialVelocityMin = 3f,
            InitialVelocityMax = 7f,
            Gravity = new Vector3(0, -9f, 0),
            ColorRamp = Ramp((0f, new Color(1f, 0.95f, 0.7f, 1f)), (1f, new Color(1f, 0.5f, 0.1f, 0f))),
            Emitting = true,
        };
        root.AddChild(p);
        root.AddChild(Flash(new Color(1f, 0.85f, 0.6f), 1.5f, 2f, 0.06f));
        return root;
    }

    /// <summary>A destroyed derrick leaves its well burning: tall flames and a black smoke column.</summary>
    public static Node3D OilFire(Vector3 at, float life)
    {
        var root = new SelfDestruct { Life = life, Position = at };
        var fire = Smoke(1.3f, false, fire: true);
        fire.Amount = 26;
        fire.Lifetime = 1.1f;
        root.AddChild(fire);
        var smoke = Smoke(2.4f, true);
        smoke.Amount = 22;
        smoke.Lifetime = 6f;
        smoke.Position = new Vector3(0, 1.2f, 0);
        smoke.InitialVelocityMin = 1.2f;
        smoke.InitialVelocityMax = 2.0f;
        root.AddChild(smoke);
        if (Rts.UI.Settings.Quality >= 1)
            root.AddChild(new FireLight { LightColor = new Color(1f, 0.5f, 0.15f), LightEnergy = 2.2f, OmniRange = 7f, ShadowEnabled = false, Position = new Vector3(0, 1f, 0) });
        return root;
    }

    private static StandardMaterial3D _particleMat;
    private static StandardMaterial3D _smokeMat;
    private static GradientTexture2D _soft;

    /// <summary>Soft round dot so particles look like puffs rather than squares.</summary>
    internal static GradientTexture2D Soft
    {
        get
        {
            if (_soft != null) return _soft;
            var g = new Gradient();
            g.SetColor(0, new Color(1, 1, 1, 1));
            g.SetColor(1, new Color(1, 1, 1, 0));
            g.AddPoint(0.45f, new Color(1, 1, 1, 0.75f));
            _soft = new GradientTexture2D
            {
                Gradient = g, Width = 64, Height = 64,
                Fill = GradientTexture2D.FillEnum.Radial,
                FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
            };
            return _soft;
        }
    }

    internal static StandardMaterial3D ParticleMat => _particleMat ??= new StandardMaterial3D
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
        VertexColorUseAsAlbedo = true,
        AlbedoTexture = Soft,
    };

    internal static StandardMaterial3D SmokeMat => _smokeMat ??= new StandardMaterial3D
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
        VertexColorUseAsAlbedo = true,
        AlbedoTexture = Soft,
    };

    internal static Gradient Ramp(params (float t, Color c)[] stops)
    {
        var g = new Gradient();
        g.SetOffset(0, stops[0].t);
        g.SetColor(0, stops[0].c);
        g.SetOffset(1, stops[^1].t);
        g.SetColor(1, stops[^1].c);
        for (int i = 1; i < stops.Length - 1; i++) g.AddPoint(stops[i].t, stops[i].c);
        return g;
    }

    internal static Curve Grow(float start, float end)
    {
        var c = new Curve();
        c.AddPoint(new Vector2(0, start));
        c.AddPoint(new Vector2(1, end));
        return c;
    }

    /// <summary>One-shot explosion: fireball, sparks and a rising smoke puff.</summary>
    public static Node3D Explosion(Vector3 at, float size, bool shockwave = true)
    {
        var root = new SelfDestruct { Life = 2.6f, Position = at };
        var fire = new CpuParticles3D
        {
            Amount = 18,
            Lifetime = 0.55f,
            OneShot = true,
            Explosiveness = 0.95f,
            Mesh = new QuadMesh { Size = Vector2.One * 0.8f * size },
            MaterialOverride = ParticleMat,
            Direction = Vector3.Up,
            Spread = 180f,
            InitialVelocityMin = 1.5f * size,
            InitialVelocityMax = 4f * size,
            Gravity = new Vector3(0, 1.5f, 0),
            ScaleAmountCurve = Grow(1f, 2.2f),
            ColorRamp = Ramp((0f, new Color(1f, 0.95f, 0.6f, 1f)), (0.35f, new Color(1f, 0.5f, 0.1f, 0.9f)), (1f, new Color(0.4f, 0.1f, 0.02f, 0f))),
            Emitting = true,
        };
        var smoke = new CpuParticles3D
        {
            Amount = 12,
            Lifetime = 2.2f,
            OneShot = true,
            Explosiveness = 0.7f,
            Mesh = new QuadMesh { Size = Vector2.One * 1.1f * size },
            MaterialOverride = SmokeMat,
            Direction = Vector3.Up,
            Spread = 60f,
            InitialVelocityMin = 0.6f * size,
            InitialVelocityMax = 1.6f * size,
            Gravity = new Vector3(0.3f, 0.5f, 0),
            ScaleAmountCurve = Grow(0.6f, 2.5f),
            ColorRamp = Ramp((0f, new Color(0.25f, 0.23f, 0.2f, 0.0f)), (0.15f, new Color(0.22f, 0.2f, 0.18f, 0.7f)), (1f, new Color(0.35f, 0.34f, 0.32f, 0f))),
            Emitting = true,
        };
        root.AddChild(smoke);
        root.AddChild(fire);
        root.AddChild(FadingEffect.Burst(Vector3.Zero, new Color(1f, 0.7f, 0.3f), 0.3f * size, 1.6f * size, 0.25f));

        int q = Rts.UI.Settings.Quality;
        if (q >= 2 && size >= 1.1f)
        {
            root.Life = 7.5f;
            root.AddChild(SmokeColumn(Vector3.Zero, size * 0.8f));
        }
        if (q >= 1)
        {
            // Chunks of dirt and metal thrown out and falling back down.
            root.AddChild(new CpuParticles3D
            {
                Amount = (int)(10 + 10 * size),
                Lifetime = 1.4f,
                OneShot = true,
                Explosiveness = 1f,
                Mesh = new BoxMesh { Size = Vector3.One * 0.12f * Mathf.Max(size, 0.5f) },
                MaterialOverride = DebrisMat,
                Direction = Vector3.Up,
                Spread = 65f,
                InitialVelocityMin = 3f * size,
                InitialVelocityMax = 7f * size,
                Gravity = new Vector3(0, -12f, 0),
                AngularVelocityMin = -540f,
                AngularVelocityMax = 540f,
                ScaleAmountMin = 0.5f,
                ScaleAmountMax = 1.6f,
                Emitting = true,
            });
            // Dust ring rolling out along the ground.
            root.AddChild(new CpuParticles3D
            {
                Amount = 14,
                Lifetime = 1.8f,
                OneShot = true,
                Explosiveness = 0.9f,
                Mesh = new QuadMesh { Size = Vector2.One * 0.9f * size },
                MaterialOverride = SmokeMat,
                Direction = new Vector3(1, 0.05f, 0),
                Spread = 180f,
                Flatness = 0.9f,
                InitialVelocityMin = 2.0f * size,
                InitialVelocityMax = 3.5f * size,
                Gravity = Vector3.Zero,
                DampingMin = 2f,
                DampingMax = 3f,
                ScaleAmountCurve = Grow(0.8f, 2.6f),
                ColorRamp = Ramp((0f, new Color(0.5f, 0.44f, 0.36f, 0f)), (0.1f, new Color(0.5f, 0.44f, 0.36f, 0.45f)), (1f, new Color(0.55f, 0.5f, 0.44f, 0f))),
                Emitting = true,
            });
        }
        if (q >= 2) root.AddChild(Flash(new Color(1f, 0.65f, 0.3f), 6f * size, 3.5f + 3f * size, 0.35f));
        if (q >= 1 && size >= 0.9f && shockwave)
        {
            // Bigger blasts: a pressure ring racing over the ground and glowing embers raining down.
            root.AddChild(Shockwave(new Vector3(0, -at.Y + GroundY(at), 0), 2.2f + 2.6f * size, new Color(1f, 0.8f, 0.55f, 0.55f), 0.45f));
            root.AddChild(Embers(size));
        }
        return root;
    }

    /// <summary>Height of the ground under a world point (0 when no battlefield is loaded).</summary>
    private static float GroundY(Vector3 at) =>
        Battlefield.Instance?.GroundAt(at) ?? 0f;

    /// <summary>Glowing sparks thrown up and falling back with gravity.</summary>
    public static CpuParticles3D Embers(float size)
    {
        var ramp = Ramp((0f, new Color(1f, 0.9f, 0.5f, 1f)), (0.6f, new Color(1f, 0.45f, 0.1f, 0.9f)), (1f, new Color(0.6f, 0.1f, 0.0f, 0f)));
        return new CpuParticles3D
        {
            Amount = (int)(16 + 14 * size),
            Lifetime = 1.6f,
            OneShot = true,
            Explosiveness = 0.9f,
            Mesh = new QuadMesh { Size = new Vector2(0.06f, 0.06f) * Mathf.Max(1f, size) },
            MaterialOverride = ParticleMat,
            Direction = Vector3.Up,
            Spread = 70f,
            InitialVelocityMin = 3f * size,
            InitialVelocityMax = 8f * size,
            Gravity = new Vector3(0, -9f, 0),
            DampingMin = 0.5f,
            DampingMax = 1.5f,
            ColorRamp = ramp,
            Emitting = true,
        };
    }

    private static Texture2D _ringTex;

    /// <summary>Soft ring texture: transparent middle, bright band near the edge.</summary>
    private static Texture2D RingTexture
    {
        get
        {
            if (_ringTex != null) return _ringTex;
            var g = new Gradient();
            g.SetOffset(0, 0f);
            g.SetColor(0, new Color(1, 1, 1, 0));
            g.SetOffset(1, 1f);
            g.SetColor(1, new Color(1, 1, 1, 0));
            g.AddPoint(0.62f, new Color(1, 1, 1, 0.05f));
            g.AddPoint(0.86f, new Color(1, 1, 1, 1f));
            g.AddPoint(0.93f, new Color(1, 1, 1, 0.35f));
            _ringTex = new GradientTexture2D
            {
                Gradient = g, Width = 128, Height = 128,
                Fill = GradientTexture2D.FillEnum.Radial,
                FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
            };
            return _ringTex;
        }
    }

    /// <summary>A flat ring that races outwards along the ground and fades (blast pressure wave).</summary>
    public static Node3D Shockwave(Vector3 localPos, float radius, Color colour, float life)
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            AlbedoTexture = RingTexture,
            AlbedoColor = colour,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = false,
        };
        var ring = new ShockwaveRing { Life = life, MaxRadius = radius, Mat = mat, Position = localPos + Vector3.Up * 0.12f };
        ring.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(2f, 2f) },
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        ring.Scale = Vector3.One * 0.05f;
        return ring;
    }

    /// <summary>
    /// A building going up: a tall fireball column rolling into a mushroom of smoke, a shockwave,
    /// embers and a ring of dust. Used together with the collapse of the building itself.
    /// </summary>
    public static Node3D BuildingExplosion(Vector3 at, float size)
    {
        var root = new SelfDestruct { Life = 5f, Position = at };
        root.AddChild(Explosion(Vector3.Zero, size, shockwave: false));
        var column = new CpuParticles3D
        {
            Amount = 26,
            Lifetime = 1.3f,
            OneShot = true,
            Explosiveness = 0.75f,
            Mesh = new QuadMesh { Size = Vector2.One * 1.1f * size },
            MaterialOverride = ParticleMat,
            Direction = Vector3.Up,
            Spread = 14f,
            InitialVelocityMin = 3.5f * size,
            InitialVelocityMax = 6f * size,
            Gravity = new Vector3(0, -1.5f, 0),
            DampingMin = 1.2f,
            DampingMax = 2f,
            ScaleAmountCurve = Grow(0.8f, 2.4f),
            ColorRamp = Ramp((0f, new Color(1f, 0.92f, 0.6f, 1f)), (0.4f, new Color(1f, 0.45f, 0.08f, 0.9f)), (1f, new Color(0.25f, 0.08f, 0.03f, 0f))),
            Emitting = true,
        };
        root.AddChild(column);
        var mushroom = new CpuParticles3D
        {
            Amount = 22,
            Lifetime = 4.2f,
            OneShot = true,
            Explosiveness = 0.55f,
            Mesh = new QuadMesh { Size = Vector2.One * 1.6f * size },
            MaterialOverride = SmokeMat,
            Direction = Vector3.Up,
            Spread = 25f,
            InitialVelocityMin = 2.2f * size,
            InitialVelocityMax = 4f * size,
            Gravity = new Vector3(0.35f, -0.2f, 0.1f),
            DampingMin = 0.8f,
            DampingMax = 1.4f,
            ScaleAmountCurve = Grow(0.7f, 3.2f),
            ColorRamp = Ramp((0f, new Color(0.2f, 0.17f, 0.14f, 0f)), (0.12f, new Color(0.16f, 0.14f, 0.12f, 0.8f)), (1f, new Color(0.38f, 0.36f, 0.34f, 0f))),
            Emitting = true,
        };
        root.AddChild(mushroom);
        if (Rts.UI.Settings.Quality >= 1)
        {
            root.AddChild(Shockwave(new Vector3(0, -at.Y + GroundY(at), 0), 6f + 4f * size, new Color(1f, 0.78f, 0.5f, 0.7f), 0.6f));
            root.AddChild(Embers(size * 1.4f));
        }
        return root;
    }

    /// <summary>Ground-hugging dust rolling out from a collapsing building, plus a rising dust column.</summary>
    public static Node3D CollapseDust(float width, float depth, float life)
    {
        var root = new Node3D { Name = "CollapseDust" };
        float r = Mathf.Max(width, depth) * 0.5f;
        var brown = Ramp((0f, new Color(0.45f, 0.4f, 0.33f, 0f)), (0.15f, new Color(0.42f, 0.38f, 0.32f, 0.6f)), (1f, new Color(0.55f, 0.52f, 0.47f, 0f)));
        root.AddChild(new CpuParticles3D
        {
            Amount = 40,
            Lifetime = 2.6f,
            Mesh = new QuadMesh { Size = Vector2.One * (1.2f + r * 0.4f) },
            MaterialOverride = SmokeMat,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(width * 0.5f, 0.3f, depth * 0.5f),
            Direction = new Vector3(1, 0.1f, 0),
            Spread = 180f,
            Flatness = 0.85f,
            InitialVelocityMin = 1.5f,
            InitialVelocityMax = 3.5f,
            Gravity = new Vector3(0, 0.15f, 0),
            DampingMin = 1f,
            DampingMax = 2f,
            ScaleAmountCurve = Grow(0.6f, 2.8f),
            ColorRamp = brown,
            Emitting = true,
        });
        root.AddChild(new CpuParticles3D
        {
            Amount = 24,
            Lifetime = 3.4f,
            Mesh = new QuadMesh { Size = Vector2.One * (1.4f + r * 0.35f) },
            MaterialOverride = SmokeMat,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(width * 0.4f, 0.5f, depth * 0.4f),
            Direction = Vector3.Up,
            Spread = 25f,
            InitialVelocityMin = 1.2f,
            InitialVelocityMax = 2.4f,
            Gravity = new Vector3(0.2f, 0.1f, 0.05f),
            ScaleAmountCurve = Grow(0.6f, 3f),
            ColorRamp = brown,
            Emitting = true,
        });
        var stop = new SelfDestruct { Life = life };
        stop.TreeExiting += () =>
        {
            foreach (var c in root.GetChildren())
                if (c is CpuParticles3D p) p.Emitting = false;
        };
        root.AddChild(stop);
        return root;
    }

    /// <summary>Glowing sparks drifting up from a burning building.</summary>
    public static CpuParticles3D Sparks(float spread)
    {
        return new CpuParticles3D
        {
            Amount = 10,
            Lifetime = 1.4f,
            Mesh = new QuadMesh { Size = new Vector2(0.05f, 0.05f) },
            MaterialOverride = ParticleMat,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = spread,
            Direction = Vector3.Up,
            Spread = 30f,
            InitialVelocityMin = 1f,
            InitialVelocityMax = 2.5f,
            Gravity = new Vector3(0.3f, 0.4f, 0f),
            ColorRamp = Ramp((0f, new Color(1f, 0.85f, 0.4f, 1f)), (1f, new Color(1f, 0.3f, 0.05f, 0f))),
            Emitting = true,
        };
    }

    /// <summary>A brief burst of real light that lights up the ground and nearby units.</summary>
    public static Node3D Flash(Color colour, float energy, float range, float life)
    {
        var light = new FlashLight { LightColor = colour, LightEnergy = energy, OmniRange = range, Life = life, ShadowEnabled = false };
        light.Position = new Vector3(0, 0.6f, 0);
        return light;
    }

    private static StandardMaterial3D _debrisMat;
    private static StandardMaterial3D DebrisMat => _debrisMat ??= new StandardMaterial3D
    {
        AlbedoColor = new Color(0.16f, 0.13f, 0.1f),
        Roughness = 0.95f,
    };

    /// <summary>Continuous smoke column (smokestacks, damaged buildings).</summary>
    public static CpuParticles3D Smoke(float size, bool dark, bool fire = false)
    {
        var p = new CpuParticles3D
        {
            Amount = fire ? 14 : 10,
            Lifetime = fire ? 0.8f : 3.0f,
            Mesh = new QuadMesh { Size = Vector2.One * size },
            MaterialOverride = fire ? ParticleMat : SmokeMat,
            Direction = Vector3.Up,
            Spread = fire ? 20f : 12f,
            InitialVelocityMin = fire ? 0.8f : 0.6f,
            InitialVelocityMax = fire ? 1.6f : 1.2f,
            Gravity = Wind * 0.45f + new Vector3(0f, 0.2f, 0f),
            ScaleAmountCurve = Grow(fire ? 1f : 0.5f, fire ? 0.2f : 2.4f),
            ColorRamp = fire
                ? Ramp((0f, new Color(1f, 0.8f, 0.3f, 0.9f)), (1f, new Color(0.8f, 0.2f, 0.05f, 0f)))
                : dark
                    ? Ramp((0f, new Color(0.12f, 0.11f, 0.1f, 0.0f)), (0.2f, new Color(0.12f, 0.11f, 0.1f, 0.6f)), (1f, new Color(0.25f, 0.24f, 0.23f, 0f)))
                    : Ramp((0f, new Color(0.75f, 0.75f, 0.75f, 0.0f)), (0.2f, new Color(0.7f, 0.7f, 0.7f, 0.45f)), (1f, new Color(0.85f, 0.85f, 0.85f, 0f))),
            Emitting = true,
        };
        return p;
    }

    /// <summary>Dust kicked up behind a moving vehicle (turned on and off by the vehicle).</summary>
    public static CpuParticles3D Dust(float size)
    {
        return new CpuParticles3D
        {
            Amount = 18,
            Lifetime = 1.6f,
            Mesh = new QuadMesh { Size = Vector2.One * size },
            MaterialOverride = SmokeMat,
            Direction = new Vector3(-1f, 0.6f, 0f),
            Spread = 35f,
            InitialVelocityMin = 0.3f,
            InitialVelocityMax = 0.8f,
            Gravity = Wind * 0.3f + new Vector3(0f, 0.15f, 0f),
            ScaleAmountCurve = Grow(0.6f, 2.2f),
            ColorRamp = Ramp((0f, new Color(0.55f, 0.48f, 0.38f, 0f)), (0.15f, new Color(0.55f, 0.48f, 0.38f, 0.35f)), (1f, new Color(0.6f, 0.55f, 0.47f, 0f))),
            Emitting = false,
        };
    }

    /// <summary>Little puffs in the air for flak bursts.</summary>
    public static Node3D FlakBurst(Vector3 at)
    {
        var root = new SelfDestruct { Life = 1.2f, Position = at };
        root.AddChild(new CpuParticles3D
        {
            Amount = 6,
            Lifetime = 1.0f,
            OneShot = true,
            Explosiveness = 1f,
            Mesh = new QuadMesh { Size = Vector2.One * 0.7f },
            MaterialOverride = SmokeMat,
            Spread = 180f,
            InitialVelocityMin = 0.5f,
            InitialVelocityMax = 1.5f,
            Gravity = Vector3.Zero,
            ScaleAmountCurve = Grow(0.5f, 1.6f),
            ColorRamp = Ramp((0f, new Color(0.15f, 0.14f, 0.13f, 0.8f)), (1f, new Color(0.3f, 0.3f, 0.3f, 0f))),
            Emitting = true,
        });
        root.AddChild(FadingEffect.Burst(Vector3.Zero, new Color(1f, 0.8f, 0.4f), 0.1f, 0.6f, 0.12f));
        return root;
    }
}

/// <summary>Expanding, fading ground ring (see Effects.Shockwave).</summary>
public partial class ShockwaveRing : Node3D
{
    public float Life = 0.5f;
    public float MaxRadius = 4f;
    public StandardMaterial3D Mat;
    private float _age;
    private Color _base = Colors.White;
    private bool _started;

    public override void _Process(double delta)
    {
        if (!_started) { _started = true; _base = Mat.AlbedoColor; }
        _age += (float)delta;
        float k = Mathf.Clamp(_age / Life, 0f, 1f);
        if (k >= 1f) { QueueFree(); return; }
        float ease = 1f - Mathf.Pow(1f - k, 3f);
        Scale = new Vector3(1, 1, 1) * Mathf.Max(0.05f, ease * MaxRadius);
        Mat.AlbedoColor = new Color(_base, _base.A * (1f - k) * (1f - k));
    }
}

/// <summary>Flickering firelight inside a burning building.</summary>
public partial class FireLight : OmniLight3D
{
    private float _t, _base = -1f;

    public override void _Process(double delta)
    {
        if (_base < 0f) _base = LightEnergy;
        _t += (float)delta;
        LightEnergy = _base * (0.75f + 0.25f * Mathf.Sin(_t * 13f) * Mathf.Sin(_t * 7.3f + 1f) + 0.1f * Mathf.Sin(_t * 31f));
    }
}

/// <summary>Omni light that fades out and frees itself.</summary>
public partial class FlashLight : OmniLight3D
{
    public float Life = 0.3f;
    private float _age, _start = -1f;

    public override void _Process(double delta)
    {
        if (_start < 0f) _start = LightEnergy;
        _age += (float)delta;
        float k = 1f - _age / Life;
        if (k <= 0f) { QueueFree(); return; }
        LightEnergy = _start * k * k;
    }
}

/// <summary>A muzzle flash: a couple of frames, then gone.</summary>
public partial class FlashStar : Node3D
{
    public float Life = 0.06f;
    private float _t;
    public override void _Process(double delta)
    {
        _t += (float)delta;
        Scale = Vector3.One * (1f + _t * 6f);
        if (_t >= Life) QueueFree();
    }
}

/// <summary>A glowing tracer round flying from the gun to the target.</summary>
public partial class TracerBolt : Node3D
{
    private readonly Vector3 _from, _to;
    private readonly float _speed, _len;
    private float _t;

    public TracerBolt() { }

    public TracerBolt(Vector3 from, Vector3 to, Color colour, float thickness, float speed)
    {
        _from = from;
        _to = to;
        _speed = speed;
        float dist = from.DistanceTo(to);
        _len = Mathf.Min(1.4f, dist * 0.5f);
        Position = from;
        var mat = Materials.Glow(colour);
        AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(thickness, thickness, _len) },
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    public override void _Ready()
    {
        if ((_to - _from).LengthSquared() > 0.0001f) LookAt(_to, Mathf.Abs((_to - _from).Normalized().Y) > 0.95f ? Vector3.Right : Vector3.Up);
    }

    public override void _Process(double delta)
    {
        _t += (float)delta * _speed;
        float dist = _from.DistanceTo(_to);
        if (_t >= dist)
        {
            QueueFree();
            return;
        }
        Position = _from + (_to - _from).Normalized() * Mathf.Min(dist - _len * 0.5f, _t + _len * 0.5f);
    }
}
