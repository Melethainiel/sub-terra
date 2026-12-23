// The temple's stone: the walls, the floors, the cliff the tiles are broken from. The same
// paint and the same three steps of light as the miniatures (styles/painted_mini), but laid
// on by where the stone is — a colour of its own for every plate, the cut tops kept dark so
// the galleries read from above, the fire below showing through the lowest cracks.
//
// Baked by tools/blender/cave.py in the vertex colours: how open a point is (R), ridge or
// crease (G), which plate it belongs to (B).
shader_type spatial;
render_mode cull_disabled;

uniform vec4 dark : source_color = vec4(0.23, 0.2, 0.3, 1.0);
uniform vec4 light_ : source_color = vec4(0.5, 0.45, 0.55, 1.0);
uniform vec4 top : source_color = vec4(0.2, 0.17, 0.26, 1.0);
uniform vec4 heat : source_color = vec4(1.0, 0.33, 0.06, 1.0);
/** Height above which a face looking up is a cut through the mountain. */
uniform float top_from = 100.0;
uniform float heat_strength = 0.0;
/** Where the heat starts (0) and is at its fullest (1), in height. */
uniform vec2 heat_between = vec2(0.25, -0.05);
uniform float speckle : hint_range(0.0, 1.0) = 0.5;

/** The walls the Sapeur has brought down: north, east, south, west. */
instance uniform vec4 breached = vec4(0.0);

global uniform vec4 fill_light;

varying vec3 world_position;
varying vec3 world_normal;
varying vec3 tile_position;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize(MODEL_NORMAL_MATRIX * NORMAL);
	tile_position = world_position - vec3(MODEL_MATRIX[3].x, 0.0, MODEL_MATRIX[3].z);
}

float hash(vec3 p) {
	p = fract(p * 0.3183099 + vec3(0.71, 0.113, 0.419));
	p *= 17.0;
	return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float value(vec3 p) {
	vec3 i = floor(p);
	vec3 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y),
		f.z);
}

// How far inside a hole knocked through a wall this is; above zero, there is no rock left.
float knocked_through() {
	vec4 toward = vec4(-tile_position.z, tile_position.x, tile_position.z, -tile_position.x);
	vec4 across = abs(vec4(tile_position.x, tile_position.z, tile_position.x, tile_position.z));
	// Broken along the plates of the rock, not cut with a knife.
	float ragged = (value(world_position * 3.1) - 0.5) * 0.34 + (value(world_position * 9.0) - 0.5) * 0.1;
	vec4 hole = min(vec4(0.62 + ragged) - across, toward - 0.6);
	hole = min(hole, vec4(1.95 + ragged) - world_position.y);
	hole = mix(vec4(-1.0), hole, breached);
	return max(max(hole.x, hole.y), max(hole.z, hole.w));
}

void fragment() {
	float hole = world_position.y > 0.02 ? knocked_through() : -1.0;
	if (hole > 0.0) {
		discard;
	}

	float open = smoothstep(0.1, 0.8, COLOR.r);
	float crease = smoothstep(0.47, 0.3, COLOR.g);
	float ridge = smoothstep(0.58, 0.8, COLOR.g);
	float plate = 1.0 - COLOR.b;
	float up = world_normal.y * 0.5 + 0.5;

	// Broad brush strokes, then the odd fleck: enough to be stone, too little to be noise.
	float stroke = value(world_position * vec3(2.6, 3.4, 2.6)) * 0.65 + value(world_position * 7.0) * 0.35;
	float fleck = smoothstep(0.74, 0.8, value(world_position * 19.0)) * speckle;

	vec3 base = mix(dark.rgb, light_.rgb, clamp(plate * 0.75 + (stroke - 0.5) * 0.55 + 0.12, 0.0, 1.0));
	float cut = smoothstep(top_from - 0.05, top_from + 0.02, world_position.y) * smoothstep(0.6, 0.85, world_normal.y);
	base = mix(base, top.rgb * (0.82 + 0.36 * plate), cut);

	vec3 deep = base * base * vec3(0.5, 0.4, 0.6) + base * vec3(0.12, 0.09, 0.16);
	vec3 paint = mix(deep, base, mix(0.25, 1.0, open) * mix(0.6, 1.0, up));
	paint = mix(paint, base * 0.62, fleck * 0.5 * (1.0 - cut));
	paint = mix(paint, deep * 0.5, crease * 0.9);
	paint = mix(paint, base * 1.3 + vec3(0.07, 0.06, 0.05), ridge * 0.6);

	float low = smoothstep(heat_between.x, heat_between.y, world_position.y);
	float ember = low * crease * smoothstep(0.42, 0.6, value(world_position * 1.3 + 4.0)) * (0.75 + 0.25 * sin(TIME * 1.1 + world_position.x * 2.0 + world_position.z));

	// The lip of a breach is fresh stone; past it one looks into the thick of the mountain.
	paint = mix(paint, light_.rgb * 1.25, smoothstep(-0.07, -0.05, hole));
	if (!FRONT_FACING) {
		paint = dark.rgb * (0.55 + 0.35 * stroke);
		ember = 0.0;
	}

	ALBEDO = paint;
	EMISSION = paint * fill_light.rgb * mix(0.4, 1.0, open) * mix(0.55, 1.15, up) + heat.rgb * ember * heat_strength;
	ROUGHNESS = 0.92;
	SPECULAR = 0.15;
}

void light() {
	float ndl = dot(NORMAL, LIGHT);
	float lit = 0.4 * smoothstep(-0.08, 0.08, ndl) + 0.6 * smoothstep(0.3, 0.5, ndl);
	DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION / PI * lit;
}
