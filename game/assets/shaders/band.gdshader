// The band and their gear (two MultiMeshes, one draw each): crowd figures with instruments, lit by
// the same concert light as the crowd, plus a white top light that hits on big moments. Same as
// the web stage's band shader (web/components/stage/crowd-shaders.ts).
shader_type spatial;
render_mode unshaded, fog_disabled, cull_back;

#include "res://assets/shaders/band_rig.gdshaderinc"
#include "res://assets/shaders/crowd_light.gdshaderinc"

uniform vec3 fog_color;
uniform float fog_density;
uniform float back_boost;
uniform float spot;      // the spotlight hit, 0..
uniform bool fog_on = true;

varying vec3 v_albedo;
varying vec3 v_world;

void vertex() {
	vec3 n = NORMAL;
	vec3 albedo;
	band_rig(VERTEX, n, COLOR, UV, INSTANCE_CUSTOM, albedo);
	v_albedo = albedo;
	NORMAL = n;
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec3 n = flat_normal(VERTEX, INV_VIEW_MATRIX);
	vec3 light = concert_light(n, back_boost);
	// A dim warm top light keeps the players readable; the spot hit floods it white.
	light += vec3(1.0, 0.85, 0.7) * (0.25 + spot) * cel_band(dot(n, normalize(vec3(0.0, 4.0, 1.5))));
	vec3 col = v_albedo * light;
	if (fog_on) {
		float d = distance(CAMERA_POSITION_WORLD, v_world);
		col = mix(col, fog_color, 1.0 - exp(-fog_density * fog_density * d * d));
	}
	ALBEDO = col;
}
