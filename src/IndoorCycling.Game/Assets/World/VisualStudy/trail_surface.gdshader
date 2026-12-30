shader_type spatial;
render_mode blend_mix, cull_disabled;

uniform vec4 surface_color : source_color = vec4(0.36, 0.29, 0.20, 1.0);
uniform sampler2D base_map : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float texture_scale = 4.0;
uniform float edge_feather : hint_range(0.04, 0.60) = 0.42;

varying float across_surface;
varying vec3 world_position;

void vertex() {
	across_surface = UV.x;
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float edge_distance = min(across_surface, 1.0 - across_surface);
	float coverage = smoothstep(0.0, edge_feather, edge_distance);
	vec3 sample_colour = texture(base_map, world_position.xz / texture_scale).rgb;
	// The dryland source tile contains green moss between its stones. Preserve
	// its small-scale value variation, while letting the route profile provide
	// a neutral warm gravel colour instead of tinting the whole rail trail green.
	float grain = dot(sample_colour, vec3(0.299, 0.587, 0.114));
	// The source texture is dark moss and stone. A high fixed floor erased its
	// value range under WODRA's ambient fill and made the translucent ribbon a
	// pale beam. Keep the grayscale texture detail with a lower, narrower range.
	float value = 0.38 + clamp(grain, 0.0, 1.0) * 0.22;
	ALBEDO = surface_color.rgb * value;
	ROUGHNESS = 0.96;
	ALPHA = coverage * surface_color.a;
}
