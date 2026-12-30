shader_type spatial;
render_mode cull_disabled;

uniform sampler2D foliage_texture : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 palette_tint = vec3(0.49, 0.54, 0.38);
uniform float saturation : hint_range(0.0, 1.0) = 0.10;
uniform float cutout_threshold : hint_range(0.0, 1.0) = 0.28;

void fragment() {
	// The leaf cards are two-sided, so use the reverse face's lighting normal
	// when the rider sees them from inside a canopy on Compatibility.
	if (!FRONT_FACING) {
		NORMAL = -NORMAL;
	}
	vec4 texel = texture(foliage_texture, UV);
	float luminance = dot(texel.rgb, vec3(0.299, 0.587, 0.114));
	vec3 muted = mix(vec3(luminance), texel.rgb, saturation);
	ALBEDO = (muted * palette_tint + vec3(0.010, 0.014, 0.008)) * COLOR.rgb;
	ALPHA = texel.a * COLOR.a;
	ALPHA_SCISSOR_THRESHOLD = cutout_threshold;
	ROUGHNESS = 1.0;
	METALLIC = 0.0;
	SPECULAR = 0.0;
}
