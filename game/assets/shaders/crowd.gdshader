// The crowd (MultiMesh, one draw for everyone): faceted low-poly people, cel-shaded under concert
// light. A dark room, a hot amber backlight from the stage, pink and cyan side rims, haze. Same as
// the web stage's crowd shader (web/components/stage/crowd-shaders.ts).
shader_type spatial;
render_mode unshaded, fog_disabled, cull_back;

#include "res://assets/shaders/crowd_rig.gdshaderinc"
#include "res://assets/shaders/crowd_light.gdshaderinc"

uniform vec3 fog_color;
uniform float fog_density;
uniform float back_boost; // the LED wall's beat pulse, on the backlight
uniform bool fog_on = true;

varying vec3 v_albedo;
varying vec3 v_glow;
varying vec3 v_world;

void vertex() {
	vec3 o = MODEL_MATRIX[3].xyz;
	float sx = length(MODEL_MATRIX[0].xyz);
	vec3 n = NORMAL;
	vec3 albedo;
	vec3 glow;
	crowd_rig(VERTEX, n, COLOR, UV, INSTANCE_CUSTOM, o, sx, albedo, glow);
	v_albedo = albedo;
	v_glow = glow;
	NORMAL = n;
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec3 n = flat_normal(VERTEX, INV_VIEW_MATRIX);
	vec3 light = concert_light(n, back_boost);

	vec3 col = v_albedo * light + v_glow;
	if (fog_on) {
		float d = distance(CAMERA_POSITION_WORLD, v_world);
		float f = 1.0 - exp(-fog_density * fog_density * d * d);
		col = mix(col, fog_color, f * (1.0 - 0.5 * step(0.01, v_glow.b)));
	}
	ALBEDO = col;
}
