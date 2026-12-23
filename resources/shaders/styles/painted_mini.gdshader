// A piece painted the way a tabletop miniature is. What the painter looks for is baked
// in the model's vertex colours by the workshop (tools/blender/sculpt.py): how deep a
// point sits (R), whether it is a ridge or a crease (G), where the flush goes (B). This
// lays the paint on that — base coat, a wash in the recesses, a light line on the edges —
// then lights it in three soft steps, so it keeps the look of ink and flat colour.
shader_type spatial;

uniform vec4 albedo : source_color = vec4(1.0);
uniform vec4 emission : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform float shine : hint_range(0.0, 1.0) = 0.0;
uniform float wash : hint_range(0.0, 1.0) = 0.8;
uniform float edge_highlight : hint_range(0.0, 1.0) = 0.55;
uniform float zenithal : hint_range(0.0, 1.0) = 0.45;
uniform float rim : hint_range(0.0, 2.0) = 0.45;

// The light a drawing always has, even in the pitch dark: set once for every material of
// the game (project.godot, [shader_globals]) and never seen as a lamp.
global uniform vec4 fill_light;

varying vec3 world_normal;

void vertex() {
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	float open = smoothstep(0.12, 0.85, COLOR.r);
	float crease = smoothstep(0.47, 0.28, COLOR.g);
	float ridge = smoothstep(0.6, 0.86, COLOR.g);
	float flush = 1.0 - COLOR.b;

	vec3 base = albedo.rgb;
	// A shadow is the paint gone deeper and colder, never the paint plus black.
	vec3 deep = base * base * vec3(0.5, 0.4, 0.55) + base * vec3(0.1, 0.075, 0.13);
	vec3 light = mix(base * 1.25, vec3(1.0, 0.95, 0.84), 0.26);

	float up = world_normal.y * 0.5 + 0.5;
	vec3 paint = mix(deep, base, mix(1.0, open, wash) * mix(1.0 - zenithal, 1.0, up));
	paint = mix(paint, base * vec3(1.1, 0.52, 0.45), flush * 0.55);
	paint = mix(paint, deep * 0.55, crease * wash);
	paint = mix(paint, light, ridge * edge_highlight * mix(0.45, 1.0, up));

	ALBEDO = paint;
	EMISSION = emission.rgb + paint * fill_light.rgb * mix(0.45, 1.0, open) * mix(0.6, 1.15, up);
	ROUGHNESS = mix(0.95, 0.35, shine);
	METALLIC = shine * 0.2;
	SPECULAR = 0.3;
}

void light() {
	float ndl = dot(NORMAL, LIGHT);
	float lit = 0.42 * smoothstep(-0.04, 0.05, ndl) + 0.58 * smoothstep(0.34, 0.48, ndl);
	vec3 falling = LIGHT_COLOR * ATTENUATION / PI;
	DIFFUSE_LIGHT += falling * lit;

	// Metal as a painter fakes it: a hard-edged glint instead of a soft highlight.
	float ndh = clamp(dot(NORMAL, normalize(LIGHT + VIEW)), 0.0, 1.0);
	SPECULAR_LIGHT += falling * shine * lit * (0.9 * smoothstep(0.93, 0.95, ndh) + 0.2 * smoothstep(0.78, 0.82, ndh)) * (ALBEDO + 0.06);

	// The far side of the figure caught by whatever stands behind it.
	float turned = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	DIFFUSE_LIGHT += falling * rim * smoothstep(0.62, 0.72, turned) * smoothstep(-0.25, 0.35, ndl);
}
