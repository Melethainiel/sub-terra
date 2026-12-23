// A flame drawn by hand: a leaf shape licking upwards, in three flat tones with no line
// round it. On a quad that always faces the eye but never leans back.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;

uniform vec4 core : source_color = vec4(1.0, 0.93, 0.62, 1.0);
uniform vec4 body : source_color = vec4(1.0, 0.62, 0.16, 1.0);
uniform vec4 tip : source_color = vec4(0.95, 0.25, 0.06, 1.0);
uniform float energy = 1.7;

instance uniform float phase = 0.0;

float value(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	vec4 h = fract(sin(vec4(dot(i, vec2(127.1, 311.7)), dot(i + vec2(1, 0), vec2(127.1, 311.7)), dot(i + vec2(0, 1), vec2(127.1, 311.7)), dot(i + vec2(1, 1), vec2(127.1, 311.7)))) * 43758.5453);
	return mix(mix(h.x, h.y, f.x), mix(h.z, h.w, f.x), f.y);
}

void vertex() {
	// Turned to the eye about the vertical, and tipped halfway when seen from above.
	vec3 at = MODEL_MATRIX[3].xyz;
	vec3 to_eye = normalize(CAMERA_POSITION_WORLD - at);
	vec3 right = normalize(cross(vec3(0.0, 1.0, 0.0), to_eye) + vec3(1e-5, 0.0, 0.0));
	vec3 upright = normalize(mix(vec3(0.0, 1.0, 0.0), cross(to_eye, right), 0.75));
	float size = length(MODEL_MATRIX[0].xyz);
	vec3 world = at + (right * VERTEX.x + upright * VERTEX.y) * size;
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0);
}

float leaf(vec2 p, float s) {
	// p.y runs 0 at the wick to 1 at the tip.
	float half_width = 0.5 * s * sqrt(max(p.y + 0.03, 0.0)) * pow(max(1.0 - p.y / s, 0.0), 0.8) * 1.25;
	return half_width - abs(p.x);
}

void fragment() {
	vec2 p = vec2(UV.x - 0.5, 1.0 - UV.y);
	float t = TIME * 2.6 + phase * 17.0;
	p.x += (value(vec2(p.y * 3.2 - t, phase * 9.0)) - 0.5) * 0.42 * p.y;
	p.x += (value(vec2(p.y * 8.0 - t * 1.9, 3.0 + phase)) - 0.5) * 0.14 * p.y;
	float tall = 0.86 + 0.14 * value(vec2(t * 0.8, 5.0 + phase));

	float outer = leaf(p, tall);
	float mid = leaf(p - vec2(0.0, 0.02), tall * 0.72);
	float inner = leaf(p - vec2(0.0, 0.03), tall * 0.42);

	vec3 colour = tip.rgb;
	colour = mix(colour, body.rgb, step(0.0, mid));
	colour = mix(colour, core.rgb, step(0.0, inner));
	ALBEDO = colour * energy;
	ALPHA = smoothstep(-0.004, 0.012, outer);
}
