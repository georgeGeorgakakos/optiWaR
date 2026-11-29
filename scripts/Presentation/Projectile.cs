using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>
/// A visible projectile flying from muzzle to target (the sim already applied the damage;
/// this is only the picture). Shells and bombs arc, missiles leave a smoke trail.
/// </summary>
public partial class Projectile : Node3D
{
    private Vector3 _from, _to;
    private float _time, _duration, _arc;
    private string _kind;
    private GameRoot _root;

    public static Projectile Create(GameRoot root, string kind, Vector3 from, Vector3 to)
    {
        float dist = from.DistanceTo(to);
        var p = new Projectile
        {
            _root = root,
            _kind = kind,
            _from = from,
            _to = to,
            _duration = kind switch
            {
                "bomb" => 0.7f,
                "shell" => Mathf.Clamp(dist / 45f, 0.12f, 0.45f),
                "rocket" or "missile" => Mathf.Clamp(dist / 22f, 0.2f, 0.7f),
                "torpedo" => Mathf.Clamp(dist / 9f, 0.5f, 1.6f),
                _ => 0.1f,
            },
            _arc = kind switch { "shell" => dist * 0.06f, "rocket" => dist * 0.03f, _ => 0f },
            Position = from,
        };
        Color c = kind switch
        {
            "missile" => new Color(1f, 0.95f, 0.85f),
            "rocket" => new Color(1f, 0.6f, 0.2f),
            "bomb" => new Color(0.15f, 0.15f, 0.15f),
            _ => new Color(1f, 0.85f, 0.45f),
        };
        var mesh = new MeshInstance3D
        {
            Mesh = kind == "bomb"
                ? new CapsuleMesh { Radius = 0.12f, Height = 0.5f }
                : new CapsuleMesh { Radius = kind == "shell" ? 0.07f : 0.06f, Height = kind == "shell" ? 0.45f : 0.6f },
            MaterialOverride = kind == "bomb" ? Materials.Lit(c, 0.6f, 0.4f) : Materials.Emissive(c, 3f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            RotationDegrees = new Vector3(90, 0, 0),
        };
        p.AddChild(mesh);
        if (kind == "torpedo")
        {
            // Runs just under the surface: dark body, a white bubble wake behind it.
            p._from = new Vector3(from.X, Terrain.WaterLevel - 0.08f, from.Z);
            p._to = new Vector3(to.X, Terrain.WaterLevel - 0.08f, to.Z);
            p.Position = p._from;
            mesh.MaterialOverride = Materials.Lit(new Color(0.12f, 0.13f, 0.14f), 0.4f, 0.6f);
            mesh.LookAtFromPosition(Vector3.Zero, p._to - p._from == Vector3.Zero ? Vector3.Forward : (p._to - p._from), Vector3.Up);
            mesh.RotateObjectLocal(Vector3.Right, Mathf.Pi / 2f);
            var wake = Effects.Smoke(0.45f, false);
            wake.Amount = 30;
            wake.Lifetime = 1.6f;
            wake.Gravity = Vector3.Zero;
            wake.InitialVelocityMin = wake.InitialVelocityMax = 0.05f;
            wake.LocalCoords = false;
            p.AddChild(wake);
        }
        if (kind is "missile" or "rocket")
        {
            var trail = Effects.Smoke(0.35f, false);
            trail.Amount = 16;
            trail.Lifetime = 0.7f;
            trail.InitialVelocityMin = trail.InitialVelocityMax = 0.1f;
            trail.LocalCoords = false;
            p.AddChild(trail);
        }
        return p;
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        float k = Mathf.Clamp(_time / _duration, 0f, 1f);
        Vector3 pos = _from.Lerp(_to, _kind == "bomb" ? k * k : k);
        pos.Y += Mathf.Sin(k * Mathf.Pi) * _arc;
        if (pos.DistanceSquaredTo(Position) > 1e-6f && IsInsideTree())
        {
            var dir = (pos - Position).Normalized();
            if (Mathf.Abs(dir.Y) < 0.999f) LookAt(pos, Vector3.Up);
        }
        Position = pos;
        if (k < 1f) return;

        switch (_kind)
        {
            case "shell": _root.AddEffect(Effects.Explosion(_to, 0.55f)); break;
            case "rocket": case "missile": _root.AddEffect(Effects.Explosion(_to, 0.45f)); break;
            case "torpedo":
                _root.AddEffect(Effects.Explosion(_to + Vector3.Up * 0.3f, 0.9f));
                _root.AddEffect(Effects.WaterSplash(_to, 1.2f));
                _root.Shake(_to, 0.15f);
                break;
            case "bomb":
                _root.AddEffect(Effects.Explosion(_to, 1.3f));
                _root.Shake(_to, 0.22f);
                break;
        }
        // Blasts flatten nearby trees and scare the birds off.
        if (Battlefield.Instance is { } ground && _to.Y - ground.GroundAt(_to) < 2f)
        {
            TerrainView.Instance?.KnockTrees(_to, _kind == "bomb" ? 2.6f : 1.1f);
            if (_kind != "torpedo") GroundMarks.Instance?.Scorch(_to, _kind == "bomb" ? 1.8f : 0.8f, _kind == "bomb" ? 1f : 0.6f);
        }
        Wildlife.Startle(_to, 20f);
        // Shells and bombs that land on the ground leave a small crater.
        if (_kind is "shell" or "bomb" && Battlefield.Instance is { } field && _to.Y - field.GroundAt(_to) < 1.2f)
            field.AddCrater(_to, _kind == "bomb" ? 1.5f : 0.6f);
        QueueFree();
    }
}
