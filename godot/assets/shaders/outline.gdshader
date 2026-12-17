// Inverted-hull outline: the back faces pushed out along the normals, drawn flat.
shader_type spatial;
render_mode unshaded, cull_front, depth_draw_opaque, shadows_disabled;

uniform vec4 color : source_color = vec4(0.17, 0.1, 0.07, 1.0);
uniform float width = 0.012;

void vertex() {
	float scale = length(MODEL_MATRIX[0].xyz);
	VERTEX += NORMAL * width / max(scale, 0.001);
}

void fragment() {
	ALBEDO = color.rgb;
}
