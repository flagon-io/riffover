// The crowd (MultiMesh, one draw for everyone): faceted low-poly people, cel-shaded under concert
// light. A dark room, a hot amber backlight from the stage, pink and cyan side rims, haze. Same as
// the web stage's crowd shader (web/components/stage/shaders.ts).
shader_type spatial;
render_mode unshaded, fog_disabled, cull_back;

#include "res://assets/shaders/crowd_rig.gdshaderinc"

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

// Cel steps: three hard bands. Darker than a plain toon ramp, so backs go to silhouette and the
// edges facing the lights carry the colour.
float band(float d) {
	float t = d * 0.5 + 0.5;
	return t < 0.3333 ? 0.04 : t < 0.6667 ? 0.24 : 1.0;
}

void fragment() {
	// Flat shading: one normal per face, from the screen-space slope of the position.
	vec3 nv = normalize(cross(dFdx(VERTEX), dFdy(VERTEX)));
	if (dot(nv, VERTEX) > 0.0) {
		nv = -nv;
	}
	vec3 n = normalize((INV_VIEW_MATRIX * vec4(nv, 0.0)).xyz);

	// Lights (direction toward each light; colour x intensity / pi, as in a Lambert toon ramp).
	vec3 light = vec3(0.0039, 0.0023, 0.0128);
	light += vec3(1.0, 0.448, 0.027) * 1.91 * (1.0 + back_boost) * band(dot(n, normalize(vec3(0.4, 3.5, -7.0))));
	light += vec3(1.0, 0.047, 0.212) * 1.02 * band(dot(n, normalize(vec3(-6.0, 2.2, -3.0))));
	light += vec3(0.042, 0.637, 1.0) * 0.76 * band(dot(n, normalize(vec3(6.0, 2.4, -3.0))));
	light += vec3(0.102, 0.072, 1.0) * 0.08 * band(dot(n, normalize(vec3(0.0, 3.0, 7.0))));

	vec3 col = v_albedo * light + v_glow;
	if (fog_on) {
		float d = distance(CAMERA_POSITION_WORLD, v_world);
		float f = 1.0 - exp(-fog_density * fog_density * d * d);
		col = mix(col, fog_color, f * (1.0 - 0.5 * step(0.01, v_glow.b)));
	}
	ALBEDO = col;
}
