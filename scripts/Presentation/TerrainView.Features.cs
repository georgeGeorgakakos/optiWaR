using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.UI;

namespace Rts.Presentation;

/// <summary>
/// Terrain features from the newer maps: bridges and fords, waterfalls with a stream on the
/// high ground, and drifting ice on snow maps. All of it is visual; the simulation already
/// knows which cells are walkable or navigable.
/// </summary>
public partial class TerrainView
{
    // ---------------------------------------------------------------- bridges

    private void BuildBridges()
    {
        if (_terrain.Bridges.Count == 0) return;
        int theme = ThemeIndex;
        var deckCol = Look.Deck;
        var deckMat = Materials.Weathered(deckCol, 0.85f, 0.05f);
        var beamMat = Materials.Weathered(deckCol * 0.7f, 0.8f, 0.2f);
        var railMat = Materials.Lit(theme == 1 ? new Color(0.3f, 0.22f, 0.15f) : new Color(0.32f, 0.33f, 0.34f), 0.6f, 0.5f);
        var snowMat = Materials.Lit(new Color(0.92f, 0.94f, 0.97f), 0.8f, 0f);
        var stones = new List<Transform3D>();
        var rng = new RandomNumberGenerator { Seed = (ulong)(_map.Seed * 17 + 9) };

        foreach (var b in _terrain.Bridges)
        {
            var a = new Vector3(b.X1, 0, b.Y1);
            var e = new Vector3(b.X2, 0, b.Y2);
            var dir = (e - a).Normalized();
            float len = a.DistanceTo(e);
            var side = new Vector3(-dir.Z, 0, dir.X);
            // Only span the water (plus a short landing at each bank), however long the line in the map file is.
            float t0 = len, t1 = 0f;
            for (float t = 0; t <= len; t += 0.25f)
            {
                var p = a + dir * t;
                var ct = _terrain.TypeAt((int)Mathf.Floor(p.X), (int)Mathf.Floor(p.Z));
                if (ct is CellType.Bridge or CellType.Ford) { t0 = Mathf.Min(t0, t); t1 = Mathf.Max(t1, t); }
            }
            if (t1 > t0)
            {
                float s0 = Mathf.Max(0f, t0 - 1.6f), s1 = Mathf.Min(len, t1 + 1.6f);
                a += dir * s0;
                e = a + dir * (s1 - s0);
                len = s1 - s0;
            }

            if (b.IsFord)
            {
                // Flat stepping stones and gravel just under the surface.
                int n = (int)(len * b.Width * 0.9f);
                for (int i = 0; i < n; i++)
                {
                    var p = a + dir * rng.RandfRange(0f, len) + side * rng.RandfRange(-b.Width * 0.5f, b.Width * 0.5f);
                    float s = rng.RandfRange(0.25f, 0.55f);
                    var basis = Basis.FromEuler(new Vector3(0, rng.RandfRange(0, Mathf.Tau), 0)).Scaled(new Vector3(s, s * 0.25f, s * rng.RandfRange(0.7f, 1.2f)));
                    stones.Add(new Transform3D(basis, new Vector3(p.X, Terrain.WaterLevel - 0.04f, p.Z)));
                }
                continue;
            }

            var node = new Node3D { Name = "Bridge" };
            AddChild(node);
            float yaw = Mathf.Atan2(-dir.Z, dir.X);
            var mid = (a + e) * 0.5f;
            node.Position = new Vector3(mid.X, Terrain.DeckHeight, mid.Z);
            node.Rotation = new Vector3(0, yaw, 0);
            float w = b.Width;

            // Deck, side girders and railings (local X runs along the bridge).
            node.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(len + 1.2f, 0.18f, w), Material = deckMat }, Position = new Vector3(0, -0.09f, 0) });
            foreach (float sgn in new[] { -1f, 1f })
            {
                node.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(len + 1.2f, 0.45f, 0.18f), Material = beamMat }, Position = new Vector3(0, -0.35f, sgn * (w * 0.5f - 0.1f)) });
                node.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(len + 1.0f, 0.06f, 0.06f), Material = railMat }, Position = new Vector3(0, 0.42f, sgn * (w * 0.5f - 0.05f)) });
                for (float x = -len * 0.5f; x <= len * 0.5f + 0.01f; x += 1.2f)
                    node.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.42f, 0.06f), Material = railMat }, Position = new Vector3(x, 0.21f, sgn * (w * 0.5f - 0.05f)) });
            }
            if (theme == 1)
                node.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(len + 1.0f, 0.04f, w * 0.35f), Material = snowMat }, Position = new Vector3(0.1f, 0.02f, w * 0.28f) });

            // Piers wherever the deck is over water, plus a cutwater block at the waterline.
            for (float x = -len * 0.5f + 2f; x <= len * 0.5f - 1.5f; x += 3.6f)
            {
                var world = node.Position + new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw)) * x;
                float ground = _terrain.GroundHeight(world.X, world.Z);
                if (ground > Terrain.WaterLevel) continue;
                float h = Terrain.DeckHeight - ground;
                foreach (float sgn in new[] { -0.6f, 0.6f })
                    node.AddChild(new MeshInstance3D
                    {
                        Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.3f, Height = h, RadialSegments = 8, Material = beamMat },
                        Position = new Vector3(x, -h * 0.5f, sgn * w * 0.5f),
                    });
                node.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.7f, 0.5f, w * 1.25f), Material = beamMat },
                    Position = new Vector3(x, Terrain.WaterLevel - Terrain.DeckHeight - 0.05f, 0),
                });
            }
        }

        if (stones.Count > 0)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = RockMesh(2), InstanceCount = stones.Count };
            for (int i = 0; i < stones.Count; i++) mm.SetInstanceTransform(i, stones[i]);
            AddChild(new MultiMeshInstance3D { Name = "FordStones", Multimesh = mm, MaterialOverride = RockMaterial(Look) });
        }
    }

    // ---------------------------------------------------------------- waterfalls

    private static Shader _fallShader;

    /// <summary>Running water: streaks scrolling along the mesh's V coordinate.</summary>
    private static Shader FallShader => _fallShader ??= new Shader
    {
        Code = @"
shader_type spatial;
render_mode blend_mix, cull_disabled, depth_draw_never;
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform float speed = 1.4;
uniform float stretch = 0.6;
uniform float foam = 0.0;
uniform float depth_len = 1.0;
void fragment() {
	float a = texture(noise_tex, vec2(UV.x * 2.2, UV.y * stretch - TIME * speed)).r;
	float b = texture(noise_tex, vec2(UV.x * 5.5 + 0.37, UV.y * stretch * 2.3 - TIME * speed * 1.45)).r;
	float streak = smoothstep(0.45, 0.85, a * 0.6 + b * 0.55);
	float churn = foam * smoothstep(0.82, 1.0, UV.y / max(0.001, depth_len));
	streak = max(streak * 0.8, churn);
	vec3 water = mix(vec3(0.10, 0.27, 0.34), vec3(0.22, 0.42, 0.50), a);
	vec3 col = mix(water, vec3(0.9, 0.95, 0.98), streak);
	float edge = smoothstep(0.0, 0.12, UV.x) * smoothstep(1.0, 0.88, UV.x);
	ALBEDO = col;
	ALPHA = clamp((0.72 + 0.25 * streak) * edge, 0.0, 1.0);
	ROUGHNESS = 0.12;
	SPECULAR = 0.6;
	EMISSION = col * 0.08;
}",
    };

    private ShaderMaterial FallMaterial(float speed, float stretch, float foam, float length = 1f)
    {
        var m = new ShaderMaterial { Shader = FallShader };
        m.SetShaderParameter("noise_tex", SharedNoise);
        m.SetShaderParameter("speed", speed);
        m.SetShaderParameter("stretch", stretch);
        m.SetShaderParameter("foam", foam);
        m.SetShaderParameter("depth_len", length);
        return m;
    }

    private void BuildWaterfalls()
    {
        foreach (var f in _terrain.Falls)
        {
            float ang = Mathf.DegToRad(f.Dir);
            var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
            var side = new Vector3(-dir.Z, 0, dir.X);
            var foot = new Vector3(f.X, Terrain.WaterLevel, f.Y);

            // Find the cliff lip: walk upstream until the ground stops rising.
            var lip = foot;
            float top = Terrain.WaterLevel;
            for (float d = 0.5f; d < 9f; d += 0.25f)
            {
                var p = foot - dir * d;
                float h = _terrain.GroundHeight(p.X, p.Z);
                if (h > top + 0.02f) { top = h; lip = new Vector3(p.X, h, p.Z); }
                else if (top > Terrain.WaterLevel + 1f) break;
            }
            top = Mathf.Max(top, Terrain.WaterLevel + 1.5f);
            float drop = top - Terrain.WaterLevel;
            float w = f.Width;
            var node = new Node3D { Name = "Waterfall" };
            AddChild(node);

            // The falling sheet: leaves the lip with some forward speed, then drops.
            const int rows = 14, cols = 6;
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            var verts = new Vector3[(rows + 1) * (cols + 1)];
            var uvs = new Vector2[verts.Length];
            float reach = foot.DistanceTo(new Vector3(lip.X, Terrain.WaterLevel, lip.Z));
            for (int r = 0; r <= rows; r++)
            {
                float t = r / (float)rows;
                float fwd = reach * Mathf.Sqrt(t) * 0.85f + 0.15f;
                float y = top + 0.05f - drop * t * t * 0.8f - drop * 0.2f * t;
                for (int c = 0; c <= cols; c++)
                {
                    float u = c / (float)cols;
                    float spread = w * (0.9f + 0.25f * t);
                    float bulge = Mathf.Sin(u * Mathf.Pi) * 0.25f * t;
                    var p = lip + dir * (fwd + bulge) + side * (u - 0.5f) * spread;
                    verts[r * (cols + 1) + c] = new Vector3(p.X, y, p.Z);
                    uvs[r * (cols + 1) + c] = new Vector2(u, t * drop * 0.8f);
                }
            }
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int i0 = r * (cols + 1) + c, i1 = i0 + 1, i2 = i0 + cols + 1, i3 = i2 + 1;
                foreach (int i in new[] { i0, i2, i1, i1, i2, i3 }) { st.SetUV(uvs[i]); st.AddVertex(verts[i]); }
            }
            st.GenerateNormals();
            node.AddChild(new MeshInstance3D { Name = "Sheet", Mesh = st.Commit(), MaterialOverride = FallMaterial(1.7f, 0.55f, 1f, drop * 0.8f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

            // The stream that feeds it, running across the high ground towards the lip.
            var ribbon = new SurfaceTool();
            ribbon.Begin(Mesh.PrimitiveType.Triangles);
            const int seg = 24;
            float length = 14f;
            var prevL = Vector3.Zero; var prevR = Vector3.Zero; float prevV = 0;
            for (int k = 0; k <= seg; k++)
            {
                float d = length * (1f - k / (float)seg);
                var c = lip - dir * d + side * Mathf.Sin(d * 0.45f) * 0.6f;
                float gw = w * Mathf.Lerp(0.85f, 0.55f, d / length);
                var l = c - side * gw * 0.5f; var rr = c + side * gw * 0.5f;
                l.Y = _terrain.GroundHeight(l.X, l.Z) + 0.07f;
                rr.Y = _terrain.GroundHeight(rr.X, rr.Z) + 0.07f;
                l.Y = rr.Y = Mathf.Max(Mathf.Max(l.Y, rr.Y), top + 0.04f - 0.02f * d);
                float v = (length - d) * 0.35f;
                if (k > 0)
                {
                    void V(Vector3 p, float uu, float vv) { ribbon.SetUV(new Vector2(uu, vv)); ribbon.AddVertex(p); }
                    V(prevL, 0, prevV); V(l, 0, v); V(prevR, 1, prevV);
                    V(prevR, 1, prevV); V(l, 0, v); V(rr, 1, v);
                }
                prevL = l; prevR = rr; prevV = v;
            }
            ribbon.GenerateNormals();
            node.AddChild(new MeshInstance3D { Name = "Stream", Mesh = ribbon.Commit(), MaterialOverride = FallMaterial(0.5f, 0.8f, 0f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

            // White water and spray at the foot, a little mist drifting off it.
            node.AddChild(Spray("Foam", foot + dir * 0.6f, new Vector3(w * 0.5f, 0.1f, 1.2f), dir, Scaled(220), 1.6f, 0.9f, new Color(0.95f, 0.98f, 1f, 0.5f), 1.2f, 2.6f));
            node.AddChild(Spray("Mist", foot + dir * 1.2f + Vector3.Up * 0.5f, new Vector3(w * 0.6f, 0.4f, 1.6f), Vector3.Up, Scaled(90), 3.5f, 0.6f, new Color(0.9f, 0.94f, 1f, 0.18f), 2.5f, 5f));
            node.AddChild(Spray("LipSpray", lip + dir * 0.4f, new Vector3(w * 0.45f, 0.05f, 0.3f), dir + Vector3.Down * 0.3f, Scaled(60), 1.0f, 1.6f, new Color(1f, 1f, 1f, 0.35f), 0.4f, 0.9f));
        }
    }

    private static int Scaled(int n) => Settings.Quality switch { 0 => Math.Max(8, n / 4), 1 => Math.Max(8, n / 2), _ => n };

    private static CpuParticles3D Spray(string name, Vector3 at, Vector3 extents, Vector3 dir, int amount, float life, float speed, Color colour, float sizeMin, float sizeMax)
    {
        return new CpuParticles3D
        {
            Name = name,
            Amount = amount,
            Lifetime = life,
            Preprocess = life,
            Position = at,
            Mesh = new QuadMesh { Size = Vector2.One * sizeMin },
            MaterialOverride = Effects.SmokeMat,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = extents,
            Direction = dir.Normalized(),
            Spread = 35f,
            InitialVelocityMin = speed * 0.5f,
            InitialVelocityMax = speed,
            Gravity = new Vector3(0, 0.25f, 0),
            ScaleAmountCurve = Effects.Grow(1f, sizeMax / Mathf.Max(0.01f, sizeMin)),
            ColorRamp = Effects.Ramp((0f, new Color(colour, 0f)), (0.2f, colour), (1f, new Color(colour, 0f))),
            Emitting = true,
        };
    }

    // ---------------------------------------------------------------- volcano

    /// <summary>Volcanic maps: an ash plume and an orange glow rising from each lava lake.</summary>
    private void BuildVolcano()
    {
        if (!Look.LavaLakes) return;
        // Group lava cells into lakes (flood fill) and put a plume over each one's centre.
        var seen = new bool[_terrain.Width * _terrain.Height];
        for (int y = 0; y < _terrain.Height; y++)
        for (int x = 0; x < _terrain.Width; x++)
        {
            if (seen[y * _terrain.Width + x] || _terrain.TypeAt(x, y) != CellType.Water) continue;
            var stack = new Stack<(int, int)>();
            stack.Push((x, y));
            seen[y * _terrain.Width + x] = true;
            float sx = 0, sy = 0; int n = 0;
            while (stack.Count > 0)
            {
                var (cx, cy) = stack.Pop();
                sx += cx; sy += cy; n++;
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int nx = cx + dx, ny = cy + dy;
                    if (nx < 0 || ny < 0 || nx >= _terrain.Width || ny >= _terrain.Height) continue;
                    int k = ny * _terrain.Width + nx;
                    if (seen[k] || _terrain.TypeAt(nx, ny) != CellType.Water) continue;
                    seen[k] = true;
                    stack.Push((nx, ny));
                }
            }
            if (n < 6) continue;
            var at = new Vector3(sx / n + 0.5f, Terrain.WaterLevel, sy / n + 0.5f);
            float size = Mathf.Clamp(Mathf.Sqrt(n) * 0.45f, 1.5f, 5f);
            var plume = Effects.Smoke(size, true);
            plume.Name = "VolcanoPlume";
            plume.Amount = 28;
            plume.Lifetime = 9f;
            plume.InitialVelocityMin = 1.2f;
            plume.InitialVelocityMax = 2.2f;
            plume.EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere;
            plume.EmissionSphereRadius = size * 0.5f;
            plume.Position = at + Vector3.Up * 0.5f;
            AddChild(plume);
            AddChild(new OmniLight3D
            {
                Name = "LavaGlow",
                Position = at + Vector3.Up * 1.5f,
                LightColor = new Color(1f, 0.45f, 0.15f),
                LightEnergy = 2.2f,
                OmniRange = size * 4f,
                ShadowEnabled = false,
            });
        }
    }

    // ---------------------------------------------------------------- ice

    /// <summary>Snow maps: shelf ice along the shores and floes drifting on open water.</summary>
    private void BuildIce()
    {
        if (!Look.Ice) return;
        var rng = new RandomNumberGenerator { Seed = (ulong)(_map.Seed * 23 + 1) };
        var list = new List<Transform3D>();
        for (int y = 0; y < _terrain.Height; y++)
        for (int x = 0; x < _terrain.Width; x++)
        {
            if (_terrain.TypeAt(x, y) != CellType.Water) continue;
            float shore = _terrain.Shore(x + 0.5f, y + 0.5f);
            bool nearFalls = false;
            foreach (var f in _terrain.Falls)
                if (Mathf.Abs(f.X - x) + Mathf.Abs(f.Y - y) < 12f) nearFalls = true;
            if (nearFalls) continue;
            float density = 0.06f + 0.75f * Terrain.SmoothStep(-3.5f, -0.8f, shore);
            if (rng.Randf() > density) continue;
            float s = shore > -2f ? rng.RandfRange(0.8f, 1.5f) : rng.RandfRange(0.35f, 0.9f);
            var basis = Basis.FromEuler(new Vector3(0, rng.RandfRange(0, Mathf.Tau), 0)).Scaled(new Vector3(s * rng.RandfRange(0.8f, 1.4f), 1f, s));
            list.Add(new Transform3D(basis, new Vector3(x + rng.Randf(), Terrain.WaterLevel + 0.02f, y + rng.Randf())));
        }
        if (list.Count == 0) return;
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = FloeMesh(), InstanceCount = list.Count };
        for (int i = 0; i < list.Count; i++) mm.SetInstanceTransform(i, list[i]);
        var mat = new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.92f, 0.97f), Roughness = 0.35f, Metallic = 0f, RimEnabled = true, Rim = 0.2f };
        AddChild(new MultiMeshInstance3D { Name = "Ice", Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    /// <summary>A thin, irregular slab of ice.</summary>
    private static Mesh FloeMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var rng = new RandomNumberGenerator { Seed = 77 };
        const int n = 9;
        var rim = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.Tau / n;
            float r = 0.5f * rng.RandfRange(0.7f, 1.1f);
            rim[i] = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
        }
        var up = new Vector3(0, 0.06f, 0);
        for (int i = 0; i < n; i++)
        {
            var a = rim[i]; var b = rim[(i + 1) % n];
            st.AddVertex(up); st.AddVertex(b + up); st.AddVertex(a + up);
            st.AddVertex(a + up); st.AddVertex(b + up); st.AddVertex(b - up * 0.5f);
            st.AddVertex(a + up); st.AddVertex(b - up * 0.5f); st.AddVertex(a - up * 0.5f);
        }
        st.GenerateNormals();
        return st.Commit();
    }
}
