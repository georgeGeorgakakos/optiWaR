using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>
/// Deer grazing at the edges of the woods. They wander and graze, and bolt away from gunfire and
/// explosions, disappearing into the trees. Purely visual; none on desert maps.
/// </summary>
public partial class Wildlife : Node3D
{
    public static Wildlife Instance { get; private set; }

    /// <summary>Scare both the birds and the deer.</summary>
    public static void Startle(Vector3 at, float radius)
    {
        BirdFlocks.Instance?.Startle(at, radius);
        Instance?.Scare(at, radius);
    }

    private sealed class Deer
    {
        public Node3D Node;
        public Node3D Head;
        public Vector3 Pos, Home;
        public float Heading, Speed, Timer, Phase;
        public bool Fleeing;
        public float Fade = 1f;
    }

    private readonly List<Deer> _deer = new();
    private TerrainView _terrain;
    private Terrain _sim;
    private readonly RandomNumberGenerator _rng = new() { Seed = 777 };
    private static Mesh _body, _legs, _headMesh;
    private static StandardMaterial3D _coat;

    public static Wildlife Create(TerrainView view, Terrain sim, int seed)
    {
        var w = new Wildlife { Name = "Wildlife", _terrain = view, _sim = sim };
        w._rng.Seed = (ulong)(seed * 13 + 5);
        if (sim.Theme is not ("desert" or "volcanic" or "urban")) w.SpawnHerds();
        return w;
    }

    public override void _Ready() => Instance = this;

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    private void SpawnHerds()
    {
        // Grassy cells right next to a forest, away from the map edge.
        var spots = new List<Vector2I>();
        for (int y = 4; y < _sim.Height - 4; y += 3)
        for (int x = 4; x < _sim.Width - 4; x += 3)
        {
            if (_sim.TypeAt(x, y) != CellType.Grass) continue;
            bool byWoods = false;
            for (int dy = -2; dy <= 2 && !byWoods; dy++)
            for (int dx = -2; dx <= 2; dx++)
                if (_sim.TypeAt(x + dx, y + dy) == CellType.Forest) { byWoods = true; break; }
            if (byWoods) spots.Add(new Vector2I(x, y));
        }
        int herds = Mathf.Min(4, spots.Count / 6);
        for (int h = 0; h < herds; h++)
        {
            var c = spots[_rng.RandiRange(0, spots.Count - 1)];
            int n = _rng.RandiRange(2, 5);
            for (int i = 0; i < n; i++)
            {
                var p = new Vector3(c.X + _rng.RandfRange(-2f, 2f), 0, c.Y + _rng.RandfRange(-2f, 2f));
                AddDeer(p, i == 0 ? 1.15f : _rng.RandfRange(0.8f, 1.0f));
            }
        }
    }

    private void AddDeer(Vector3 at, float size)
    {
        _coat ??= new StandardMaterial3D
        {
            AlbedoColor = _sim.Theme is "snow" or "tundra" ? new Color(0.42f, 0.33f, 0.26f) : new Color(0.55f, 0.38f, 0.22f),
            Roughness = 0.95f,
        };
        _body ??= new CapsuleMesh { Radius = 0.13f, Height = 0.62f };
        _legs ??= new CylinderMesh { TopRadius = 0.025f, BottomRadius = 0.018f, Height = 0.36f, RadialSegments = 5 };
        _headMesh ??= new PrismMesh { Size = new Vector3(0.12f, 0.2f, 0.12f) };
        var node = new Node3D { Name = "Deer", Scale = Vector3.One * size };
        node.AddChild(new MeshInstance3D { Mesh = _body, MaterialOverride = _coat, Position = new Vector3(0, 0.48f, 0), RotationDegrees = new Vector3(0, 0, 90) });
        foreach (var (lx, lz) in new[] { (0.2f, 0.08f), (0.2f, -0.08f), (-0.2f, 0.08f), (-0.2f, -0.08f) })
            node.AddChild(new MeshInstance3D { Mesh = _legs, MaterialOverride = _coat, Position = new Vector3(lx, 0.18f, lz) });
        var head = new Node3D { Position = new Vector3(0.32f, 0.6f, 0) };
        head.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.06f, Height = 0.25f, RadialSegments = 6 }, MaterialOverride = _coat, Position = new Vector3(0.03f, 0.08f, 0), RotationDegrees = new Vector3(0, 0, -30) });
        head.AddChild(new MeshInstance3D { Mesh = _headMesh, MaterialOverride = _coat, Position = new Vector3(0.12f, 0.2f, 0), RotationDegrees = new Vector3(0, 0, -100) });
        node.AddChild(head);
        AddChild(node);
        _deer.Add(new Deer { Node = node, Head = head, Pos = at, Home = at, Heading = _rng.RandfRange(0, Mathf.Tau), Timer = _rng.RandfRange(1f, 5f), Phase = _rng.RandfRange(0, 10f) });
    }

    private void Scare(Vector3 at, float radius)
    {
        foreach (var d in _deer)
        {
            var away = new Vector3(d.Pos.X - at.X, 0, d.Pos.Z - at.Z);
            if (away.Length() > radius * 1.3f || d.Fleeing) continue;
            d.Fleeing = true;
            d.Heading = Mathf.Atan2(-away.Z, away.X) + _rng.RandfRange(-0.4f, 0.4f);
            d.Speed = _rng.RandfRange(6f, 8f);
            d.Timer = 3.5f;
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        for (int i = _deer.Count - 1; i >= 0; i--)
        {
            var d = _deer[i];
            d.Phase += dt;
            d.Timer -= dt;
            if (d.Fleeing)
            {
                // Bound away, then fade into the woods for good.
                if (d.Timer <= 0f) d.Fade -= dt * 1.5f;
                if (d.Fade <= 0f)
                {
                    d.Node.QueueFree();
                    _deer.RemoveAt(i);
                    continue;
                }
            }
            else if (d.Timer <= 0f)
            {
                // Graze for a while, then take a few steps somewhere nearby.
                d.Speed = d.Speed > 0f ? 0f : _rng.RandfRange(0.5f, 1.1f);
                d.Timer = d.Speed > 0f ? _rng.RandfRange(1.5f, 3f) : _rng.RandfRange(3f, 8f);
                var toHome = d.Home - d.Pos;
                d.Heading = toHome.Length() > 4f ? Mathf.Atan2(-toHome.Z, toHome.X) : d.Heading + _rng.RandfRange(-1.2f, 1.2f);
            }

            var dir = new Vector3(Mathf.Cos(d.Heading), 0, -Mathf.Sin(d.Heading));
            var next = d.Pos + dir * d.Speed * dt;
            var ct = _sim.TypeAt((int)next.X, (int)next.Z);
            if (!d.Fleeing && ct is not CellType.Grass and not CellType.Beach) d.Heading += Mathf.Pi * 0.6f;
            else if (ct is not CellType.Water and not CellType.Mountain and not CellType.Town) d.Pos = next;
            else d.Heading += 0.8f;

            float bound = d.Speed > 3f ? Mathf.Abs(Mathf.Sin(d.Phase * 9f)) * 0.25f : 0f;
            float ground = _terrain.GroundAt(new Vec2(d.Pos.X, d.Pos.Z));
            d.Node.Position = new Vector3(d.Pos.X, ground + bound - (1f - d.Fade) * 0.6f, d.Pos.Z);
            d.Node.Rotation = new Vector3(0, d.Heading, d.Speed > 3f ? Mathf.Sin(d.Phase * 9f) * 0.12f : 0f);
            // Head down to graze when standing still, up when moving or alarmed.
            float headDown = d.Speed == 0f && !d.Fleeing ? 0.9f + 0.1f * Mathf.Sin(d.Phase * 1.3f) : 0f;
            d.Head.Rotation = new Vector3(0, 0, -headDown);
        }
    }
}
