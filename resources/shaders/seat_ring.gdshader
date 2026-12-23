// The ring of light on the floor round a figure's base, in its player's colour: an inked
// band with a soft glow falling off it.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

uniform vec4 tint : source_color = vec4(1.0);
uniform float energy = 1.5;

void fragment() {
	float r = length(UV - 0.5) * 2.0;
	float w = fwidth(r);
	float band = smoothstep(0.72 - w, 0.72 + w, r) - smoothstep(0.86 - w, 0.86 + w, r);
	float ink = smoothstep(0.68 - w, 0.68 + w, r) - smoothstep(0.9 - w, 0.9 + w, r);
	float glow = smoothstep(1.0, 0.86, r) * step(0.5, r) * 0.4;

	ALBEDO = mix(mix(tint.rgb * energy, vec3(0.03, 0.018, 0.028), ink - band), tint.rgb * energy, band);
	ALPHA = max(ink, glow);
}
