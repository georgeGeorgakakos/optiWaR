// optiWaR terrain: blends grass, forest dirt, sand, pavement, rock and oil-stained ground
// from a per-cell type map. Each layer uses a photo texture when one is installed
// (see data/terrain_textures.json) and a procedural colour otherwise.
shader_type spatial;
render_mode cull_back;

uniform sampler2D type_map : filter_linear, repeat_disable; // R sand, G oil, B pavement (1) / rock (0.5), A forest
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform vec2 map_size = vec2(160.0, 112.0);
uniform float water_level = -0.35;
// 0 temperate (snow only on high peaks), 1 snow, 2 desert.
uniform int theme = 0;

// Photo layers: albedo, normal (OpenGL), tint, params = (1/scale, normal strength, green sign).
#define LAYER(n) \
	uniform bool has_##n = false; \
	uniform sampler2D n##_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable; \
	uniform sampler2D n##_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable; \
	uniform vec3 n##_tint = vec3(1.0); \
	uniform vec3 n##_params = vec3(0.15, 1.0, 1.0);

LAYER(grass)
LAYER(dirt)
LAYER(sand)
LAYER(rock)
LAYER(pavement)
LAYER(oil)

varying vec3 world_pos;
varying vec3 world_normal;

struct Surf {
	vec3 albedo;
	vec2 slope;   // tangent-space normal xy (x along world X, y along world Z)
	float height; // pseudo height for blending, 0..1
};

// Two rotated samples at different scales, mixed by large-scale noise, hide the repeat.
Surf sample_layer(sampler2D alb, sampler2D nor, vec3 tint, vec3 p, vec2 xz, float macro) {
	vec2 uv1 = xz * p.x;
	vec2 uv2 = mat2(vec2(0.8, -0.6), vec2(0.6, 0.8)) * xz * p.x * 0.61 + vec2(0.37, 0.71);
	vec3 a1 = texture(alb, uv1).rgb;
	vec3 a2 = texture(alb, uv2).rgb;
	vec3 n1 = texture(nor, uv1).rgb * 2.0 - 1.0;
	vec3 n2 = texture(nor, uv2).rgb * 2.0 - 1.0;
	// Rotate the second sample's normal back into world orientation.
	n2.xy = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8)) * n2.xy;
	float m = smoothstep(0.35, 0.65, macro);
	Surf s;
	s.albedo = mix(a1, a2, m) * tint;
	vec2 nxy = mix(n1.xy, n2.xy, m);
	nxy.y *= p.z;
	s.slope = nxy * p.y;
	s.height = dot(s.albedo, vec3(0.33));
	return s;
}

Surf flat_surf(vec3 c) {
	Surf s;
	s.albedo = c;
	s.slope = vec2(0.0);
	s.height = 0.5;
	return s;
}

// Mask-driven blend that lets the brighter/higher texels of the top layer poke through first.
float hmask(float mask, float h_top, float h_under) {
	return smoothstep(0.0, 1.0, clamp(mask * 1.7 - 0.35 + (h_top - h_under) * 1.2, 0.0, 1.0));
}

Surf blend(Surf a, Surf b, float t) {
	Surf s;
	s.albedo = mix(a.albedo, b.albedo, t);
	s.slope = mix(a.slope, b.slope, t);
	s.height = mix(a.height, b.height, t);
	return s;
}

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec2 xz = world_pos.xz;
	vec2 uv = xz / map_size;
	vec4 t = texture(type_map, clamp(uv, vec2(0.001), vec2(0.999)));
	// Outside the playable area there's only natural ground (sand near the sea).
	vec2 edge = min(uv, 1.0 - uv);
	float inside = smoothstep(-0.004, 0.004, min(edge.x, edge.y));
	t = mix(vec4(world_pos.y < water_level + 0.6 ? 1.0 : 0.0, 0.0, 0.0, 0.0), t, inside);
	float n1 = texture(noise_tex, xz * 0.031).r;
	float n2 = texture(noise_tex, xz * 0.19).r;
	float n3 = texture(noise_tex, xz * 0.9).r;
	float macro = texture(noise_tex, xz * 0.013 + 0.5).r;

	// ---- layers
	Surf grass;
	if (has_grass) {
		grass = sample_layer(grass_albedo, grass_normal, grass_tint, grass_params, xz, macro);
	} else {
		vec3 g = mix(vec3(0.17, 0.27, 0.09), vec3(0.33, 0.39, 0.14), n1);
		g = mix(g, vec3(0.45, 0.40, 0.24), smoothstep(0.58, 0.82, n2) * 0.5);
		grass = flat_surf(g * (0.92 + 0.16 * n3));
	}
	Surf dirt = has_dirt
		? sample_layer(dirt_albedo, dirt_normal, dirt_tint, dirt_params, xz, macro)
		: flat_surf(vec3(0.11, 0.17, 0.07) * (0.9 + 0.2 * n3));
	Surf sand = has_sand
		? sample_layer(sand_albedo, sand_normal, sand_tint, sand_params, xz, macro)
		: flat_surf(mix(vec3(0.66, 0.58, 0.40), vec3(0.78, 0.70, 0.50), n2) * (0.95 + 0.1 * n3));
	Surf pave = has_pavement
		? sample_layer(pavement_albedo, pavement_normal, pavement_tint, pavement_params, xz, macro)
		: flat_surf(mix(vec3(0.30, 0.29, 0.28), vec3(0.40, 0.39, 0.37), n2) * (0.92 + 0.12 * n3));
	Surf oil = has_oil
		? sample_layer(oil_albedo, oil_normal, oil_tint, oil_params, xz, macro)
		: flat_surf(mix(vec3(0.05, 0.04, 0.035), vec3(0.16, 0.13, 0.09), n2));
	Surf rock = has_rock
		? sample_layer(rock_albedo, rock_normal, rock_tint, rock_params, xz, macro)
		: flat_surf(mix(vec3(0.38, 0.36, 0.33), vec3(0.56, 0.54, 0.50), n2) * (0.9 + 0.2 * n3));

	// Desert: dunes instead of grass, reddish sandstone instead of grey rock.
	if (theme == 2) {
		grass = sand;
		grass.albedo *= mix(vec3(1.0, 0.88, 0.70), vec3(1.08, 0.97, 0.80), n1);
		dirt = sand;
		dirt.albedo *= vec3(0.82, 0.68, 0.52);
		rock.albedo *= vec3(1.15, 0.84, 0.64);
	}

	// Large-scale brightness/hue variation so wide grass areas don't look uniform.
	grass.albedo *= mix(vec3(0.88, 0.92, 0.85), vec3(1.08, 1.04, 0.96), n1);

	// ---- blend
	float jitter = (n2 - 0.5) * 0.35;
	Surf s = grass;
	s = blend(s, dirt, hmask(clamp(t.a + jitter, 0.0, 1.0), dirt.height, s.height));
	s = blend(s, sand, hmask(smoothstep(0.15, 0.85, t.r + jitter), sand.height, s.height));
	// B channel: 1 = pavement, 0.5 = rocky ground.
	float pave_mask = smoothstep(0.7, 0.9, t.b);
	float rocky = clamp(1.0 - abs(t.b - 0.5) * 3.0, 0.0, 1.0) * (1.0 - pave_mask);
	s = blend(s, pave, pave_mask);
	float oil_mask = hmask(smoothstep(0.3, 0.7, t.g + (n2 - 0.5) * 0.6), 1.0 - oil.height, 1.0 - s.height);
	s = blend(s, oil, oil_mask);

	float slope = 1.0 - clamp(world_normal.y, 0.0, 1.0);
	s = blend(s, rock, hmask(max(smoothstep(0.2, 0.42, slope), rocky), rock.height, s.height));

	// Snow: covers flat ground on snow maps, and the high peaks everywhere else.
	float snow = 0.0;
	if (theme == 1 || (theme == 0 && world_pos.y > 4.8)) {
		float cover = theme == 1 ? 1.0 : smoothstep(4.8, 6.0, world_pos.y);
		float flat_ground = smoothstep(0.42, 0.2, slope);
		snow = cover * flat_ground * (1.0 - pave_mask * 0.5) * (1.0 - oil_mask * 0.9);
		snow *= smoothstep(water_level + 0.08, water_level + 0.4, world_pos.y);
		snow *= smoothstep(0.15, 0.45, n2 * 0.7 + 0.45 - t.a * 0.2);
		vec3 sc = mix(vec3(0.78, 0.83, 0.9), vec3(0.95, 0.96, 0.98), n1) * (0.94 + 0.08 * n3);
		s.albedo = mix(s.albedo, sc, snow);
		s.slope *= 1.0 - 0.7 * snow;
	}

	vec3 c = s.albedo;
	// Wet sand at the waterline, darker seabed below.
	float wet = smoothstep(water_level + 0.35, water_level + 0.02, world_pos.y);
	c = mix(c, c * vec3(0.62, 0.60, 0.56), wet * 0.85);
	float deep = smoothstep(water_level - 0.2, water_level - 2.2, world_pos.y);
	c = mix(c, vec3(0.17, 0.24, 0.24), deep);

	// Darken beyond the playable area.
	vec2 outside = max(-xz, xz - map_size);
	float o = clamp(max(outside.x, outside.y) / 8.0, 0.0, 1.0);
	c *= 1.0 - 0.3 * o;

	// Per-pixel normal: perturb the mesh normal by the blended texture slope.
	vec3 nrm = normalize(world_normal + vec3(s.slope.x, 0.0, -s.slope.y) * (1.0 - deep));
	NORMAL = normalize((VIEW_MATRIX * vec4(nrm, 0.0)).xyz);

	ALBEDO = c;
	ROUGHNESS = mix(mix(0.95, 0.7, snow), 0.3, max(oil_mask * 0.8, wet * 0.6));
	SPECULAR = mix(0.3, 0.55, max(oil_mask, wet * 0.5));
}
