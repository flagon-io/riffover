// The crowd's ink outline: the same people drawn again a hair bigger, inside out (an inverted
// hull), in near-black. A second pass over the crowd's MultiMesh (its material overlay).
shader_type spatial;
render_mode unshaded, fog_disabled, cull_front;

#include "res://assets/shaders/crowd_rig.gdshaderinc"

uniform vec3 fog_color;
uniform float fog_density;
uniform float width = 0.012;
uniform bool fog_on = true;

varying vec3 v_world;

void vertex() {
	vec3 o = MODEL_MATRIX[3].xyz;
	float sx = length(MODEL_MATRIX[0].xyz);
	vec3 n = NORMAL;
	vec3 albedo;
	vec3 glow;
	if (crowd_rig(VERTEX, n, COLOR, UV, INSTANCE_CUSTOM, o, sx, albedo, glow)) {
		VERTEX += normalize(n) * width;
	}
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec3 col = vec3(0.0009, 0.0006, 0.0018);
	if (fog_on) {
		float d = distance(CAMERA_POSITION_WORLD, v_world);
		col = mix(col, fog_color, 1.0 - exp(-fog_density * fog_density * d * d));
	}
	ALBEDO = col;
}
