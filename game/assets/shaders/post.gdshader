// Screen-space finish over the 3D stage: vignette plus a little film grain (the web scene's
// Vignette + Noise passes), and an optional dim behind menu panels. Drawn as a black overlay.
shader_type canvas_item;

uniform float vignette_offset = 0.22;
uniform float vignette_darkness = 0.85;
uniform float grain = 0.05;
uniform float dim = 0.0;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453);
}

void fragment() {
	vec2 uv = SCREEN_UV - 0.5;
	float vig = smoothstep(vignette_offset, 0.85, length(uv) * (1.0 + vignette_darkness * 0.6));
	float n = hash(floor(FRAGCOORD.xy) + fract(TIME * 13.0) * 97.0);
	float a = vig * vignette_darkness + dim + (n - 0.5) * grain;
	COLOR = vec4(0.0, 0.0, 0.0, clamp(a, 0.0, 0.97));
}
