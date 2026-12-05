// Volumetric light cone, additive. The mesh is an open cone with its apex at +half_len on Y.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, fog_disabled, shadows_disabled;

uniform vec3 color : source_color = vec3(1.0);
uniform float intensity = 0.8;
uniform float half_len = 7.5;

varying float along;

void vertex() {
	along = clamp((half_len - VERTEX.y) / (2.0 * half_len), 0.0, 1.0);
}

void fragment() {
	// The apex has a zero normal; normalize() of it is NaN, which glow blows up into a blob.
	float nl = length(NORMAL);
	float facing = nl > 1e-5 ? abs(dot(NORMAL / nl, VIEW)) : 0.0;
	float a = pow(max(1.0 - along, 0.0), 1.6) * pow(clamp(facing, 0.0, 1.0), 1.8);
	a *= smoothstep(0.0, 0.06, along);
	// three.js AdditiveBlending adds src.rgb * src.a, so the web cone is a² bright.
	ALBEDO = color * a * a * intensity;
}
