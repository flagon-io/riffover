// The club's neon sign: a guitar pick with a bolt through it, glowing over the brick behind it.
shader_type spatial;
render_mode unshaded, blend_add, fog_disabled, shadows_disabled, depth_draw_never;

uniform vec2 size = vec2(4.4, 4.4);
uniform vec3 light_a : source_color = vec3(1.0, 0.2, 0.5);
uniform vec3 light_b : source_color = vec3(0.2, 0.7, 1.0);
uniform float beat = 0.0;
uniform float energy = 0.0;

float seg(vec2 p, vec2 a, vec2 b) {
	vec2 pa = p - a, ba = b - a;
	return length(pa - ba * clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0));
}

void fragment() {
	vec2 c = vec2(UV.x, 1.0 - UV.y);
	// Neon: a guitar pick with a bolt through it.
	vec2 p = (c - 0.5) * vec2(size.x / size.y, 1.0) * 2.0;
	vec2 q = vec2(p.x * (p.y < 0.0 ? 1.0 / max(1.0 + p.y * 0.5, 0.25) : 1.0), p.y * (p.y < 0.0 ? 0.86 : 1.25));
	float pick = abs(length(q) - 0.72);
	float bolt = min(seg(p, vec2(0.16, 0.42), vec2(-0.16, 0.0)), min(seg(p, vec2(-0.16, 0.0), vec2(0.16, 0.02)), seg(p, vec2(0.16, 0.02), vec2(-0.12, -0.46))));
	float hum = 0.9 + 0.1 * energy * (1.0 - beat);
	vec3 a = light_a * (exp(-pick * 70.0) * 3.0 + exp(-pick * 9.0) * 0.28);
	vec3 b = light_b * (exp(-bolt * 70.0) * 3.0 + exp(-bolt * 9.0) * 0.28);
	vec3 col = (a + b) * hum;
	float alpha = smoothstep(1.0, 0.85, length(p));
	ALBEDO = col * alpha;
}
