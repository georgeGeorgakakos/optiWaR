using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>
/// Visual for one simulation entity (unit or building). Interpolates between sim ticks,
/// sits units on the terrain, floats ships on the sea, flies and banks aircraft, animates
/// derricks and radar dishes, raises new buildings out of the ground and adds smoke and
/// fire as things get damaged.
/// </summary>
public partial class EntityView : Node3D
{
    public int EntityId { get; private set; }
    public int Team { get; private set; }
    public EntityDef Def { get; private set; }
    public float BarHeight { get; private set; }
    public float MuzzleHeight { get; private set; }
    public bool IsBuilding => Def.IsBuilding;

    private Node3D _model;
    private Node3D _turret;
    private Node3D _animated;
    private string _animKind;
    private Node3D _ring;
    private TerrainView _terrain;
    private World _world;
    private float _age;
    private float _bank;
    private float _tiltPitch, _tiltRoll;
    private Label3D _stanceTag;
    private Stance _shownStance = Stance.Guard;
    private float _rise = 1f;
    private float _phase;
    private CpuParticles3D _damageSmoke, _damageFire;
    private CpuParticles3D _dust;
    private System.Collections.Generic.List<(Node3D node, Vector3 axis, float speed)> _spinners;
    private AnimationPlayer _anim;
    private string _idleAnim, _moveAnim;
    private Vector3 _lastTrack;
    private bool _leavesTracks;

    private float _subDepth = 1f;

    /// <summary>An enemy submarine that's submerged: not drawn, can't be picked.</summary>
    public bool IsHiddenSub => Def.Submarine && !Visible;

    public bool Selected
    {
        get => _ring.Visible;
        set => _ring.Visible = value;
    }

    public static EntityView Create(Entity e, World world, TerrainView terrain, bool animateArrival)
    {
        var style = world.Player(e.Team).Faction.Style;
        var m = ModelFactory.Build(e.Def, style, Materials.TeamColor(e.Team));
        var v = new EntityView
        {
            EntityId = e.Id,
            Team = e.Team,
            Def = e.Def,
            Name = $"{e.Def.Id}_{e.Id}",
            _terrain = terrain,
            _world = world,
            _model = m.Root,
            _turret = m.Turret,
            _animated = m.Animated,
            _animKind = m.AnimationKind,
            BarHeight = m.BarHeight,
            MuzzleHeight = m.MuzzleHeight,
            _phase = e.Id * 0.7f,
            _spinners = m.Spinners,
            _anim = m.Anim,
            _idleAnim = m.IdleAnim,
            _moveAnim = m.MoveAnim,
        };
        v.AddChild(m.Root);
        foreach (var sp in m.SmokePoints)
        {
            var smoke = Effects.Smoke(0.9f, false);
            smoke.Position = sp;
            m.Root.AddChild(smoke);
        }
        v.BuildSelectionRing();
        Atmosphere.AddNightLights(v, e.Def);
        v.SetUpMotion(e, animateArrival);

        // Ground vehicles kick up dust and leave tracks.
        if (!e.IsBuilding && e.Def.DomainKind == Domain.Land && e.Def.Category != "Infantry")
        {
            v._leavesTracks = true;
            v._dust = DustTrail(e.Def.Radius, terrain.Look);
            v._dust.Position = new Vector3(-e.Def.Radius * 0.9f, 0.15f, 0f);
            v.AddChild(v._dust);
        }

        if (e.IsBuilding)
        {
            // Buildings face south; shipyards turn their piers towards the water.
            if (e.Def.Placement == "Coast")
            {
                Vector2 d = new(e.Dock.X - e.Pos.X, e.Dock.Y - e.Pos.Y);
                float snapped = Mathf.Round(Mathf.Atan2(d.X, d.Y) / (Mathf.Pi / 2f)) * (Mathf.Pi / 2f);
                m.Root.Rotation = new Vector3(0, snapped, 0);
            }
            v.Position = SimConvert.ToWorld(e.Pos, terrain.GroundAt(e.Pos));
            if (animateArrival) v._rise = 0f;
        }
        v.Sync(e, 1f, 0f);
        return v;
    }

    private void BuildSelectionRing()
    {
        var mat = Materials.Unshaded(new Color(0.35f, 1f, 0.4f));
        if (Def.IsBuilding)
        {
            float w = Def.FootW + 0.3f, h = Def.FootH + 0.3f, t = 0.12f;
            _ring = new Node3D { Name = "Selection", Visible = false, Position = new Vector3(0, 0.25f, 0) };
            foreach (var (size, pos) in new[]
                     {
                         (new Vector3(w, 0.05f, t), new Vector3(0, 0, -h / 2f)), (new Vector3(w, 0.05f, t), new Vector3(0, 0, h / 2f)),
                         (new Vector3(t, 0.05f, h), new Vector3(-w / 2f, 0, 0)), (new Vector3(t, 0.05f, h), new Vector3(w / 2f, 0, 0)),
                     })
                _ring.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = mat, Position = pos, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        else
        {
            float r = Def.Radius;
            _ring = new Node3D { Name = "Selection", Visible = false };
            _ring.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = r * 1.15f, OuterRadius = r * 1.15f + 0.1f, Rings = 32, RingSegments = 6 },
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Scale = new Vector3(1, 0.2f, 1),
                Position = new Vector3(0, 0.06f, 0),
            });
        }
        AddChild(_ring);
    }

    /// <summary>Interpolates between the previous and current sim tick.</summary>
    public void Sync(Entity e, float alpha, float delta)
    {
        _age += delta;
        // Inside a town building: hidden, but placed at its window so shots come from there.
        if (e.InGarrison)
        {
            if (Visible) Visible = false;
            var tb = _world.Terrain.TownBuildings[e.GarrisonIndex];
            Position = SimConvert.ToWorld(e.Pos, _terrain.GroundAt(e.Pos) + Mathf.Min(tb.Height * 0.6f, 3f) - MuzzleHeight);
            Rank = e.Rank;
            return;
        }
        if (!Visible && !Def.Submarine) Visible = true;
        float heading = Mathf.LerpAngle(e.PrevHeading, e.Heading, alpha);
        Vec2 pos = SimConvert.Lerp(e.PrevPos, e.Pos, alpha);

        if (e.IsBuilding)
        {
            if (_rise < 1f)
            {
                _rise = Mathf.Min(1f, _rise + delta / RiseTime);
                float ease = 1f - Mathf.Pow(1f - _rise, 3f);
                _model.Scale = new Vector3(1f, Mathf.Max(0.02f, ease), 1f);
            }
        }
        else
        {
            float y;
            switch (Def.DomainKind)
            {
                case Domain.Air:
                    y = Mathf.Max(_terrain.HeightAt(pos), 0f) + Def.Altitude + Mathf.Sin(_age * 1.3f + _phase) * 0.25f;
                    y = TakeoffHeight(y, _terrain.GroundAt(pos));
                    break;
                case Domain.Sea:
                    y = Terrain.WaterLevel + Mathf.Sin(_age * 1.6f + _phase) * 0.06f;
                    if (Def.Submarine)
                    {
                        // Submerged: only the top of the sail shows (to its own side); it surfaces when it fires.
                        bool submerged = _world.Tick > e.RevealedUntil;
                        _subDepth = Mathf.MoveToward(_subDepth, submerged ? 1f : 0f, delta * 0.8f);
                        y = Terrain.WaterLevel - 0.12f - 0.5f * _subDepth;
                        bool hidden = submerged && Team != GameRoot.PlayerTeam && _subDepth > 0.6f;
                        if (Visible == hidden) Visible = !hidden;
                    }
                    break;
                default:
                    y = _terrain.GroundAt(pos);
                    if (Def.Category == "Infantry" && e.IsMoving) y += Mathf.Abs(Mathf.Sin(_age * 9f + _phase)) * 0.06f;
                    break;
            }
            Position = SimConvert.ToWorld(pos, y) + RollOffset;

            float roll = 0f, pitch = 0f;
            if (Def.DomainKind == Domain.Air && delta > 0f)
            {
                float turnRate = SimMath.AngleDiff(e.PrevHeading, e.Heading) * World.TicksPerSecond;
                _bank = Mathf.Lerp(_bank, Mathf.Clamp(-turnRate * 0.45f, -0.8f, 0.8f), Mathf.Min(1f, delta * 4f));
                roll = _bank;
            }
            else if (Def.DomainKind == Domain.Sea)
            {
                roll = Mathf.Sin(_age * 1.1f + _phase) * 0.04f;
                pitch = Mathf.Sin(_age * 0.9f + _phase * 1.3f) * 0.025f;
            }
            else if (Def.DomainKind == Domain.Land && Def.Category != "Infantry" && delta > 0f)
            {
                // Hulls follow the slope of the ground under their tracks/wheels instead of floating level.
                float yaw = SimConvert.HeadingToYaw(heading);
                var fx = new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw));
                var fz = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
                float d = Mathf.Max(Def.Radius * 0.8f, 0.4f);
                float hF = _terrain.GroundAt(pos + SimConvert.ToSim(fx * d));
                float hB = _terrain.GroundAt(pos + SimConvert.ToSim(fx * -d));
                float hL = _terrain.GroundAt(pos + SimConvert.ToSim(fz * d));
                float hR = _terrain.GroundAt(pos + SimConvert.ToSim(fz * -d));
                float wantPitch = Mathf.Clamp(Mathf.Atan2(hF - hB, 2f * d), -0.35f, 0.35f);
                float wantRoll = Mathf.Clamp(-Mathf.Atan2(hL - hR, 2f * d), -0.3f, 0.3f);
                float k = Mathf.Min(1f, delta * 6f);
                _tiltPitch = Mathf.Lerp(_tiltPitch, wantPitch, k);
                _tiltRoll = Mathf.Lerp(_tiltRoll, wantRoll, k);
                pitch = _tiltPitch;
                roll = _tiltRoll;
            }
            if (_takeoff < 1f) pitch += 0.22f * Mathf.Sin(Mathf.Clamp((_takeoff - 0.2f) / 0.8f, 0f, 1f) * Mathf.Pi);
            Rotation = new Vector3(roll, SimConvert.HeadingToYaw(heading), pitch + RockPitch);
            if (_leavesTracks && IsInsideTree())
            {
                _dust.Emitting = e.IsMoving && _dustOn;
                if (Position.DistanceTo(_lastTrack) > 0.4f && Battlefield.Instance is { } field)
                {
                    if (_lastTrack != Vector3.Zero && Position.DistanceTo(_lastTrack) < 3f)
                        field.AddTrack(Position, SimConvert.HeadingToYaw(heading), Def.Radius * 0.55f);
                    _lastTrack = Position;
                }
            }
            // Keep the selection ring flat on the ground/water for aircraft.
            if (Def.DomainKind == Domain.Air && IsInsideTree())
            {
                _ring.GlobalPosition = new Vector3(GlobalPosition.X, Mathf.Max(_terrain.HeightAt(pos), Terrain.WaterLevel) + 0.08f, GlobalPosition.Z);
                _ring.GlobalRotation = Vector3.Zero;
            }
        }

        if (_turret != null)
        {
            float turret = Mathf.LerpAngle(e.PrevTurretHeading, e.TurretHeading, alpha);
            float relative = e.IsBuilding ? turret : turret - heading;
            _turret.Rotation = new Vector3(0f, SimConvert.HeadingToYaw(relative), 0f);
        }

        if (_spinners != null)
            foreach (var (node, axis, speed) in _spinners)
                node.Rotate(axis, speed * delta);
        if (_anim != null && IsInsideTree())
        {
            string want = e.IsMoving ? _moveAnim : _idleAnim;
            if (_anim.CurrentAnimation != want) _anim.Play(want, 0.2);
        }

        if (_animated != null)
        {
            if (_animKind == "rock") _animated.Rotation = new Vector3(0, 0, Mathf.Sin(_age * 2.4f + _phase) * 0.35f);
            else if (_animKind == "spin") _animated.Rotation = new Vector3(0, _age * 1.5f + _phase, 0);
        }

        UpdateMotion(e, delta);
        UpdateDamage(e.HpFraction);
        UpdateStanceTag(e);
        Rank = e.Rank;
    }

    /// <summary>Small tag over selected units whose stance isn't the default Guard.</summary>
    private void UpdateStanceTag(Entity e)
    {
        if (e.IsBuilding) return;
        bool show = Selected && e.Stance != Stance.Guard;
        if (!show)
        {
            if (_stanceTag != null) _stanceTag.Visible = false;
            return;
        }
        if (_stanceTag == null)
        {
            _stanceTag = new Label3D
            {
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = true,
                FontSize = 40,
                PixelSize = 0.006f,
                OutlineSize = 10,
                Position = new Vector3(0, BarHeight + 0.45f, 0),
            };
            AddChild(_stanceTag);
            _shownStance = (Stance)(-1);
        }
        _stanceTag.Visible = true;
        if (_shownStance == e.Stance) return;
        _shownStance = e.Stance;
        (_stanceTag.Text, _stanceTag.Modulate) = e.Stance switch
        {
            Stance.Aggressive => ("AGGRESSIVE", new Color(1f, 0.45f, 0.3f)),
            Stance.HoldGround => ("HOLD GROUND", new Color(0.95f, 0.85f, 0.4f)),
            _ => ("HOLD FIRE", new Color(0.6f, 0.8f, 1f)),
        };
    }

    // Damage stages. Units: smoke under half health, fire under a quarter.
    // Buildings: light smoke under two thirds, black smoke from several spots under half,
    // and under a quarter fires, sparks and flickering firelight across the roof.
    private readonly System.Collections.Generic.List<CpuParticles3D> _stage1 = new(), _stage2 = new(), _stage3 = new();
    private FireLight _fireLight;
    private int _shownStage;

    private void UpdateDamage(float hp)
    {
        int stage = hp < 0.25f ? 3 : hp < 0.5f ? 2 : IsBuilding && hp < 0.66f ? 1 : 0;
        if (stage == _shownStage) return;
        _shownStage = stage;
        if (IsBuilding) BuildingDamage(stage);
        else
        {
            if (stage >= 2 && _damageSmoke == null)
            {
                _damageSmoke = Effects.Smoke(0.7f, true);
                _damageSmoke.Position = new Vector3(0, 0.8f, 0);
                AddChild(_damageSmoke);
            }
            if (stage >= 3 && _damageFire == null)
            {
                _damageFire = Effects.Smoke(0.5f, false, fire: true);
                _damageFire.Position = new Vector3(0.2f, 0.6f, 0.1f);
                AddChild(_damageFire);
            }
            // Veterans repair themselves: put the fire out again.
            if (_damageSmoke != null) _damageSmoke.Emitting = stage >= 2;
            if (_damageFire != null) _damageFire.Emitting = stage >= 3;
        }
    }

    private void BuildingDamage(int stage)
    {
        float w = Def.FootW * Def.BuildingVisualScale, d = Def.FootH * Def.BuildingVisualScale;
        float roof = Mathf.Max(1.2f, BarHeight - 0.4f);
        int spots = Mathf.Clamp(Def.FootW * Def.FootH / 6, 1, 4);
        Vector3 Spot(int i)
        {
            // Spread deterministically over the roof so the same building always burns the same way.
            float a = (EntityId * 1.7f + i * 2.39996f) % Mathf.Tau;
            float r = i == 0 ? 0.1f : 0.32f;
            return new Vector3(Mathf.Cos(a) * w * r, roof * (0.75f + 0.1f * (i % 2)), Mathf.Sin(a) * d * r);
        }
        if (stage >= 1 && _stage1.Count == 0)
        {
            var light = Effects.Smoke(1.0f, false);
            light.Position = Spot(0);
            AddChild(light);
            _stage1.Add(light);
        }
        if (stage >= 2 && _stage2.Count == 0)
            for (int i = 0; i < spots; i++)
            {
                var smoke = Effects.Smoke(1.5f, true);
                smoke.Position = Spot(i);
                AddChild(smoke);
                _stage2.Add(smoke);
            }
        if (stage >= 3 && _stage3.Count == 0)
        {
            for (int i = 0; i < spots; i++)
            {
                var fire = Effects.Smoke(0.95f, false, fire: true);
                fire.Position = Spot(i) + Vector3.Down * 0.2f;
                AddChild(fire);
                _stage3.Add(fire);
                if (Rts.UI.Settings.Quality >= 1)
                {
                    var sparks = Effects.Sparks(0.5f);
                    sparks.Position = fire.Position;
                    AddChild(sparks);
                    _stage3.Add(sparks);
                }
            }
            if (Rts.UI.Settings.Quality >= 2)
            {
                _fireLight = new FireLight { LightColor = new Color(1f, 0.5f, 0.18f), LightEnergy = 1.8f, OmniRange = Mathf.Max(w, d) + 2.5f, ShadowEnabled = false, Position = new Vector3(0, roof, 0) };
                AddChild(_fireLight);
            }
        }
        foreach (var p in _stage1) p.Emitting = stage >= 1;
        foreach (var p in _stage2) p.Emitting = stage >= 2;
        foreach (var p in _stage3) p.Emitting = stage >= 3;
        if (_fireLight != null) _fireLight.Visible = stage >= 3;
    }

    /// <summary>Veterancy rank shown over the unit (drawn by the HUD).</summary>
    public int Rank { get; private set; }

    public Vector3 MuzzlePosition => GlobalPosition + Vector3.Up * MuzzleHeight;
    public Vector3 CentrePosition => GlobalPosition + Vector3.Up * (IsBuilding ? 1f : Def.DomainKind == Domain.Air ? 0f : 0.5f);
}
