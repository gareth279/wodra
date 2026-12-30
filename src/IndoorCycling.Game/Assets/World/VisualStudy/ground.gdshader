shader_type spatial;
render_mode cull_disabled;
uniform sampler2D base_map : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_map : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D arm_map : filter_linear_mipmap, repeat_enable;
uniform sampler2D terrain_edge_map : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec4 tint : source_color = vec4(1.0);
uniform float metres = 3.2;
uniform float terrain_edge_metres = 16.0;
uniform float detail_strength = 0.7;
uniform float normal_strength = 0.35;
uniform float edge_blend_strength = 0.0;
uniform float edge_transition_width = 0.72;
uniform vec3 terrain_edge_tint = vec3(1.0);
uniform vec3 terrain_edge_base = vec3(0.46, 0.48, 0.36);
uniform float terrain_edge_texture_mix = 0.42;
uniform int surface_profile = 0;
uniform bool use_surface_detail_maps = true;
varying vec3 world;
void vertex() {
    world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}
void fragment() {
    vec2 uv = world.xz / metres;
    vec3 sample_color = texture(base_map, uv).rgb;
    float macro = texture(base_map, world.zx / (metres * 6.3)).g;
    vec3 surface = tint.rgb * mix(vec3(0.32), sample_color, detail_strength) * (0.87 + macro * 0.45);
    ROUGHNESS = 0.92;
    AO = 1.0;

    // Trail width remains fixed in the mesh. A low amplitude world and chainage
    // signal varies only the shaded transition, so the rideable corridor is untouched.
    if (surface_profile == 1) {
        float left_track = 1.0 - smoothstep(0.012, 0.040, abs(UV.x - 0.43));
        float right_track = 1.0 - smoothstep(0.012, 0.040, abs(UV.x - 0.57));
        float wheel_wear = max(left_track, right_track);
        surface *= 1.0 - wheel_wear * 0.035;
    } else if (surface_profile == 2) {
        float edge_noise = (macro - 0.5) * 0.20
            + sin(UV.y * 0.29 + sin(UV.y * 0.073) * 1.6) * 0.045;
        float distance_from_edge = min(UV.x, 1.0 - UV.x) * 2.0;
        float edge_amount = 1.0 - smoothstep(0.045 + edge_noise, 0.30 + edge_noise, distance_from_edge);
        float worn_center = 1.0 - smoothstep(0.055, 0.21, abs(UV.x - 0.5));
        surface *= 1.0 - edge_amount * 0.035 + worn_center * 0.025;
        if (edge_blend_strength > 0.0) {
            vec3 terrain_edge = terrain_edge_base;
            if (use_surface_detail_maps)
                terrain_edge = mix(terrain_edge_base,
                    texture(terrain_edge_map, world.xz / terrain_edge_metres).rgb * terrain_edge_tint,
                    terrain_edge_texture_mix);
            float transition = (1.0 - smoothstep(0.0, edge_transition_width, distance_from_edge)) * edge_blend_strength;
            surface = mix(surface, terrain_edge, transition);
        }
    }

    ALBEDO = surface;
    if (use_surface_detail_maps) {
        vec3 arm = texture(arm_map, uv).rgb;
        ROUGHNESS = clamp(arm.g, 0.56, 1.0);
        AO = mix(1.0, arm.r, 0.45);
        vec2 bump = texture(normal_map, uv).rg * 2.0 - 1.0;
        NORMAL = normalize(NORMAL + mat3(VIEW_MATRIX) * vec3(bump.x, 0.0, -bump.y) * normal_strength);
    }
}
