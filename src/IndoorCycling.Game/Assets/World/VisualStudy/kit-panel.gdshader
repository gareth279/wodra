shader_type spatial;
render_mode cull_disabled;
uniform vec4 textile : source_color = vec4(.075,.31,.33,1.0);
uniform vec4 inset : source_color = vec4(.055,.15,.19,1.0);
uniform vec4 piping : source_color = vec4(.65,.74,.64,1.0);
uniform int panel = 0;
void fragment() {
    // UV2 encodes cut position on the undeformed garment. The panel moves with its skin.
    float x = abs(UV2.x-.5)*2.0;
    float y = UV2.y;
    float cut = panel == 2 ? .65 + .16*y : .43 + .20*sin(y*2.9);
    float seam = 1.0-smoothstep(.003,.010+fwidth(x),abs(x-cut));
    ALBEDO = mix(textile.rgb,inset.rgb,smoothstep(cut-.012,cut+.012,x));
    ALBEDO = mix(ALBEDO,piping.rgb,seam*.56);
    if (panel == 1) { ALBEDO = inset.rgb; }
    if (panel == 0) {
        float band = smoothstep(.80,.82,x) * (1.0-smoothstep(.86,.88,x));
        ALBEDO = mix(ALBEDO,piping.rgb,band);
    }
    ROUGHNESS = .80 + .11*smoothstep(cut-.02,cut+.02,x);
    SPECULAR = .23;
}
