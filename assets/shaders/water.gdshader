// optiWaR water: sea, lakes and rivers.
//  - Real depth from the depth buffer: clear shallows over sand, colour absorbed with depth.
//  - Refraction: the river bed and shore show through, bent by the waves.
//  - Foam lines along every bank and around rocks, ships and bridge piers.
//  - Rivers flow downstream (flow map), lakes and the sea drift with the wind.
//  - Sun glints and sky reflection (Fresnel); screen-space reflections when enabled.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_schlick_ggx;

uniform sampler2D depth_map : filter_linear, repeat_disable;   // R = baked water depth 0..1 (fallback)
uniform sampler2D flow_map : filter_linear, repeat_disable;    // RG = river flow direction, B = speed
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;
uniform sampler2D screen_texture : hint_screen_texture, filter_linear_mipmap;
uniform vec2 area_origin = vec2(-40.0, -40.0);
uniform vec2 area_size = vec2(240.0, 192.0);
uniform vec2 wind = vec2(0.5, 0.2);
uniform bool use_screen = true;         // refraction + real depth (off on Low)
uniform int theme = 0;                  // 0 temperate, 1 snow, 2 dry
uniform vec3 shallow_col = vec3(0.11, 0.30, 0.28);  // per map theme (ThemeLook.cs)
uniform vec3 deep_col = vec3(0.015, 0.075, 0.12);
uniform float lava = 0.0;               // 1 = molten rock instead of water (volcanic crater)
uniform float night = 0.0;

varying vec3 wp;

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float t = TIME;
	VERTEX.y += (sin(wp.x * 0.33 + t * 1.2) + cos(wp.z * 0.27 + t * 0.9)) * 0.04;
}

// Normal-ish ripple value from scrolling noise; returns (dx, dz) slope.
vec2 ripple(vec2 p, vec2 drift, float scale) {
	float h = texture(noise_tex, p * scale + drift).r;
	float hx = texture(noise_tex, (p + vec2(0.35, 0.0)) * scale + drift).r;
	float hz = texture(noise_tex, (p + vec2(0.0, 0.35)) * scale + drift).r;
	return vec2(hx - h, hz - h);
}

void fragment() {
	vec2 uv = clamp((wp.xz - area_origin) / area_size, vec2(0.001), vec2(0.999));
	float baked = texture(depth_map, uv).r;
	vec3 flow = texture(flow_map, uv).rgb;
	vec2 fdir = (flow.rg * 2.0 - 1.0);
	float fspeed = flow.b;

	// Flow mapping: two phases blended so the texture never stretches too far.
	float t = TIME * 0.35;
	float ph0 = fract(t), ph1 = fract(t + 0.5);
	float w0 = 1.0 - abs(ph0 * 2.0 - 1.0);
	vec2 drift = wind * TIME * 0.012;
	vec2 r0 = ripple(wp.xz - fdir * ph0 * 2.2 * fspeed, drift, 0.05) + ripple(wp.xz - fdir * ph0 * 2.2 * fspeed, -drift * 1.3, 0.13) * 0.5;
	vec2 r1 = ripple(wp.xz - fdir * ph1 * 2.2 * fspeed, drift, 0.05) + ripple(wp.xz - fdir * ph1 * 2.2 * fspeed, -drift * 1.3, 0.13) * 0.5;
	vec2 slope = mix(r1, r0, w0) * (0.55 + fspeed * 0.35);
	float fine = texture(noise_tex, wp.xz * 0.5 - fdir * TIME * 0.6 * fspeed + drift * 3.0).r;

	vec3 nrm = normalize(vec3(-slope.x * 1.6 + (fine - 0.5) * 0.05, 1.0, -slope.y * 1.6 + (fine - 0.5) * 0.05));
	vec3 n_view = normalize((VIEW_MATRIX * vec4(nrm, 0.0)).xyz);

	// Water colours per theme.
	vec3 shallow = shallow_col;
	vec3 deep = deep_col;

	// Depth and shoreline from the baked depth map (reliable on every renderer).
	float water_depth = baked * 4.0;
	vec3 col = mix(shallow, deep, smoothstep(0.02, 0.75, baked));
	float shore = smoothstep(0.12, 0.0, baked);
	if (use_screen) {
		// Refraction: in the shallows, show the bed through the water, bent by the waves.
		vec2 ruv = SCREEN_UV + n_view.xy * 0.03 * clamp(water_depth, 0.0, 1.0);
		float raw = texture(depth_texture, ruv).r;
		vec4 p2 = INV_PROJECTION_MATRIX * vec4(ruv * 2.0 - 1.0, raw, 1.0);
		p2.xyz /= p2.w;
		if (p2.z > VERTEX.z) ruv = SCREEN_UV; // something above the water: don't bend it in
		vec3 bed = textureLod(screen_texture, ruv, 0.0).rgb;
		vec3 absorb = exp(-water_depth * vec3(1.8, 0.9, 0.65));
		col = mix(col, bed * vec3(0.8, 0.92, 0.92), clamp(absorb * 0.85, 0.0, 0.85));
	}

	// Foam: along banks and around anything standing in the water, broken up by the waves.
	float churn = texture(noise_tex, wp.xz * 0.35 - fdir * TIME * 0.5 * fspeed + vec2(TIME * 0.03, 0.0)).r;
	float lap = 0.5 + 0.5 * sin(TIME * 1.7 - water_depth * 9.0 + churn * 5.0);
	float foam = shore * smoothstep(0.35, 0.75, churn * 0.7 + lap * 0.45);
	// Rivers: streaks of white water where the flow is fast.
	foam += fspeed * smoothstep(0.72, 0.9, fine) * 0.35;
	foam = clamp(foam, 0.0, 1.0);
	vec3 foam_col = mix(vec3(0.88, 0.92, 0.93), vec3(0.35, 0.4, 0.5), night);
	col = mix(col, foam_col, foam * 0.85);

	// Sky reflection at grazing angles (Fresnel). Real reflections come from SSR when enabled.
	float fres = pow(1.0 - clamp(dot(n_view, VIEW), 0.0, 1.0), 4.0);
	col = mix(col, mix(vec3(0.36, 0.44, 0.5), vec3(0.05, 0.07, 0.12), night), fres * 0.22 * (1.0 - foam));

	NORMAL = n_view;
	ALBEDO = col;
	ALPHA = use_screen ? 1.0 : mix(0.55, 0.95, smoothstep(0.0, 0.45, baked)) + foam * 0.3;
	ROUGHNESS = mix(0.14, 0.6, foam);
	SPECULAR = 0.32;
	METALLIC = 0.0;
	if (lava > 0.5) {
		// Molten rock: a slowly churning black crust over bright orange, glowing in the dark.
		vec2 lp = wp.xz * 0.18 + vec2(TIME * 0.02, -TIME * 0.015);
		float crust = texture(noise_tex, lp).r * 0.6 + texture(noise_tex, lp * 3.1 - TIME * 0.01).r * 0.4;
		float hot = smoothstep(0.58, 0.4, crust) * (0.6 + 0.4 * smoothstep(0.0, 0.5, baked));
		float pulse = 0.8 + 0.2 * sin(TIME * 0.9 + crust * 9.0);
		NORMAL = normalize((VIEW_MATRIX * vec4(normalize(vec3(slope.x * 0.6, 1.0, slope.y * 0.6)), 0.0)).xyz);
		ALBEDO = mix(vec3(0.05, 0.04, 0.035), vec3(0.9, 0.3, 0.05), hot);
		EMISSION = vec3(1.0, 0.36, 0.06) * hot * 3.0 * pulse + vec3(1.0, 0.75, 0.3) * pow(hot, 6.0) * 2.0;
		ALPHA = 1.0;
		ROUGHNESS = mix(0.95, 0.5, hot);
		SPECULAR = 0.1;
	}
}
