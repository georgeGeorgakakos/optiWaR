using System.Collections.Generic;
using Godot;

namespace Rts.Presentation;

/// <summary>
/// Living trees: foliage sways in the wind, and trees near a blast are knocked over and stay
/// down. Purely visual (forest cells keep blocking movement as before).
/// </summary>
public partial class TerrainView
{
    public static TerrainView Instance { get; private set; }

    private sealed class TreeRecord
    {
        public Transform3D Base;
        public bool Broad;
        public int Index;   // in the conifer or broadleaf multimesh
        public int Trunk;   // in the trunk multimesh
        public bool Down;
    }

    private sealed class Falling
    {
        public int Tree;
        public Vector3 Axis;
        public float T;
        public float Delay;
    }

    private readonly List<TreeRecord> _trees = new();
    private readonly Dictionary<(int, int), List<int>> _treeGrid = new();
    private readonly List<Falling> _falling = new();
    private MultiMesh _trunkMM, _coniferMM, _broadMM;
    private static Shader _foliageShader;

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Vertex-coloured foliage that sways; the higher a vertex, the more it moves.</summary>
    private static ShaderMaterial FoliageMaterial()
    {
        _foliageShader ??= new Shader
        {
            Code = @"
shader_type spatial;
uniform float strength = 1.0;
void vertex() {
	vec3 wp = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float phase = wp.x * 0.37 + wp.z * 0.23;
	float h = max(VERTEX.y - 0.4, 0.0);
	float bend = h * h * 0.022 * strength;
	float gust = 0.6 + 0.4 * sin(TIME * 0.31 + wp.x * 0.05);
	VERTEX.x += (sin(TIME * 1.6 + phase) * 0.8 + sin(TIME * 2.9 + phase * 1.7) * 0.3) * bend * gust;
	VERTEX.z += sin(TIME * 1.25 + phase * 1.3) * bend * 0.6 * gust;
	COLOR.rgb = mix(pow((COLOR.rgb + vec3(0.055)) / vec3(1.055), vec3(2.4)), COLOR.rgb / vec3(12.92), lessThan(COLOR.rgb, vec3(0.04045)));
}
void fragment() {
	ALBEDO = COLOR.rgb;
	ROUGHNESS = 0.9;
}",
        };
        return new ShaderMaterial { Shader = _foliageShader };
    }

    /// <summary>Knocks over the trees within a radius of a blast; they fall away from it.</summary>
    public void KnockTrees(Vector3 at, float radius)
    {
        if (_trees.Count == 0) return;
        int r = Mathf.CeilToInt(radius);
        int cx = Mathf.FloorToInt(at.X), cz = Mathf.FloorToInt(at.Z);
        for (int z = cz - r; z <= cz + r; z++)
        for (int x = cx - r; x <= cx + r; x++)
        {
            if (!_treeGrid.TryGetValue((x, z), out var list)) continue;
            foreach (int i in list)
            {
                var tree = _trees[i];
                if (tree.Down) continue;
                var o = tree.Base.Origin;
                var away = new Vector3(o.X - at.X, 0, o.Z - at.Z);
                float d = away.Length();
                if (d > radius) continue;
                if (d < 0.01f) away = new Vector3(1, 0, 0.3f);
                tree.Down = true;
                _falling.Add(new Falling
                {
                    Tree = i,
                    Axis = Vector3.Up.Cross(away.Normalized()).Normalized(),
                    Delay = d * 0.06f,
                });
            }
        }
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_falling.Count == 0) { SetProcess(false); return; }
        float dt = (float)delta;
        for (int k = _falling.Count - 1; k >= 0; k--)
        {
            var f = _falling[k];
            if (f.Delay > 0f) { f.Delay -= dt; continue; }
            f.T = Mathf.Min(1f, f.T + dt / 1.4f);
            // Slow start, accelerating fall, a small bounce when it hits the ground.
            float angle = f.T < 0.85f
                ? Mathf.Pi * 0.47f * Mathf.Pow(f.T / 0.85f, 2.2f)
                : Mathf.Pi * 0.47f - Mathf.Sin((f.T - 0.85f) / 0.15f * Mathf.Pi) * 0.07f;
            var tree = _trees[f.Tree];
            var basis = new Basis(f.Axis, angle) * tree.Base.Basis;
            var o = tree.Base.Origin + Vector3.Down * 0.08f * f.T;
            (tree.Broad ? _broadMM : _coniferMM).SetInstanceTransform(tree.Index, new Transform3D(basis, o));
            _trunkMM.SetInstanceTransform(tree.Trunk, new Transform3D(basis, o + basis * new Vector3(0, 0.45f, 0)));
            if (f.T >= 1f) _falling.RemoveAt(k);
        }
    }
}
