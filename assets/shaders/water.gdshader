// optiWaR sea: gentle waves, depth-based colour, ripples, Fresnel reflections, surf and whitecaps.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_schlick_ggx;

uniform sampler2D depth_map : filter_linear, repeat_disable; // R = water depth 0..1
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform vec2 area_origin = vec2(-40.0, -40.0);
uniform vec2 area_size = vec2(240.0, 192.0);

varying vec3 wp;

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float t = TIME;
	VERTEX.y += (sin(wp.x * 0.33 + t * 1.2) + cos(wp.z * 0.27 + t * 0.9)) * 0.045;
}

void fragment() {
	vec2 uv = (wp.xz - area_origin) / area_size;
	float depth = texture(depth_map, clamp(uv, vec2(0.001), vec2(0.999))).r;
	vec2 f1 = wp.xz * 0.07 + vec2(TIME * 0.021, TIME * 0.013);
	vec2 f2 = wp.xz * 0.12 - vec2(TIME * 0.016, -TIME * 0.019);
	float a = texture(noise_tex, f1).r;
	float b = texture(noise_tex, f2).r;
	float n = a * 0.5 + b * 0.5;

	// Natural sea colours: green-grey over sand, dark blue in deep water.
	vec3 shallow = vec3(0.10, 0.30, 0.29);
	vec3 deep = vec3(0.015, 0.075, 0.12);
	vec3 col = mix(shallow, deep, smoothstep(0.02, 0.75, depth));
	col += (n - 0.5) * 0.04;

	// Small detail ripples on top of the big ones.
	float c = texture(noise_tex, wp.xz * 0.45 + vec2(TIME * 0.05, TIME * 0.03)).r;

	// Foam: breaking surf along the beach.
	float surf_band = smoothstep(0.16, 0.0, depth);
	float wave_line = 0.5 + 0.5 * sin(TIME * 1.6 - depth * 40.0 + n * 6.0);
	float surf = surf_band * smoothstep(0.45, 0.8, n * 0.6 + wave_line * 0.5);
	float caps = 0.0; // open-sea whitecaps looked like noise from the RTS camera; surf only
	float foam = clamp(surf + caps, 0.0, 1.0) * mix(0.6, 1.0, c);
	col = mix(col, vec3(0.86, 0.9, 0.9), foam * 0.9);

	vec3 nrm = normalize(vec3((a - 0.5) * 0.45 + (c - 0.5) * 0.12, 1.0, (b - 0.5) * 0.45 + (c - 0.5) * 0.12));
	vec3 n_view = normalize((VIEW_MATRIX * vec4(nrm, 0.0)).xyz);
	NORMAL = n_view;
	// More reflective at grazing angles (Fresnel), like real water.
	float fres = pow(1.0 - clamp(dot(n_view, VIEW), 0.0, 1.0), 4.0);
	col = mix(col, vec3(0.38, 0.46, 0.52), fres * 0.25 * (1.0 - foam));
	ALBEDO = col;
	ALPHA = mix(0.55, 0.95, smoothstep(0.0, 0.45, depth)) + foam * 0.3;
	ROUGHNESS = mix(0.04, 0.6, foam);
	SPECULAR = 0.55;
	METALLIC = 0.0;
}
