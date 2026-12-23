// The ink line round a piece: the hull, pushed out along its normals and drawn from the
// inside, so only its silhouette shows. Its width is given in metres, but never falls
// under a width in pixels: seen from above, a figure is an inch tall and the line is
// what cuts it out of the rock.
shader_type spatial;
render_mode unshaded, cull_front, depth_draw_opaque, shadows_disabled;

uniform vec4 ink : source_color = vec4(0.035, 0.022, 0.03, 1.0);
uniform float thickness = 0.011;
uniform float least_pixels = 1.6;

void vertex() {
	float scale = length(MODEL_MATRIX[0].xyz);
	vec3 seen = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	// Pixels are counted on a 1080-line screen, so the line keeps its weight on any other.
	float pixel = 2.0 * abs(seen.z) / (abs(PROJECTION_MATRIX[1][1]) * 1080.0);
	VERTEX += NORMAL * clamp(pixel * least_pixels, thickness * 0.55, 0.05) / max(scale, 0.0001);
}

void fragment() {
	ALBEDO = ink.rgb;
}
