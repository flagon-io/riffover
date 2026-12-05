// Unlit vertex/instance color, allowed to go above 1.0 so it blooms (gems, bulbs, frets).
shader_type spatial;
render_mode unshaded, fog_disabled;

uniform vec3 tint = vec3(1.0); // linear, may exceed 1.0
uniform float strength = 1.0;
uniform bool use_instance_color = true;

void fragment() {
	vec3 c = use_instance_color ? COLOR.rgb : tint;
	ALBEDO = c * strength;
}
