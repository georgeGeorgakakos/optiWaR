// optiWaR town buildings: photo wall material (brick/concrete from the Quaternius pack when
// installed) with windows drawn per floor, so any box becomes a believable building.
shader_type spatial;
render_mode cull_back;

uniform bool has_tex = false;
uniform sampler2D wall_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D wall_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D wall_orm : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 tint = vec3(1.0);
uniform float tex_scale = 0.8;        // texture repeats per world unit
uniform float floor_height = 1.0;
uniform float window_spacing = 1.0;
uniform float base_y = 0.0;           // ground level at the building
uniform float plinth = 0.45;          // height of the plain ground-floor band
uniform float lit_seed = 0.0;

varying vec3 wpos;
varying vec3 wnrm;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	bool side_x = abs(wnrm.x) > abs(wnrm.z);
	bool top = abs(wnrm.y) > 0.7;
	vec2 uv = top ? wpos.xz : vec2(side_x ? wpos.z * sign(wnrm.x) : -wpos.x * sign(wnrm.z), wpos.y);

	vec3 albedo = tint * vec3(0.62, 0.58, 0.52);
	float rough = 0.9;
	float ao = 1.0;
	vec3 nrm = wnrm;
	if (has_tex) {
		vec2 tuv = uv * tex_scale;
		albedo = texture(wall_albedo, tuv).rgb * tint;
		vec3 orm = texture(wall_orm, tuv).rgb;
		ao = orm.r;
		rough = orm.g;
		vec3 n = texture(wall_normal, tuv).rgb * 2.0 - 1.0;
		vec3 t = top ? vec3(1, 0, 0) : (side_x ? vec3(0, 0, sign(wnrm.x)) : vec3(-sign(wnrm.z), 0, 0));
		vec3 b = top ? vec3(0, 0, 1) : vec3(0, 1, 0);
		nrm = normalize(wnrm * n.z + t * n.x + b * n.y);
	}

	float h = wpos.y - base_y;
	if (!top) {
		// Windows: one per bay per floor, above the ground-floor band.
		vec2 cell = vec2(uv.x / window_spacing, (h - plinth) / floor_height);
		vec2 f = fract(cell);
		vec2 id = floor(cell);
		float in_win = step(0.22, f.x) * step(f.x, 0.78) * step(0.25, f.y) * step(f.y, 0.82);
		float frame = step(0.18, f.x) * step(f.x, 0.82) * step(0.21, f.y) * step(f.y, 0.86) - in_win;
		float sill = step(0.16, f.x) * step(f.x, 0.84) * step(0.17, f.y) * step(f.y, 0.22);
		float above = step(0.0, h - plinth) ;
		in_win *= above; frame *= above; sill *= above;

		// Glass: dark, glossy, a few panes with curtains/lights for variety.
		float r = hash(id + lit_seed);
		vec3 glass = mix(vec3(0.05, 0.07, 0.09), vec3(0.16, 0.19, 0.22), r);
		glass = mix(glass, vec3(0.45, 0.38, 0.28), step(0.88, r));
		albedo = mix(albedo, glass, in_win);
		rough = mix(rough, 0.08, in_win);
		nrm = normalize(mix(nrm, wnrm, in_win + frame));
		albedo = mix(albedo, vec3(0.78, 0.76, 0.72), max(frame * 0.85, sill));
		rough = mix(rough, 0.6, frame);

		// Ground-floor band: slightly darker and dirtier; grime under the roof edge.
		albedo *= mix(0.78, 1.0, step(plinth, h));
		ao *= mix(0.75, 1.0, smoothstep(0.0, 0.5, h));
	}

	ALBEDO = albedo;
	ROUGHNESS = rough;
	AO = ao;
	SPECULAR = 0.5;
	METALLIC = 0.0;
	NORMAL = normalize((VIEW_MATRIX * vec4(nrm, 0.0)).xyz);
}
