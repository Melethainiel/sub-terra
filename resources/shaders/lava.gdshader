// Lava, inked like the rest: rafts of black crust drifting on the fire, in three flat
// tones. Both the lake under the temple and what shows through a broken floor — they are
// the same lava, so the pattern is laid in world space.
shader_type spatial;

uniform float scale = 0.55;
/** How far apart two rafts can drift. */
uniform float widest = 0.3;
uniform float energy = 1.6;
uniform float flow = 0.05;
/** How much of it has crusted over. */
uniform float crust : hint_range(0.0, 1.0) = 0.6;
/** Metres from the middle at which it has all gone dark; 0 never does. */
uniform float dies_at = 0.0;
uniform vec4 white_hot : source_color = vec4(1.0, 0.82, 0.32, 1.0);
uniform vec4 hot : source_color = vec4(1.0, 0.36, 0.05, 1.0);
uniform vec4 cooling : source_color = vec4(0.52, 0.07, 0.03, 1.0);
uniform vec4 rock : source_color = vec4(0.13, 0.055, 0.07, 1.0);

varying vec3 world_position;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

// On whole numbers: the usual sin() one comes out differently in the two loops of rafts(),
// and a raft that disagrees with itself about where it sits floods over.
vec2 hash2(vec2 p) {
	uvec2 n = uvec2(ivec2(floor(p + 0.5))) * uvec2(1597334673u, 3812015801u);
	uint h = (n.x ^ n.y) * 1597334673u;
	h ^= h >> 16u;
	return vec2(uvec2(h, h * 3812015801u) >> 8u) / 16777215.0;
}

float value(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash2(i).x, hash2(i + vec2(1, 0)).x, f.x), mix(hash2(i + vec2(0, 1)).x, hash2(i + vec2(1, 1)).x, f.x), f.y);
}

// Distance to the nearest edge between two rafts, and which raft this is.
vec2 rafts(vec2 p) {
	vec2 cell = floor(p);
	vec2 at = fract(p);
	vec2 nearest, seat;
	float best = 8.0;

	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			vec2 g = vec2(float(x), float(y));
			vec2 o = hash2(cell + g);
			vec2 r = g + 0.5 + 0.38 * sin(TIME * flow * 6.0 + 6.2831 * o) - at;
			float d = dot(r, r);
			if (d < best) { best = d; nearest = r; seat = cell + g; }
		}
	}

	float edge = 8.0;
	for (int y = -2; y <= 2; y++) {
		for (int x = -2; x <= 2; x++) {
			vec2 g = seat - cell + vec2(float(x), float(y));
			vec2 o = hash2(cell + g);
			vec2 r = g + 0.5 + 0.38 * sin(TIME * flow * 6.0 + 6.2831 * o) - at;
			if (dot(nearest - r, nearest - r) > 0.0001) {
				edge = min(edge, dot(0.5 * (nearest + r), normalize(r - nearest)));
			}
		}
	}
	return vec2(edge, hash2(seat).y);
}

void fragment() {
	vec2 p = world_position.xz * scale;
	p += 0.35 * vec2(value(p * 1.7 + TIME * flow), value(p * 1.7 + 9.0 - TIME * flow));
	vec2 raft = rafts(p);

	float far = dies_at > 0.0 ? smoothstep(dies_at * 0.25, dies_at, length(world_position.xz)) : 0.0;
	float swell = value(p * 0.45 + TIME * flow * 0.7);
	float open = mix(widest, 0.025, clamp(crust + (swell - 0.5) * 0.7 + (raft.y - 0.5) * 0.25, 0.0, 1.0));
	float ragged = raft.x + (value(p * 9.0) - 0.5) * 0.05;

	float glow = 1.0 - smoothstep(open - 0.012, open + 0.012, ragged);
	float core = 1.0 - smoothstep(open * 0.45 - 0.012, open * 0.45 + 0.012, ragged);
	float halo = 1.0 - smoothstep(open, open + 0.14, ragged);

	vec3 shell = rock.rgb * (0.7 + 0.6 * raft.y) * (0.8 + 0.4 * value(p * 6.0));
	vec3 fire = mix(hot.rgb, white_hot.rgb, core);

	ALBEDO = shell * (1.0 - glow);
	EMISSION = (mix(shell * 0.35 + cooling.rgb * halo * 0.55, fire * energy, glow)) * (1.0 - far);
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
}
