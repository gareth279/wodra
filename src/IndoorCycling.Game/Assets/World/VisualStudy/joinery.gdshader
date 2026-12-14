shader_type spatial;
render_mode cull_disabled;
uniform int part = 0;
varying vec3 world;
varying vec3 face;
void vertex() {
    world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    face = MODEL_NORMAL_MATRIX * NORMAL;
}
// Integral-width filtering keeps the courses quiet at riding distance.
float groove(float u) {
    float width = max(fwidth(u), 0.001);
    return (1.0-smoothstep(0.015, 0.10 + width, abs(fract(u+0.5)-0.5))) *
        (1.0-smoothstep(0.16, 0.7, width));
}
void fragment() {
    float along = dot(world.xz, normalize(vec2(face.z,-face.x) + vec2(0.001)));
    if (part == 0) {
        ALBEDO = mix(COLOR.rgb, vec3(.52,.50,.43), .20) * (.63 - .17*groove(world.y/.16));
        ROUGHNESS = .84;
    } else if (part == 1) {
        ALBEDO = COLOR.rgb * (.53 - .15*groove(along/.12));
        ROUGHNESS = .64;
    } else if (part == 2) {
        float reflection = smoothstep(-.35,.82,reflect(-VIEW,NORMAL).y);
        ALBEDO = mix(vec3(.055,.083,.082),vec3(.23,.32,.37),reflection);
        ROUGHNESS = .26;
    } else {
        ALBEDO = vec3(.22,.15,.094) * (1.0-.25*groove(along/.12));
        ROUGHNESS = .76;
    }
}
