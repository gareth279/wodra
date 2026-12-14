shader_type spatial;
render_mode cull_disabled;
uniform sampler2D grain : filter_linear_mipmap, repeat_enable;
uniform vec4 base_color : source_color = vec4(.7,.65,.55,1);
uniform bool timber = false;
varying vec3 world;
void vertex() { world = (MODEL_MATRIX * vec4(VERTEX,1.0)).xyz; }
void fragment() {
    vec2 uv = timber ? vec2((world.x+world.z)*4.0,world.y*.23) : world.xz*.8;
    float fleck = texture(grain,uv).r;
    ALBEDO = base_color.rgb * mix(timber ? .62 : .56,1.02,smoothstep(.24,.62,fleck));
    ROUGHNESS = timber ? .89 : .78;
}
