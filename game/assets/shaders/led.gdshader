// LED wall: dot-matrix equalizer plus a ring pulse on every beat. Ported from the web scene.
shader_type spatial;
render_mode unshaded, fog_disabled;

uniform float song_time;
uniform float beat;     // 0..1 within the beat, 0 on the beat
uniform float energy;
uniform vec2 grid = vec2(150.0, 56.0);
uniform float seed;
uniform bool detail = true; // off: no beat rings or sparkles (the LED wall setting)

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7)) + seed) * 43758.5453);
}

void fragment() {
	vec2 uv = vec2(UV.x, 1.0 - UV.y);
	vec2 g = uv * grid;
	vec2 cell = floor(g);
	vec2 f = fract(g) - 0.5;
	float dot_mask = 1.0 - smoothstep(0.28, 0.42, length(f));
	vec2 c = (cell + 0.5) / grid;

	// Equalizer columns.
	float column = floor(c.x * 28.0);
	float h = 0.25 + 0.55 * abs(sin(song_time * (1.3 + hash(vec2(column, 1.0)) * 2.4) + column));
	h += energy * 0.25;
	float eq = step(c.y, h) * step(0.06, fract(c.x * 28.0));

	// A ring pulse from the center on every beat.
	float d = distance(c * vec2(2.4, 1.0), vec2(1.2, 0.5));
	float ring = 1.0 - smoothstep(0.0, 0.05, abs(d - (1.0 - beat) * 0.15 - beat * 1.4));
	ring *= (1.0 - beat) * float(detail);

	vec3 magenta = vec3(1.0, 0.18, 0.53);
	vec3 amber = vec3(1.0, 0.7, 0.18);
	vec3 violet = vec3(0.45, 0.25, 1.0);
	vec3 grad = mix(violet, magenta, c.y);
	grad = mix(grad, amber, step(0.85, c.y) * 0.8);

	vec3 lit = grad * eq * 0.28 + amber * ring * 1.1;
	lit += detail && hash(cell + floor(song_time * 6.0)) > 0.985 ? vec3(0.6) : vec3(0.0);
	vec3 base = vec3(0.02, 0.015, 0.03);
	ALBEDO = (base + lit) * dot_mask;
}
