shader_type spatial;
render_mode cull_disabled;

uniform sampler2D grass_rock_map : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D grass_rock_normal : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D grass_rock_arm : filter_linear_mipmap, repeat_enable;
uniform sampler2D soil_gravel_map : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float grass_rock_metres = 16.0;
uniform float soil_gravel_metres = 5.6;
uniform float normal_strength = 0.18;
uniform bool use_surface_detail_maps = true;

varying vec3 world_position;
varying float slope;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 world_normal = normalize(MODEL_NORMAL_MATRIX * NORMAL);
	slope = 1.0 - clamp(abs(world_normal.y), 0.0, 1.0);
}

void fragment() {
	vec2 grass_uv = world_position.xz / grass_rock_metres;
	vec2 soil_uv = world_position.xz / soil_gravel_metres;
	vec3 grass_rock = texture(grass_rock_map, grass_uv).rgb;
	vec3 soil_gravel = texture(soil_gravel_map, soil_uv).rgb;
	float macro = texture(grass_rock_map, world_position.zx / (grass_rock_metres * 7.1)).g;
	float high_rock = smoothstep(0.29, 0.39, COLOR.b);
	float exposed_slope = smoothstep(0.17, 0.72, slope);
	float soil_weight = clamp(max(high_rock * 0.58, exposed_slope * 0.72) + (macro - 0.5) * 0.08,
		0.0, 0.90);
	vec3 terrain_tint = mix(vec3(1.16, 1.12, 1.02), COLOR.rgb * 2.0, 0.12);
	ALBEDO = mix(grass_rock, soil_gravel, soil_weight) * terrain_tint * (0.92 + macro * 0.16);

	if (use_surface_detail_maps) {
		vec3 detail_normal = texture(grass_rock_normal, grass_uv).rgb * 2.0 - 1.0;
		NORMAL = normalize(NORMAL + mat3(VIEW_MATRIX) * vec3(detail_normal.r, 0.0, -detail_normal.g) * normal_strength);

		vec3 arm = texture(grass_rock_arm, grass_uv).rgb;
		ROUGHNESS = clamp(arm.g, 0.68, 1.0);
		AO = mix(1.0, arm.r, 0.28);
	} else {
		ROUGHNESS = 0.92;
		AO = 1.0;
	}
}
