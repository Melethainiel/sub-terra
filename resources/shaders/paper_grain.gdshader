shader_type canvas_item;

// The parchment every card of the game is cut from. It only ever darkens what the node
// itself has drawn, so it never bleeds past a card's edge: broad stains, a few long fibres,
// and a fine tooth. In screen space, so neighbouring cards look cut from one sheet.

uniform float grain_strength : hint_range(0.0, 1.0) = 0.05;
uniform float stain_strength : hint_range(0.0, 1.0) = 0.12;

float hash1(vec2 p) {
	return fract(sin(dot(p, vec2(41.7, 289.1))) * 43758.5453);
}

float value(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash1(i), hash1(i + vec2(1, 0)), f.x), mix(hash1(i + vec2(0, 1)), hash1(i + vec2(1, 1)), f.x), f.y);
}

void fragment() {
	vec2 at = FRAGCOORD.xy;
	float stain = value(at / 74.0) * 0.6 + value(at / 23.0) * 0.4;
	float fibre = smoothstep(0.8, 0.95, value(vec2(at.x / 34.0 + at.y / 9.0, at.y / 1.7)));
	vec3 tint = mix(vec3(1.0), vec3(0.8, 0.66, 0.5), stain_strength * smoothstep(0.35, 0.85, stain) * 2.0);
	COLOR.rgb *= tint * (1.0 - grain_strength * hash1(floor(at))) * (1.0 - 0.06 * fibre);
}
