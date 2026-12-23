// What stands in a passage nobody has walked yet: the dark, breathing. Seen from inside.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;

uniform vec4 night : source_color = vec4(0.03, 0.017, 0.035, 1.0);
uniform vec4 breath : source_color = vec4(0.2, 0.12, 0.2, 1.0);

varying vec3 at;

void vertex() {
	at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

float value(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	vec4 h = fract(sin(vec4(dot(i, vec2(127.1, 311.7)), dot(i + vec2(1, 0), vec2(127.1, 311.7)), dot(i + vec2(0, 1), vec2(127.1, 311.7)), dot(i + vec2(1, 1), vec2(127.1, 311.7)))) * 43758.5453);
	return mix(mix(h.x, h.y, f.x), mix(h.z, h.w, f.x), f.y);
}

void fragment() {
	vec2 p = vec2(at.x + at.z, at.y);
	float mist = value(p * vec2(1.6, 2.4) + vec2(TIME * 0.12, -TIME * 0.05)) * 0.6 + value(p * vec2(3.7, 5.2) - vec2(TIME * 0.2, 0.0)) * 0.4;
	float low = 1.0 - smoothstep(0.0, 1.5, at.y);
	// Lying low, thinning out before the eye.
	float veil = 0.5 * smoothstep(0.28, 0.7, mist * 0.6 + low * 0.45) + 0.5 * smoothstep(0.5, 0.85, mist * 0.6 + low * 0.45);
	ALBEDO = mix(night.rgb, breath.rgb, veil * 0.8);
}
