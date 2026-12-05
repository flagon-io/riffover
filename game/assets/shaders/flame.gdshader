// Hit flame above a fret, additive. QuadMesh with its bottom edge at the origin.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, fog_disabled, shadows_disabled;

uniform vec3 color : source_color = vec3(1.0);
uniform float flash;
uniform float flame_time;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

void fragment() {
	float y = 1.0 - UV.y;
	float n = noise(vec2(UV.x * 5.0, y * 4.0 - flame_time * 6.0));
	float width = 0.42 - y * 0.3 + (n - 0.5) * 0.2;
	float body = 1.0 - smoothstep(width * 0.4, width, abs(UV.x - 0.5));
	// max(): pow of a negative base is NaN, and glow smears NaN pixels into a white blob.
	float fade = pow(max(1.0 - y, 0.0), 1.4) * smoothstep(0.0, 0.05, y);
	float a = body * fade * flash * (0.6 + n * 0.7);
	// Even out the lanes: yellow and green read far brighter than red at the same value, and
	// the yellow flame sits right over the middle of the highway.
	float luma = dot(color, vec3(0.2126, 0.7152, 0.0722));
	float balance = clamp(0.5 / max(luma, 0.01), 0.55, 1.15);
	vec3 col = mix(color, vec3(1.0), body * (1.0 - y) * 0.3);
	ALBEDO = col * a * a * 1.7 * balance; // a²: matches three.js AdditiveBlending
}
