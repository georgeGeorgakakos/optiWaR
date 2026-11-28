using System.Collections.Generic;
using Godot;

namespace Rts.Presentation;

/// <summary>
/// Ambient life: small flocks of birds crossing the battlefield now and then, wings flapping,
/// drifting in a loose V. Gunfire and explosions nearby scatter them. Visual only; none at night.
/// </summary>
public partial class BirdFlocks : Node3D
{
    public static BirdFlocks Instance { get; private set; }

    public float MapWidth = 160f, MapHeight = 112f;

    private sealed class Flock
    {
        public MultiMeshInstance3D Node;
        public Vector3 Pos, Vel;
        public Vector3[] Slots;
        public float[] Phase;
        public float Panic;
        public float Age;
    }

    private readonly List<Flock> _flocks = new();
    private readonly RandomNumberGenerator _rng = new() { Seed = 4242 };
    private float _next = 4f;
    private static Mesh _birdMesh;
    private static ShaderMaterial _birdMat;

    public override void _Ready() => Instance = this;

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Something loud happened here: nearby flocks scatter and climb away.</summary>
    public void Startle(Vector3 at, float radius)
    {
        foreach (var f in _flocks)
        {
            var d = new Vector3(f.Pos.X - at.X, 0, f.Pos.Z - at.Z);
            if (d.Length() > radius) continue;
            f.Panic = 1f;
            if (d.LengthSquared() > 0.01f) f.Vel = (f.Vel + d.Normalized() * 4f).Normalized() * f.Vel.Length();
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (!Atmosphere.IsNight && Atmosphere.Weather != Weather.Sandstorm)
        {
            _next -= dt;
            if (_next <= 0f)
            {
                _next = _rng.RandfRange(18f, 40f);
                if (_flocks.Count < 3) Spawn();
            }
        }

        for (int i = _flocks.Count - 1; i >= 0; i--)
        {
            var f = _flocks[i];
            f.Age += dt;
            f.Panic = Mathf.Max(0f, f.Panic - dt * 0.25f);
            float speed = 1f + f.Panic * 1.4f;
            f.Pos += f.Vel * speed * dt + Vector3.Up * f.Panic * 2.5f * dt;
            f.Node.Position = f.Pos;
            f.Node.Rotation = new Vector3(0, Mathf.Atan2(-f.Vel.Z, f.Vel.X), 0);
            var mm = f.Node.Multimesh;
            float spread = 1f + f.Panic * 1.8f;
            for (int b = 0; b < f.Slots.Length; b++)
            {
                float ph = f.Phase[b];
                var wobble = new Vector3(Mathf.Sin(f.Age * 0.9f + ph) * 0.35f, Mathf.Sin(f.Age * 1.3f + ph * 2f) * 0.25f, Mathf.Cos(f.Age * 0.7f + ph) * 0.35f);
                mm.SetInstanceTransform(b, new Transform3D(Basis.Identity, f.Slots[b] * spread + wobble));
            }
            bool gone = f.Pos.X < -60 || f.Pos.Z < -60 || f.Pos.X > MapWidth + 60 || f.Pos.Z > MapHeight + 60;
            if (gone)
            {
                f.Node.QueueFree();
                _flocks.RemoveAt(i);
            }
        }
    }

    private void Spawn()
    {
        // Enter from one side, cross to roughly the opposite side.
        float side = _rng.Randf();
        Vector3 from, to;
        if (side < 0.5f)
        {
            from = new Vector3(-40f, 0, _rng.RandfRange(0, MapHeight));
            to = new Vector3(MapWidth + 40f, 0, _rng.RandfRange(0, MapHeight));
        }
        else
        {
            from = new Vector3(_rng.RandfRange(0, MapWidth), 0, -40f);
            to = new Vector3(_rng.RandfRange(0, MapWidth), 0, MapHeight + 40f);
        }
        if (_rng.Randf() < 0.5f) (from, to) = (to, from);
        from.Y = to.Y = _rng.RandfRange(9f, 14f);
        SpawnAcross(from, to);
    }

    /// <summary>Sends a flock from one point to another (also used by staged trailer scenes).</summary>
    public void SpawnAcross(Vector3 from, Vector3 to)
    {
        int n = _rng.RandiRange(6, 13);
        var f = new Flock
        {
            Pos = from,
            Vel = (to - from).Normalized() * _rng.RandfRange(4.5f, 6.5f),
            Slots = new Vector3[n],
            Phase = new float[n],
        };
        // A loose V: the leader in front, the rest trailing back on both sides.
        for (int b = 0; b < n; b++)
        {
            int rank = (b + 1) / 2;
            float s = b % 2 == 0 ? 1f : -1f;
            f.Slots[b] = new Vector3(-rank * 0.9f + _rng.RandfRange(-0.3f, 0.3f), _rng.RandfRange(-0.3f, 0.3f), s * rank * 0.8f + _rng.RandfRange(-0.25f, 0.25f));
            f.Phase[b] = _rng.RandfRange(0f, Mathf.Tau);
        }
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = BirdMesh(), InstanceCount = n };
        f.Node = new MultiMeshInstance3D { Name = "Flock", Multimesh = mm, MaterialOverride = BirdMaterial(), CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
        AddChild(f.Node);
        _flocks.Add(f);
    }

    /// <summary>A small bird seen from above: a body and two swept wings (flapped in the shader).</summary>
    private static Mesh BirdMesh()
    {
        if (_birdMesh != null) return _birdMesh;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        void Tri(Vector3 a, Vector3 b, Vector3 c) { st.AddVertex(a); st.AddVertex(b); st.AddVertex(c); }
        float s = 0.55f;
        var nose = new Vector3(0.22f, 0, 0) * s;
        var tail = new Vector3(-0.25f, 0, 0) * s;
        var shoulderL = new Vector3(0.04f, 0, -0.04f) * s;
        var shoulderR = new Vector3(0.04f, 0, 0.04f) * s;
        Tri(nose, shoulderR, tail);
        Tri(nose, tail, shoulderL);
        Tri(shoulderL, new Vector3(-0.12f, 0, -0.55f) * s, new Vector3(-0.06f, 0, -0.04f) * s);
        Tri(shoulderR, new Vector3(-0.06f, 0, 0.04f) * s, new Vector3(-0.12f, 0, 0.55f) * s);
        st.GenerateNormals();
        return _birdMesh = st.Commit();
    }

    private static ShaderMaterial BirdMaterial()
    {
        if (_birdMat != null) return _birdMat;
        var shader = new Shader
        {
            Code = @"
shader_type spatial;
render_mode cull_disabled;
void vertex() {
	vec3 wp = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float phase = wp.x * 3.1 + wp.z * 2.3;
	// Flap: wingtips (far from the body) move up and down; glide now and then.
	float glide = smoothstep(0.2, 0.6, sin(TIME * 0.7 + phase * 0.3));
	float flap = sin(TIME * 11.0 + phase) * mix(1.0, 0.15, glide);
	VERTEX.y += abs(VERTEX.z) * flap * 0.9;
}
void fragment() {
	ALBEDO = vec3(0.07, 0.07, 0.08);
	ROUGHNESS = 0.9;
}",
        };
        return _birdMat = new ShaderMaterial { Shader = shader };
    }
}
