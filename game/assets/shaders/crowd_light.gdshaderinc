// Concert light for the crowd and the band (unshaded spatial shaders that light themselves).
// Same as web/components/stage/crowd-glsl.ts (generated from this file): keep them matching.

// Cel steps: three hard bands. Darker than a plain toon ramp, so backs go to silhouette and the
// edges facing the lights carry the colour.
float cel_band(float d) {
	float t = d * 0.5 + 0.5;
	return t < 0.3333 ? 0.04 : t < 0.6667 ? 0.24 : 1.0;
}

// Flat shading: one normal per face (world space), from the screen-space slope of the position.
vec3 flat_normal(vec3 vertex, mat4 inv_view) {
	vec3 nv = normalize(cross(dFdx(vertex), dFdy(vertex)));
	if (dot(nv, vertex) > 0.0) {
		nv = -nv;
	}
	return normalize((inv_view * vec4(nv, 0.0)).xyz);
}

// A dark room, a hot amber backlight from the stage, pink and cyan side rims, a faint front fill
// (direction toward each light; colour x intensity / pi, as in a Lambert toon ramp).
vec3 concert_light(vec3 n, float back_boost) {
	vec3 light = vec3(0.0039, 0.0023, 0.0128);
	light += vec3(1.0, 0.448, 0.027) * 1.91 * (1.0 + back_boost) * cel_band(dot(n, normalize(vec3(0.4, 3.5, -7.0))));
	light += vec3(1.0, 0.047, 0.212) * 1.02 * cel_band(dot(n, normalize(vec3(-6.0, 2.2, -3.0))));
	light += vec3(0.042, 0.637, 1.0) * 0.76 * cel_band(dot(n, normalize(vec3(6.0, 2.4, -3.0))));
	light += vec3(0.102, 0.072, 1.0) * 0.08 * cel_band(dot(n, normalize(vec3(0.0, 3.0, 7.0))));
	return light;
}
