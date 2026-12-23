shader_type canvas_item;

// The eruption's track: lava creeping along a groove in the paper, in flat tones, its front
// lapping forward.

uniform float progress : hint_range(0.0, 1.0) = 0.0;
uniform vec4 groove : source_color = vec4(0.24, 0.15, 0.14, 1.0);
uniform vec4 cool : source_color = vec4(0.78, 0.2, 0.1, 1.0);
uniform vec4 hot : source_color = vec4(0.96, 0.45, 0.13, 1.0);
uniform vec4 bright : source_color = vec4(1.0, 0.81, 0.36, 1.0);
uniform float aspect = 18.0;

void fragment() {
	vec2 p = vec2(UV.x * aspect, UV.y);
	float front = progress * aspect + (progress > 0.0 && progress < 1.0 ? 0.14 * sin(p.y * 6.0 + TIME * 2.0) + 0.07 * sin(p.y * 13.0 - TIME * 3.1) : 0.0);
	float swell = sin(p.x * 1.7 - TIME * 0.9) * 0.12 + sin(p.x * 3.9 + TIME * 1.3) * 0.06;
	vec3 lava = mix(cool.rgb, hot.rgb, step(p.y, 0.68 + swell));
	lava = mix(lava, bright.rgb, step(p.y, 0.3 + swell) * step(0.12, p.y));
	lava = mix(lava, bright.rgb, step(front - 0.16, p.x));
	vec3 track = groove.rgb * (1.0 + 0.25 * step(0.8, p.y));
	// One notch for each quarter of the way.
	track *= 1.0 - 0.35 * step(abs(fract(UV.x * 4.0 + 0.5) - 0.5) * aspect / 4.0, 0.05);
	COLOR = vec4(mix(track, lava, step(p.x, front)), 1.0);
}
