// The ink over the whole picture: a pen line wherever the scene breaks — one thing in
// front of another, or a surface turning sharply. It is what makes the temple, its props
// and the figures one drawing. Drawn by a quad laid over the camera (scripts/Presentation/
// Atmosphere.cs) from the depth and the normals the renderer has already worked out.
shader_type spatial;
render_mode unshaded, fog_disabled, depth_test_disabled, depth_draw_never, cull_disabled, shadows_disabled;

uniform sampler2D depth_texture : hint_depth_texture, repeat_disable, filter_nearest;
uniform sampler2D normal_texture : hint_normal_roughness_texture, repeat_disable, filter_nearest;

uniform vec4 ink : source_color = vec4(0.03, 0.018, 0.028, 1.0);
uniform float width = 1.5;
uniform float strength : hint_range(0.0, 1.0) = 0.92;
uniform float crease_strength : hint_range(0.0, 1.0) = 0.55;
uniform float far_fade = 60.0;

void vertex() {
	POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}

vec3 place(vec2 uv, mat4 inverse_projection) {
	vec4 at = inverse_projection * vec4(uv * 2.0 - 1.0, texture(depth_texture, uv).r, 1.0);
	return at.xyz / at.w;
}

vec3 facing(vec2 uv) {
	return normalize(texture(normal_texture, uv).xyz * 2.0 - 1.0);
}

void fragment() {
	vec2 pen = width * vec2(VIEWPORT_SIZE.y / 1080.0) / VIEWPORT_SIZE;
	vec3 here = place(SCREEN_UV, INV_PROJECTION_MATRIX);
	vec3 n = facing(SCREEN_UV);
	float away = -here.z;

	float step_ = 0.0;
	float turn = 0.0;

	for (int i = 0; i < 4; i++) {
		vec2 side = (i < 2 ? vec2(1.0, 0.0) : vec2(0.0, 1.0)) * (i % 2 == 0 ? 1.0 : -1.0);
		vec3 there = place(SCREEN_UV + side * pen, INV_PROJECTION_MATRIX);
		// How far the neighbour lies off this point's own plane: a floor running away from
		// the eye is not an edge, however fast its depth changes. Only what lies in front
		// draws, so the line sits on one side of the break and stays thin.
		// The normals come rounded to a few bits, hence the share of the distance let off.
		float off = max(abs(dot(n, there - here)) - 0.12 * length(there - here), 0.0);
		step_ = max(step_, off * step(there.z, here.z + 0.0005));
		turn = max(turn, 1.0 - dot(n, facing(SCREEN_UV + side * pen)));
	}

	float reach = 0.02 + away * 0.006;
	float line = smoothstep(reach, reach * 1.8, step_) * strength;
	line = max(line, smoothstep(0.28, 0.6, turn) * crease_strength);

	ALBEDO = ink.rgb;
	ALPHA = line * (1.0 - smoothstep(far_fade * 0.5, far_fade, away));
}
