using Godot;
using Rts.Sim;
using Rts.UI;

namespace Rts.Presentation;

/// <summary>
/// Code-driven animation on top of the models: gun recoil and hull rock, ship wakes and bow
/// spray, jet afterburners and contrails, aircraft taking off, vehicles rolling out of their
/// factory, scaffolding while a building goes up, and the crane on a naval yard.
/// </summary>
public partial class EntityView
{
    // Recoil and hull rock (a damped spring on the pitch axis).
    private float _recoil;
    private Vector3 _turretBase;
    private float _rock, _rockVel;
    private bool _wasMoving;

    // Ships.
    private CpuParticles3D _wake, _bowL, _bowR;
    // Vehicles: dust (or snow powder) kicked up behind them, only on loose ground.
    private bool _dustOn = true;
    private float _dustCheck;

    // Aircraft.
    private float _takeoff = 1f;
    private MeshInstance3D _burner;
    private CpuParticles3D _trailL, _trailR;

    // Roll-out from a factory: a visual offset that shrinks to nothing.
    private Vector3 _rollFrom;
    private float _roll = 1f;

    // Construction.
    private Node3D _scaffold;
    private CpuParticles3D _weld;
    private float _scaffoldDrop;

    // Naval yard crane.
    private Node3D _craneJib, _craneHook;

    private const float RiseTime = 2.4f;

    /// <summary>Sets up the extra moving parts once the model exists (called from Create).</summary>
    private void SetUpMotion(Entity e, bool animateArrival)
    {
        if (_turret != null) _turretBase = _turret.Position;
        bool fancy = Settings.Quality >= 1;

        switch (e.Def.DomainKind)
        {
            case Domain.Sea when !e.IsBuilding:
                _wake = Foam(e.Def.Radius * 1.1f, 40, 3.2f);
                _wake.Position = new Vector3(-e.Def.Radius * 1.05f, Terrain.WaterLevel + 0.04f, 0);
                AddChild(_wake);
                if (fancy)
                {
                    _bowL = Spray(e.Def.Radius * 0.35f, new Vector3(0.3f, 0.5f, -1f));
                    _bowR = Spray(e.Def.Radius * 0.35f, new Vector3(0.3f, 0.5f, 1f));
                    _bowL.Position = new Vector3(e.Def.Radius * 0.95f, 0.12f, -e.Def.Radius * 0.15f);
                    _bowR.Position = new Vector3(e.Def.Radius * 0.95f, 0.12f, e.Def.Radius * 0.15f);
                    AddChild(_bowL);
                    AddChild(_bowR);
                }
                break;
            case Domain.Air:
                if (animateArrival) _takeoff = 0f;
                bool jet = _spinners == null || _spinners.Count == 0;
                if (!jet) break;
                float h = Mathf.Max(0.2f, (BarHeight - 0.6f) * 0.45f);
                _burner = new MeshInstance3D
                {
                    Name = "Afterburner",
                    Mesh = new CylinderMesh { TopRadius = 0.0f, BottomRadius = e.Def.Radius * 0.12f, Height = e.Def.Radius * 0.7f, RadialSegments = 10 },
                    MaterialOverride = BurnerMat,
                    Position = new Vector3(-e.Def.Radius * 1.08f, h, 0),
                    RotationDegrees = new Vector3(0, 0, 90),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                AddChild(_burner);
                if (fancy)
                {
                    _trailL = Contrail();
                    _trailR = Contrail();
                    _trailL.Position = new Vector3(-e.Def.Radius * 0.2f, h, -e.Def.Radius * 0.95f);
                    _trailR.Position = new Vector3(-e.Def.Radius * 0.2f, h, e.Def.Radius * 0.95f);
                    AddChild(_trailL);
                    AddChild(_trailR);
                }
                break;
        }

        if (e.IsBuilding && e.Def.Placement == "Coast") AddCrane(e.Def);
        if (e.IsBuilding && animateArrival) AddScaffold(e.Def);
    }

    /// <summary>Called when this unit fires: guns kick back and the hull rocks.</summary>
    public void OnFired(string kind)
    {
        if (IsBuilding && _turret == null) return;
        float kick = kind switch { "shell" => 1f, "rocket" or "missile" => 0.45f, "flak" => 0.3f, "bullet" => 0.12f, _ => 0.3f };
        _recoil = Mathf.Max(_recoil, kick);
        if (!IsBuilding && Def.DomainKind != Domain.Air && Def.Category != "Infantry")
            _rockVel += kick * (Def.DomainKind == Domain.Sea ? 0.25f : 0.9f) / Mathf.Max(0.6f, Def.Radius);
    }

    /// <summary>A freshly built unit drives out of the factory it came from.</summary>
    public void RollOutFrom(Vector3 factory)
    {
        if (IsBuilding || Def.DomainKind != Domain.Land) return;
        _rollFrom = new Vector3(factory.X - Position.X, 0, factory.Z - Position.Z);
        if (_rollFrom.Length() > 8f) return;
        _roll = 0f;
    }

    /// <summary>Extra pitch from recoil and starting/stopping.</summary>
    private float RockPitch => _rock;

    /// <summary>Visual height offset while an aircraft is still climbing out after take-off.</summary>
    private float TakeoffHeight(float cruise, float ground)
    {
        if (_takeoff >= 1f) return cruise;
        float t = _takeoff;
        // Roll along the ground for a moment, then climb.
        float climb = Mathf.Clamp((t - 0.25f) / 0.75f, 0f, 1f);
        climb = climb * climb * (3f - 2f * climb);
        return Mathf.Lerp(ground + 0.25f, cruise, climb);
    }

    private void UpdateMotion(Entity e, float delta)
    {
        if (delta <= 0f) return;

        // Recoil: the turret slides back and springs forward.
        if (_recoil > 0.001f)
        {
            _recoil *= Mathf.Exp(-delta * 9f);
            if (_turret != null)
                _turret.Position = _turretBase + _turret.Basis * new Vector3(-_recoil * Mathf.Clamp(Def.Radius, 0.4f, 1.6f) * 0.16f, 0, 0) / Mathf.Max(0.01f, _turret.Scale.X);
        }

        // Hull rock: a damped spring, nudged when firing and when starting or stopping.
        if (!IsBuilding)
        {
            if (e.IsMoving != _wasMoving && Def.DomainKind == Domain.Land && Def.Category != "Infantry")
                _rockVel += (e.IsMoving ? 0.5f : -0.9f) / Mathf.Max(0.6f, Def.Radius);
            _wasMoving = e.IsMoving;
            _rockVel += (-140f * _rock - 11f * _rockVel) * delta;
            _rock = Mathf.Clamp(_rock + _rockVel * delta, -0.12f, 0.12f);
        }

        // Vehicles: dust on sand, snow and dirt, not on paved streets or in water.
        if (_dust != null)
        {
            _dustCheck -= delta;
            if (_dustCheck <= 0f)
            {
                _dustCheck = 0.3f;
                var ct = _terrain.CellAt(e.Pos);
                bool dusty = ct is CellType.Beach or CellType.OilField || (ct == CellType.Grass && _terrain.ThemeIndex != 0);
                bool light = ct == CellType.Grass && _terrain.ThemeIndex == 0;
                _dustOn = dusty || light;
            }
        }

        // Ships: wake while under way.
        if (_wake != null)
        {
            _wake.Emitting = e.IsMoving;
            if (_bowL != null) _bowL.Emitting = _bowR.Emitting = e.IsMoving;
        }

        // Aircraft: afterburner flicker, contrails at speed, take-off climb.
        if (_takeoff < 1f) _takeoff = Mathf.Min(1f, _takeoff + delta / 3f);
        if (_burner != null)
        {
            float f = 0.85f + 0.3f * Mathf.Sin(_age * 47f + _phase) * Mathf.Sin(_age * 13f);
            float boost = e.IsMoving ? 1f : 0.55f;
            _burner.Scale = new Vector3(1f, f * boost, 1f);
        }
        if (_trailL != null) _trailL.Emitting = _trailR.Emitting = e.IsMoving && _takeoff > 0.6f;

        // Roll-out offset fades away.
        if (_roll < 1f) _roll = Mathf.Min(1f, _roll + delta / 1.2f);

        // Scaffolding comes down once the building is up.
        if (_scaffold != null)
        {
            if (_weld != null && IsInsideTree())
            {
                float a = _age * 1.7f;
                float top = Mathf.Max(0.3f, (BarHeight - 0.6f) * _model.Scale.Y);
                _weld.Position = new Vector3(Mathf.Cos(a) * Def.FootW * 0.4f, top, Mathf.Sin(a * 1.3f) * Def.FootH * 0.4f);
                _weld.Emitting = _rise < 1f;
            }
            if (_rise >= 1f)
            {
                _scaffoldDrop += delta;
                _scaffold.Position = new Vector3(0, -_scaffoldDrop * _scaffoldDrop * 4f, 0);
                if (_scaffoldDrop > 1.2f)
                {
                    _scaffold.QueueFree();
                    _scaffold = null;
                    if (_weld != null) { _weld.QueueFree(); _weld = null; }
                }
            }
        }

        // Naval yard crane: the jib swings slowly to and fro, the hook goes up and down.
        if (_craneJib != null)
        {
            _craneJib.Rotation = new Vector3(0, Mathf.Sin(_age * 0.23f + _phase) * 1.1f, 0);
            _craneHook.Scale = new Vector3(1, 0.6f + 0.35f * Mathf.Sin(_age * 0.37f + _phase), 1);
        }
    }

    /// <summary>Position offset for units still rolling out of their factory.</summary>
    private Vector3 RollOffset
    {
        get
        {
            if (_roll >= 1f) return Vector3.Zero;
            float t = 1f - Mathf.Pow(1f - _roll, 2.2f);
            return _rollFrom * (1f - t);
        }
    }

    // ------------------------------------------------------------ parts

    private void AddScaffold(EntityDef def)
    {
        float w = def.FootW * Def.BuildingVisualScale * 0.98f, d = def.FootH * Def.BuildingVisualScale * 0.98f;
        float h = Mathf.Max(1.2f, BarHeight - 0.6f) * 0.95f;
        var mat = Materials.Lit(new Color(0.55f, 0.5f, 0.42f), 0.7f, 0.4f);
        var plank = Materials.Lit(new Color(0.48f, 0.36f, 0.22f), 0.9f, 0f);
        _scaffold = new Node3D { Name = "Scaffold" };
        float t = 0.05f;
        // Poles at the corners and along the sides, horizontal tubes every storey, planks on top.
        int nx = Mathf.Max(2, (int)(w / 1.4f) + 1), nz = Mathf.Max(2, (int)(d / 1.4f) + 1);
        for (int i = 0; i < nx; i++)
        for (int j = 0; j < nz; j++)
        {
            if (i != 0 && i != nx - 1 && j != 0 && j != nz - 1) continue;
            float x = -w / 2 + w * i / (nx - 1), z = -d / 2 + d * j / (nz - 1);
            _scaffold.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(t, h, t), Material = mat }, Position = new Vector3(x, h / 2, z) });
        }
        for (float y = 0.8f; y <= h + 0.01f; y += 0.8f)
        {
            foreach (float z in new[] { -d / 2, d / 2 })
                _scaffold.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(w, t, t), Material = mat }, Position = new Vector3(0, y, z) });
            foreach (float x in new[] { -w / 2, w / 2 })
                _scaffold.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(t, t, d), Material = mat }, Position = new Vector3(x, y, 0) });
            _scaffold.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(w, 0.04f, 0.35f), Material = plank }, Position = new Vector3(0, y - 0.03f, d / 2 + 0.2f) });
        }
        // A couple of diagonal braces.
        float diag = Mathf.Sqrt(w * w + h * h);
        _scaffold.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(diag, t, t), Material = mat },
            Position = new Vector3(0, h / 2, -d / 2),
            Rotation = new Vector3(0, 0, Mathf.Atan2(h, w)),
        });
        AddChild(_scaffold);
        if (Settings.Quality >= 1)
        {
            _weld = Effects.Sparks(0.1f);
            _weld.Amount = 24;
            _weld.Lifetime = 0.6f;
            _weld.InitialVelocityMin = 1.5f;
            _weld.InitialVelocityMax = 3.5f;
            _weld.Spread = 70f;
            _weld.Gravity = new Vector3(0, -9f, 0);
            AddChild(_weld);
        }
    }

    private void AddCrane(EntityDef def)
    {
        var steel = Materials.Lit(new Color(0.85f, 0.62f, 0.12f), 0.6f, 0.4f);
        var dark = Materials.Lit(new Color(0.15f, 0.15f, 0.16f), 0.6f, 0.6f);
        float tall = 3.2f;
        var crane = new Node3D { Name = "Crane", Position = new Vector3(def.FootW * 0.36f, 0, def.FootH * 0.42f) };
        crane.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.22f, tall, 0.22f), Material = steel }, Position = new Vector3(0, tall / 2, 0) });
        _craneJib = new Node3D { Name = "Jib", Position = new Vector3(0, tall, 0) };
        crane.AddChild(_craneJib);
        _craneJib.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.6f, 0.35f, 0.5f), Material = steel }, Position = new Vector3(0, 0.15f, 0) });
        _craneJib.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.16f, 2.8f), Material = steel }, Position = new Vector3(0, 0.3f, 1.3f) });
        _craneJib.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.14f, 1.0f), Material = steel }, Position = new Vector3(0, 0.3f, -0.6f) });
        _craneJib.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.4f, 0.4f, 0.4f), Material = dark }, Position = new Vector3(0, 0.25f, -1.0f) });
        // The hook hangs from the far end; scaling the cable node raises and lowers it.
        _craneHook = new Node3D { Name = "Cable", Position = new Vector3(0, 0.25f, 2.5f) };
        _craneJib.AddChild(_craneHook);
        _craneHook.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.025f, 2.4f, 0.025f), Material = dark }, Position = new Vector3(0, -1.2f, 0) });
        _craneHook.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.5f, 0.35f, 0.5f), Material = Materials.Lit(new Color(0.3f, 0.42f, 0.5f), 0.7f, 0.3f) }, Position = new Vector3(0, -2.55f, 0) });
        _model.AddChild(crane);
    }

    private static StandardMaterial3D _burnerMat, _foamMat, _trailMat;

    private static StandardMaterial3D BurnerMat => _burnerMat ??= new StandardMaterial3D
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        AlbedoColor = new Color(1f, 0.55f, 0.2f, 0.8f),
        EmissionEnabled = true,
        Emission = new Color(1f, 0.5f, 0.15f),
        EmissionEnergyMultiplier = 3f,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    /// <summary>Flat white foam lying on the water, left behind where the ship has been.</summary>
    private static CpuParticles3D Foam(float size, int amount, float life)
    {
        _foamMat ??= new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            AlbedoTexture = Effects.Soft,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        return new CpuParticles3D
        {
            Name = "Wake",
            Amount = Settings.Quality == 0 ? amount / 2 : amount,
            Lifetime = life,
            LocalCoords = false,
            Mesh = new QuadMesh { Size = Vector2.One * size, Orientation = PlaneMesh.OrientationEnum.Y },
            MaterialOverride = _foamMat,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = size * 0.25f,
            Direction = Vector3.Right,
            Spread = 180f,
            Flatness = 1f,
            InitialVelocityMin = 0.05f,
            InitialVelocityMax = 0.35f,
            Gravity = Vector3.Zero,
            ScaleAmountCurve = Effects.Grow(0.5f, 2.6f),
            ColorRamp = Effects.Ramp((0f, new Color(1, 1, 1, 0f)), (0.1f, new Color(0.95f, 0.98f, 1f, 0.6f)), (1f, new Color(0.9f, 0.95f, 1f, 0f))),
            Emitting = false,
        };
    }

    /// <summary>A plume of dust behind a moving vehicle, drifting with the wind.</summary>
    internal static CpuParticles3D DustTrail(float radius, ThemeLook look)
    {
        var colour = look.Dust;
        return new CpuParticles3D
        {
            Name = "Dust",
            Amount = 22,
            Lifetime = 1.8f,
            LocalCoords = false,
            Mesh = new QuadMesh { Size = Vector2.One * radius * 0.9f },
            MaterialOverride = Effects.SmokeMat,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = radius * 0.35f,
            Direction = Vector3.Up,
            Spread = 50f,
            InitialVelocityMin = 0.3f,
            InitialVelocityMax = 0.9f,
            Gravity = Effects.Wind * 0.6f + new Vector3(0, 0.15f, 0),
            ScaleAmountCurve = Effects.Grow(0.6f, 2.8f),
            ColorRamp = Effects.Ramp((0f, new Color(colour, 0f)), (0.15f, new Color(colour, 0.45f)), (1f, new Color(colour, 0f))),
            Emitting = false,
        };
    }

    /// <summary>Spray thrown off the bow.</summary>
    private static CpuParticles3D Spray(float size, Vector3 dir)
    {
        return new CpuParticles3D
        {
            Name = "BowSpray",
            Amount = 16,
            Lifetime = 0.7f,
            LocalCoords = false,
            Mesh = new QuadMesh { Size = Vector2.One * size },
            MaterialOverride = Effects.SmokeMat,
            Direction = dir,
            Spread = 18f,
            InitialVelocityMin = 1.2f,
            InitialVelocityMax = 2.2f,
            Gravity = new Vector3(0, -6f, 0),
            ScaleAmountCurve = Effects.Grow(0.5f, 1.6f),
            ColorRamp = Effects.Ramp((0f, new Color(1, 1, 1, 0.7f)), (1f, new Color(0.9f, 0.95f, 1f, 0f))),
            Emitting = false,
        };
    }

    /// <summary>A thin white vapour trail from a wingtip.</summary>
    private static CpuParticles3D Contrail()
    {
        _trailMat ??= new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            VertexColorUseAsAlbedo = true,
            AlbedoTexture = Effects.Soft,
        };
        return new CpuParticles3D
        {
            Name = "Contrail",
            Amount = 60,
            Lifetime = 1.4f,
            LocalCoords = false,
            Mesh = new QuadMesh { Size = Vector2.One * 0.16f },
            MaterialOverride = _trailMat,
            Direction = Vector3.Up,
            Spread = 0f,
            InitialVelocityMin = 0f,
            InitialVelocityMax = 0.05f,
            Gravity = Vector3.Zero,
            ScaleAmountCurve = Effects.Grow(0.6f, 2.2f),
            ColorRamp = Effects.Ramp((0f, new Color(1, 1, 1, 0.55f)), (1f, new Color(1, 1, 1, 0f))),
            Emitting = false,
        };
    }
}
