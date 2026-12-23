shader_type canvas_item;

// What the paper screens lie on: the inside of the mountain, out of focus — two ridges of
// rock against the glow of the lake, embers going up.

uniform vec4 night : source_color = vec4(0.075, 0.045, 0.085, 1.0);
uniform vec4 far_rock : source_color = vec4(0.17, 0.085, 0.13, 1.0);
uniform vec4 near_rock : source_color = vec4(0.1, 0.055, 0.09, 1.0);
uniform vec4 glow : source_color = vec4(0.72, 0.2, 0.08, 1.0);

float hash1(vec2 p) {
	return fract(sin(dot(p, vec2(41.7, 289.1))) * 43758.5453);
}

float value(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash1(i), hash1(i + vec2(1, 0)), f.x), mix(hash1(i + vec2(0, 1)), hash1(i + vec2(1, 1)), f.x), f.y);
}

float ridge(float x, float seed) {
	return abs(fract(x * 1.3 + seed) - 0.5) * 0.24 + abs(fract(x * 3.7 + seed * 2.0) - 0.5) * 0.12 + abs(fract(x * 9.1 + seed) - 0.5) * 0.035;
}

void fragment() {
	vec2 p = vec2(UV.x * 1.78, UV.y);
	float breathe = 0.92 + 0.08 * sin(TIME * 0.7);
	vec3 colour = mix(night.rgb, glow.rgb * breathe, smoothstep(0.42, 1.15, UV.y) * 0.75);

	float back = 0.62 + ridge(p.x, 0.3) - 0.1;
	float front = 0.8 + ridge(p.x * 0.8, 0.77) - 0.08;
	colour = mix(colour, far_rock.rgb, step(back, UV.y));
	colour = mix(colour, glow.rgb * 0.55, step(back, UV.y) * step(UV.y, back + 0.004));
	colour = mix(colour, near_rock.rgb, step(front, UV.y));
	// Roof of the cave, hanging down.
	float roof = 0.16 - ridge(p.x * 1.4, 0.15) * 0.55;
	colour = mix(colour, near_rock.rgb, step(UV.y, roof));

	for (int layer = 0; layer < 3; layer++) {
		float size = 16.0 + 9.0 * float(layer);
		vec2 q = p * size + vec2(sin(TIME * 0.3 + p.y * 5.0) * 0.4, TIME * (0.5 + 0.25 * float(layer)));
		vec2 cell = floor(q);
		vec2 seat = vec2(hash1(cell), hash1(cell + 7.0)) * 0.7 + 0.15;
		float there = step(0.93, hash1(cell + 3.0));
		float ember = there * step(length(fract(q) - seat), 0.035 + 0.05 * hash1(cell + 5.0));
		colour = mix(colour, vec3(1.0, 0.52, 0.16), ember * smoothstep(0.05, 0.9, UV.y) * 0.9);
	}

	COLOR = vec4(colour, 1.0);
}
