// Surge's electricity standing up off the highway's edges (StageScene.Surge.cs). Additive, so it
// only adds light, and drawn on a quad that stands on each lane edge: from the camera that leans
// outward, over the rail, never over the lanes.
//
// mode 0, the curtain: a glow rising off the edge, lightning crawling along it toward the strike
// line (each bolt a jagged line with a white core, its shape re-rolled 12 times a second, a fainter
// branch flicking up off it), and the activation front racing up it.
// mode 1, the spill: a flat quad on the deck outside the edge, the soft light Surge throws there.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

uniform int mode = 0;
uniform vec2 size = vec2(27.0, 0.5);  // curtain: length along the highway, height (world units)
uniform float side = 1.0;             // which edge (+1 right, -1 left), so the two don't crackle in step
uniform float surge;                  // 0..1, as on the board
uniform int quality = 2;              // 0 steady glow, 1 LOW, 2 full
uniform float surge_time;
uniform float arcs = 1.0;             // 0..1: how many bolts are alive
uniform float wave = -1.0;            // the activation front's distance from the strike line (< 0: none)
uniform float wave_k;

varying vec3 local;

void vertex() {
	local = VERTEX;
}

float hash2(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float jag(float x, float seed) {
	float i = floor(x);
	return mix(hash2(vec2(i, seed)), hash2(vec2(i + 1.0, seed)), fract(x)) * 2.0 - 1.0;
}

const vec3 GLOW = vec3(0.10, 0.55, 1.20);
const vec3 CORE = vec3(1.40, 1.80, 2.30);
const vec3 DEEP = vec3(0.10, 0.18, 0.95);

vec3 bolt(float d, float aa, float core_w, float glow_w) {
	float w = max(core_w, aa);
	float core = exp(-d * d / (w * w)) * min(1.0, core_w / w * 1.5);
	return CORE * core + GLOW * exp(-abs(d) / glow_w) * 0.6;
}

// The spill: y is how far out from the edge (0..size.y), x along the highway as the curtain.
vec3 spill(float t) {
	float out_d = local.y + size.y * 0.5;
	float d = local.x + size.x * 0.5;
	float fall = exp(-out_d / (size.y * 0.3));
	float along = smoothstep(-1.0, 1.0, d) * (1.0 - smoothstep(size.x * 0.35, size.x * 0.8, d));
	float flow = quality == 0 ? 1.0 : 0.8 + 0.2 * sin(d * 1.3 + t * 7.0);
	vec3 c = mix(GLOW, DEEP, 0.4) * fall * along * flow * 0.22;
	if (wave >= 0.0) {
		c += GLOW * exp(-(d - wave) * (d - wave) / 0.6) * fall * wave_k * 0.9;
	}
	return c;
}

vec3 curtain(float t) {
	vec3 c = vec3(0.0);
	// The curtain: d along the highway from the strike line, y up from the deck.
	float d = local.x + size.x * 0.5;
	float y = local.y + size.y * 0.5;
	float aa = fwidth(y);
	float ends = smoothstep(-0.6, 0.4, d) * (1.0 - smoothstep(size.x * 0.35, size.x * 0.8, d));

	// The glow rising off the edge, flowing toward the player.
	float flow = quality == 0 ? 1.0 : 0.75 + 0.25 * sin(d * 1.2 + t * 6.0 + side);
	c += GLOW * (exp(-y / 0.06) * 0.45 + exp(-y / 0.3) * 0.14) * flow;

	if (quality > 0) {
		// Lightning crawling toward the strike line: a few bolts, each a run of a few units.
		int n = quality >= 2 ? 4 : 2;
		float shape = floor(t * 12.0);
		for (int i = 0; i < 4; i++) {
			if (i >= n) {
				break;
			}
			float fi = float(i);
			float seed = fi * 7.31 + side * 3.7;
			float run = 4.0 + 3.0 * hash2(vec2(seed, 4.0));
			float speed = 0.22 + 0.12 * hash2(vec2(seed, 5.0));
			float cyc = t * speed + hash2(vec2(seed, 6.0));
			float head = (1.0 - fract(cyc)) * (size.x + run) - run * 0.5; // from the far end to the strike line
			float u = (d - head) / run;                                   // 0 at its head, 1 at its tail
			if (u < 0.0 || u > 1.0) {
				continue;
			}
			float alive = step(hash2(vec2(seed, floor(cyc))), 0.35 + 0.65 * arcs);
			float taper = sin(3.14159 * u) * alive;
			float sd = seed + shape * 5.1;
			float yc = 0.12 + 0.2 * (0.5 + 0.5 * jag(d * 1.4, sd)) + jag(d * 5.5, sd + 1.0) * 0.06;
			if (quality >= 2) {
				yc += jag(d * 16.0, sd + 2.0) * 0.018;
			}
			c += bolt(y - yc, aa, 0.012, 0.06) * taper;

			// A branch: a fainter bolt flicking up off the main one, where it forks.
			float fork = smoothstep(0.35, 0.75, jag(d * 0.9, sd + 3.0));
			float yb = yc + fork * (0.16 + 0.12 * jag(d * 3.0, sd + 4.0)) + jag(d * 9.0, sd + 5.0) * 0.03;
			c += bolt(y - yb, aa, 0.008, 0.04) * taper * fork * 0.7;
		}

		// The activation front: a wall of light racing up both edges.
		if (wave >= 0.0) {
			float dz = d - wave;
			float front = exp(-dz * dz / 0.15) * exp(-y / 0.35);
			float trail = step(dz, 0.0) * exp(dz * 0.4) * exp(-y / 0.12);
			c += (CORE * front * 1.4 + GLOW * trail * 0.6) * wave_k;
		}
	}

	return c * ends;
}

void fragment() {
	ALBEDO = (mode == 1 ? spill(surge_time) : curtain(surge_time)) * surge;
}
