using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.UI;

namespace Rts.Presentation;

/// <summary>
/// Grass tufts and wild flowers on open ground, swaying in the map's wind. Drawn in chunks of
/// 16×16 cells so the GPU skips what's off screen, faded out when the camera is far away, and
/// flattened under buildings and wherever vehicles drive (GroundMarks blue channel).
/// Density follows the graphics quality: none on Low.
/// </summary>
public static class GrassField
{
    private const int Chunk = 16;
    private static Shader _shader;
    private static Mesh _tuft;

    public static Node3D Build(Terrain t, TerrainView view, Texture2D marks)
    {
        int q = Settings.Quality;
        var root = new Node3D { Name = "Grass" };
        var look = ThemeLook.For(t.Theme);
        if (q == 0 || look.GrassDensity <= 0f) return root;
        float perCell = look.GrassDensity * q switch { 1 => 2.5f, 2 => 5f, _ => 8f };

        var mat = new ShaderMaterial { Shader = Shader };
        mat.SetShaderParameter("marks_map", marks);
        mat.SetShaderParameter("map_size", new Vector2(t.Width, t.Height));
        mat.SetShaderParameter("wind", new Vector2(Effects.Wind.X, Effects.Wind.Z));
        mat.SetShaderParameter("base_col", look.BladeBase);
        mat.SetShaderParameter("tip_col", look.BladeTip);
        mat.SetShaderParameter("noise_tex", TerrainView.SharedNoise);

        var rng = new RandomNumberGenerator { Seed = 4711 };
        for (int cy = 0; cy < t.Height; cy += Chunk)
        for (int cx = 0; cx < t.Width; cx += Chunk)
        {
            var list = new List<Transform3D>();
            var cols = new List<Color>();
            for (int y = cy; y < Mathf.Min(cy + Chunk, t.Height); y++)
            for (int x = cx; x < Mathf.Min(cx + Chunk, t.Width); x++)
            {
                if (t.TypeAt(x, y) != CellType.Grass) continue;
                // Thinner near forests (shade) and none right at the water.
                float n = perCell * (t.CoverAt(new Vec2(x + 0.5f, y + 0.5f)) ? 0.6f : 1f);
                int count = (int)n + (rng.Randf() < n - (int)n ? 1 : 0);
                for (int i = 0; i < count; i++)
                {
                    float px = x + rng.Randf(), pz = y + rng.Randf();
                    float gy = view.GroundAt(new Vec2(px, pz));
                    float s = rng.RandfRange(0.6f, 1.25f);
                    var basis = Basis.FromEuler(new Vector3(0, rng.RandfRange(0, Mathf.Tau), 0)).Scaled(new Vector3(s, s * rng.RandfRange(0.8f, 1.3f) * look.GrassHeight, s));
                    list.Add(new Transform3D(basis, new Vector3(px, gy, pz)));
                    // Mostly grass greens, the odd yellow or white flower tuft.
                    float f = rng.Randf();
                    cols.Add(f < look.Flowers * 0.6f ? look.Flower : f < look.Flowers ? new Color(0.92f, 0.92f, 0.95f) : new Color(rng.RandfRange(0.85f, 1.1f), rng.RandfRange(0.9f, 1.1f), rng.RandfRange(0.85f, 1f)));
                }
            }
            if (list.Count == 0) continue;
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = Tuft,
                InstanceCount = list.Count,
            };
            for (int i = 0; i < list.Count; i++)
            {
                mm.SetInstanceTransform(i, list[i]);
                mm.SetInstanceColor(i, cols[i]);
            }
            root.AddChild(new MultiMeshInstance3D
            {
                Name = $"Grass_{cx}_{cy}",
                Multimesh = mm,
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                GIMode = GeometryInstance3D.GIModeEnum.Disabled,
                VisibilityRangeEnd = q >= 3 ? 110f : 85f,
                VisibilityRangeEndMargin = 15f,
                VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
            });
        }
        return root;
    }

    /// <summary>Five thin curved blades leaning out from a common root.</summary>
    private static Mesh Tuft
    {
        get
        {
            if (_tuft != null) return _tuft;
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            var rng = new RandomNumberGenerator { Seed = 9 };
            for (int b = 0; b < 5; b++)
            {
                float a = b * Mathf.Tau / 5f + rng.RandfRange(-0.3f, 0.3f);
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var side = new Vector3(-dir.Z, 0, dir.X);
                float h = rng.RandfRange(0.34f, 0.58f), w = 0.035f, lean = rng.RandfRange(0.08f, 0.18f);
                var root = dir * 0.03f;
                // Three segments, narrowing to a point and curving outwards.
                Vector3 P(float t) => root + dir * lean * t * t + Vector3.Up * h * t;
                float W(float t) => w * (1f - t);
                for (int k = 0; k < 3; k++)
                {
                    float t0 = k / 3f, t1 = (k + 1) / 3f;
                    var a0 = P(t0) - side * W(t0); var b0 = P(t0) + side * W(t0);
                    var a1 = P(t1) - side * W(t1); var b1 = P(t1) + side * W(t1);
                    void V(Vector3 p, float v) { st.SetUV(new Vector2(0, v)); st.SetNormal(Vector3.Up); st.AddVertex(p); }
                    V(a0, t0); V(b0, t0); V(a1, t1);
                    V(b0, t0); V(b1, t1); V(a1, t1);
                }
            }
            return _tuft = st.Commit();
        }
    }

    private static Shader Shader => _shader ??= new Shader
    {
        Code = @"
shader_type spatial;
render_mode cull_disabled, diffuse_lambert_wrap, specular_disabled;
uniform sampler2D marks_map : filter_linear, repeat_disable;
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform vec2 map_size = vec2(160.0, 112.0);
uniform vec2 wind = vec2(0.5, 0.2);
uniform vec3 base_col = vec3(0.10, 0.17, 0.04);
uniform vec3 tip_col = vec3(0.40, 0.52, 0.16);
varying float tip;
varying vec3 tint;
void vertex() {
	tint = COLOR.rgb;
	vec3 root = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	tip = UV.y;
	// Flattened by buildings, vehicles and blasts.
	float flattened = texture(marks_map, clamp(root.xz / map_size, vec2(0.001), vec2(0.999))).b;
	VERTEX.y *= 1.0 - 0.85 * flattened;
	// Wind: a steady lean plus gusts rolling across the field.
	float gust = texture(noise_tex, root.xz * 0.02 - wind * TIME * 0.05).r;
	float sway = sin(TIME * 2.1 + root.x * 0.7 + root.z * 0.5) * 0.35 + gust * 1.4;
	vec3 w = vec3(wind.x, 0.0, wind.y);
	vec3 local_w = (inverse(MODEL_MATRIX) * vec4(w, 0.0)).xyz;
	VERTEX += local_w * sway * tip * tip * 0.22 * (1.0 - flattened);
	NORMAL = vec3(0.0, 1.0, 0.0);
}
void fragment() {
	vec3 c = mix(base_col, tip_col, tip) * tint;
	ALBEDO = c;
	BACKLIGHT = tip_col * 0.25 * tip;
	ROUGHNESS = 0.85;
	AO = mix(0.55, 1.0, tip);
	AO_LIGHT_AFFECT = 0.4;
}",
    };
}
