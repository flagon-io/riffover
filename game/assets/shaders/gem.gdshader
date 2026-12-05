// Glossy plastic for gems and fret rings: lit (so they have form and highlights) with a little
// self-illumination and a fresnel rim, instead of flat unlit glow. Per-instance color via COLOR.
shader_type spatial;
render_mode cull_back;

uniform vec3 tint = vec3(1.0);      // linear, used when use_instance_color is off
uniform bool use_instance_color = true;
uniform float emission = 0.3;       // self-illumination, as a fraction of the color
uniform float rim = 0.55;           // fresnel edge glow
uniform float roughness_v = 0.22;
uniform float gloss = 1.0;         // clearcoat amount; frets turn it off
uniform float coat_roughness = 0.3; // soft enough that the key light never mirrors into the lens

void fragment() {
	vec3 c = use_instance_color ? COLOR.rgb : tint;
	// Instance colors may be pushed above 1 to glow (HOPO caps); light the clamped base color.
	vec3 base = min(c, vec3(1.0));
	ALBEDO = base * 0.75;
	ROUGHNESS = roughness_v;
	METALLIC = 0.0;
	SPECULAR = 0.65 * max(gloss, 0.3);
	CLEARCOAT = gloss;
	CLEARCOAT_ROUGHNESS = coat_roughness;
	float fres = pow(clamp(1.0 - dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
	EMISSION = c * emission + base * rim * fres;
}
