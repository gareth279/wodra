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
uniform vec3 landscape_tint = vec3(1.0);

varying vec3 world_position;
varying vec3 world_normal;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize(MODEL_NORMAL_MATRIX * NORMAL);
}

void fragment() {
	vec3 terrain_axis = normalize(world_normal);
	float slope = 1.0 - clamp(abs(terrain_axis.y), 0.0, 1.0);
	vec2 flat_position = world_position.xz;
	vec2 side_position = flat_position;
	float side_weight = 0.0;
	// Keep Low on its single, cheaper XZ sample path. Medium and High blend a
	// dominant side projection only on steep faces, rather than switching at a
	// hard slope threshold or tripling texture samples across all terrain.
	if (use_surface_detail_maps && slope > 0.40) {
		if (abs(terrain_axis.x) > abs(terrain_axis.z))
			side_position = world_position.zy;
		else
			side_position = world_position.xy;
		side_weight = smoothstep(0.40, 0.58, slope);
	}
	vec2 flat_grass_uv = flat_position / grass_rock_metres;
	vec2 flat_soil_uv = flat_position / soil_gravel_metres;
	vec3 grass_rock = texture(grass_rock_map, flat_grass_uv).rgb;
	vec3 soil_gravel = texture(soil_gravel_map, flat_soil_uv).rgb;
	float macro = texture(grass_rock_map, flat_position.yx / (grass_rock_metres * 7.1)).g;
	vec2 grass_uv = flat_grass_uv;
	vec2 soil_uv = flat_soil_uv;
	if (side_weight > 0.001) {
		vec2 side_grass_uv = side_position / grass_rock_metres;
		vec2 side_soil_uv = side_position / soil_gravel_metres;
		grass_rock = mix(grass_rock, texture(grass_rock_map, side_grass_uv).rgb, side_weight);
		soil_gravel = mix(soil_gravel, texture(soil_gravel_map, side_soil_uv).rgb, side_weight);
		macro = mix(macro, texture(grass_rock_map, side_position.yx / (grass_rock_metres * 7.1)).g,
			side_weight);
		grass_uv = mix(flat_grass_uv, side_grass_uv, side_weight);
		soil_uv = mix(flat_soil_uv, side_soil_uv, side_weight);
	}
	float high_rock = smoothstep(0.29, 0.39, COLOR.b);
	float exposed_slope = smoothstep(0.17, 0.72, slope);
	float soil_weight = clamp(max(high_rock * 0.58, exposed_slope * 0.72) + (macro - 0.5) * 0.08,
		0.0, 0.90);
	vec3 terrain_tint = mix(vec3(1.16, 1.12, 1.02), COLOR.rgb * 2.0, 0.12);
	ALBEDO = mix(grass_rock, soil_gravel, soil_weight) * terrain_tint * landscape_tint * (0.92 + macro * 0.16);

	if (use_surface_detail_maps) {
		vec3 detail_normal = texture(grass_rock_normal, grass_uv).rgb * 2.0 - 1.0;
		vec3 world_bump = vec3(detail_normal.r, 0.0, -detail_normal.g);
		if (slope > 0.48) {
			if (abs(terrain_axis.x) > abs(terrain_axis.z))
				world_bump = vec3(0.0, detail_normal.g, detail_normal.r);
			else
				world_bump = vec3(detail_normal.r, detail_normal.g, 0.0);
		}
		NORMAL = normalize(NORMAL + mat3(VIEW_MATRIX) * world_bump * normal_strength);

		vec3 arm = texture(grass_rock_arm, grass_uv).rgb;
		ROUGHNESS = clamp(arm.g, 0.68, 1.0);
		AO = mix(1.0, arm.r, 0.28);
	} else {
		ROUGHNESS = 0.92;
		AO = 1.0;
	}
}
