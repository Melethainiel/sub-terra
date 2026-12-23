// The light laid over a cell a click would act on: bracketed corners that breathe, a thin
// wash of colour between them.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled, depth_draw_never;

uniform vec4 tint : source_color = vec4(1.0);
uniform float lit : hint_range(0.0, 1.0) = 0.0;

float box(vec2 p, vec2 b, float r) {
	vec2 q = abs(p) - b + r;
	return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float beat = 0.5 + 0.5 * sin(TIME * 2.6);
	float size = mix(0.86 + 0.035 * beat, 0.93, lit);
	float d = box(p, vec2(size), 0.1);

	float corner = smoothstep(0.4, 0.44, min(abs(p.x), abs(p.y)));
	float thick = mix(0.05, 0.068, lit);
	float line = smoothstep(0.012, 0.0, abs(d + thick * 0.5) - thick * 0.5);
	float ink = smoothstep(0.012, 0.0, abs(d + thick * 0.5) - thick * 0.5 - 0.026);
	float inside = smoothstep(0.0, -0.02, d);
	float wash = inside * (mix(0.05, 0.2, lit) + 0.16 * smoothstep(-0.5, 0.0, d));

	float bracket = mix(corner, 1.0, lit);
	float a_line = line * bracket;
	float a_ink = ink * bracket * 0.8;
	ALBEDO = mix(mix(tint.rgb, vec3(0.03, 0.02, 0.03), a_ink * (1.0 - a_line) / max(a_ink, 0.001) * step(0.01, a_ink)), tint.rgb * 1.35, a_line);
	ALPHA = max(max(a_line, a_ink), wash);
}
