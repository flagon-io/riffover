// Rim-lit crowd silhouettes (MultiMesh), after the web crowd shader.
// Per instance (INSTANCE_CUSTOM): x = beat phase / TAU, y = jump (hoppers > 0.6), z = sway amount,
// w = tint. Per vertex (COLOR): r = raised-fist punch weight, g = head nod, b = phone screen.
shader_type spatial;
render_mode unshaded, fog_disabled;

uniform vec3 rim_a : source_color = vec3(1.0, 0.18, 0.53);
uniform vec3 rim_b : source_color = vec3(0.55, 0.36, 0.96);
uniform float rim_mix;
uniform float energy;
uniform float bounce; // 1 on the beat, easing to 0
uniform float crowd_time;
uniform vec3 fog_color;
uniform float fog_density;

varying float height;
varying vec3 world;
varying float screen;
varying float tint;
varying float flicker;

void vertex() {
	vec4 c = INSTANCE_CUSTOM;
	float phase = c.x * TAU;
	height = VERTEX.y;
	screen = COLOR.b;
	tint = c.w;
	flicker = 0.85 + 0.15 * sin(crowd_time * 2.0 + phase * 3.0);

	// Fists punch up on the beat; heads nod toward the stage.
	VERTEX.y += COLOR.r * bounce * (0.07 + energy * 0.07) * (0.6 + c.y * 0.8);
	VERTEX += COLOR.g * vec3(0.0, -0.022, -0.03) * bounce;

	// Arms-up fans sway side to side (same motion as the web crowd's rotation.z).
	float sway = c.z * sin(crowd_time * 2.2 + phase) * 0.12;
	mat2 r = mat2(vec2(cos(sway), sin(sway)), vec2(-sin(sway), cos(sway)));
	VERTEX.xy = r * VERTEX.xy;
	NORMAL.xy = r * NORMAL.xy;

	// Hoppers jump on the beat; everyone else bobs.
	VERTEX.y += c.y > 0.6 ? bounce * 0.22 * (0.6 + energy) : bounce * 0.05;

	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec3 n = normalize(NORMAL);
	float rim = pow(clamp(1.0 - max(dot(n, VIEW), 0.0), 0.0, 1.0), 2.6);
	vec3 nw = normalize((INV_VIEW_MATRIX * vec4(n, 0.0)).xyz);
	float back = max(dot(nw, normalize(vec3(0.0, 0.5, -1.0))), 0.0);
	vec3 rim_col = mix(rim_a, rim_b, rim_mix);
	float dist = distance(CAMERA_POSITION_WORLD, world);
	float near_dark = smoothstep(5.0, 14.0, dist);

	// Mostly black, with a little variety in clothing so the crowd isn't one flat shape.
	vec3 col = mix(vec3(0.010, 0.009, 0.014), vec3(0.026, 0.021, 0.03), tint * tint);
	col += rim_col * rim * (0.32 + energy * 0.3) * smoothstep(0.6, 1.7, height) * (0.35 + 0.65 * near_dark);
	col += rim_col * back * 0.06 * near_dark;
	// The rig overhead catches the tops of heads, shoulders and raised arms.
	col += rim_col * pow(max(nw.y, 0.0), 4.0) * smoothstep(1.05, 1.5, height) * (0.05 + energy * 0.05) * near_dark;

	float f = 1.0 - exp(-fog_density * fog_density * dist * dist);
	col = mix(col, fog_color, f * 0.55);

	// Phone screens glow through the haze.
	col = mix(col, vec3(0.5, 0.68, 1.0) * 1.8 * flicker, step(0.5, screen) * (1.0 - f * 0.4));
	ALBEDO = col;
}
