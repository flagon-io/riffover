// The gems' and frets' surface (gem.gdshader), shared with the website: web/scripts/crowd-glsl.mjs
// copies it into the website's playfield shader, which lights it the way Godot does.
// c: the linear color, which may be pushed above 1 to glow (HOPO caps, tap bases).
void gem_surface(vec3 c, float emission, float rim, float gloss, vec3 normal, vec3 view,
		out vec3 albedo, out float specular, out vec3 emit) {
	// Light the clamped base color; the part above 1 only glows.
	vec3 base = min(c, vec3(1.0));
	albedo = base * 0.75;
	specular = 0.65 * max(gloss, 0.3);
	float fres = pow(clamp(1.0 - dot(normal, view), 0.0, 1.0), 3.0);
	emit = c * emission + base * rim * fres;
}
