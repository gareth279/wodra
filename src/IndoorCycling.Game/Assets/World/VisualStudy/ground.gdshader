shader_type spatial;
render_mode cull_disabled;
uniform sampler2D base_map : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_map : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D arm_map : filter_linear_mipmap, repeat_enable;
uniform vec4 tint : source_color = vec4(1.0);
uniform float metres = 3.2;
uniform float detail_strength = 0.7;
uniform float normal_strength = 0.35;
varying vec3 world;
void vertex() {
    world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}
void fragment() {
    vec2 uv = world.xz / metres;
    vec3 sample_color = texture(base_map, uv).rgb;
    float macro = texture(base_map, world.zx / (metres * 6.3)).g;
    ALBEDO = tint.rgb * mix(vec3(0.32), sample_color, detail_strength) * (0.87 + macro * 0.45);
    vec3 arm = texture(arm_map, uv).rgb;
    ROUGHNESS = clamp(arm.g, 0.56, 1.0);
    AO = mix(1.0, arm.r, 0.45);
    // Original ribbons have no tangent UVs. Perturb their existing view-space normal
    // in the same horizontal world axes used to sample the tile.
    vec2 bump = texture(normal_map, uv).rg * 2.0 - 1.0;
    NORMAL = normalize(NORMAL + mat3(VIEW_MATRIX) * vec3(bump.x,0.0,-bump.y) * normal_strength);
}
