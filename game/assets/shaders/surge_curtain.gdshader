// Surge's power standing up off the highway's edges (StageScene.Surge.cs). Additive, so it only adds
// light, and drawn on a quad that stands on each lane edge: from the camera that leans outward, over
// the rail, never over the lanes.
//
// mode 0, the curtain: the rail burns as a white-hot beam with blue fire blown back off it; on the
// beat a forked bolt leaps along it, holds its shape and burns out; the activation front races up it.
// mode 1, the spill: a flat quad on the deck outside the edge, the soft light Surge throws there.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

uniform int mode = 0;
uniform vec2 size = vec2(27.0, 0.5);  // curtain: length along the highway, height (world units)
uniform float side = 1.0;             // which edge (+1 right, -1 left), so the two don't burn in step
uniform float surge;                  // 0..1, as on the board
uniform int quality = 2;              // 0 steady glow, 1 LOW, 2 full
uniform float surge_time;
uniform float arcs = 1.0;             // 0..1: how much power is left
uniform float wave = -1.0;            // the activation front's distance from the strike line (< 0: none)
uniform float wave_k;
uniform float strike_k;               // a strike on this rail, 1 as it lands, burning out
uniform float strike_seed;            // its shape

varying vec3 local;

void vertex() {
	local = VERTEX;
}

float hash2(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

// Smooth noise, 0..1. Its cells repeat every 289, so an hour on the clock is as smooth as the first second.
float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = p - i;
	f = f * f * (3.0 - 2.0 * f);
	vec2 a = mod(i, 289.0);
	vec2 b = mod(i + 1.0, 289.0);
	return mix(mix(hash2(a), hash2(vec2(b.x, a.y)), f.x), mix(hash2(vec2(a.x, b.y)), hash2(b), f.x), f.y);
}

// Jagged noise in -1..1: straight runs between random kinks, like a lightning bolt.
float jag(float x, float seed) {
	float i = floor(x);
	return mix(hash2(vec2(i, seed)), hash2(vec2(i + 1.0, seed)), fract(x)) * 2.0 - 1.0;
}

const vec3 GLOW = vec3(0.10, 0.55, 1.20);
const vec3 CORE = vec3(1.40, 1.80, 2.30);
const vec3 DEEP = vec3(0.05, 0.14, 0.85);

// The spill: y is how far out from the edge (0..size.y), x along the highway as the curtain.
vec3 spill(float t) {
	float out_d = local.y + size.y * 0.5;
	float d = local.x + size.x * 0.5;
	float fall = exp(-out_d / (size.y * 0.3));
	float along = smoothstep(-1.0, 1.0, d) * (1.0 - smoothstep(size.x * 0.35, size.x * 0.8, d));
	float flow = quality == 0 ? 0.8 : 0.45 + 0.8 * vnoise(vec2(d * 0.6 + t * 5.0, side * 9.0));
	vec3 c = mix(GLOW, DEEP, 0.4) * fall * along * (flow * 0.26 + strike_k * 0.55);
	if (wave >= 0.0) {
		c += GLOW * exp(-(d - wave) * (d - wave) / 0.6) * fall * wave_k * 0.9;
	}
	return c;
}

// The main bolt's height above the rail at d: it leaps off the rail, arches and lands again.
float bolt_path(float d, float start, float len, float seed) {
	float u = clamp((d - start) / len, 0.0, 1.0);
	float env = sin(3.14159 * u);
	float y = 0.5 * sqrt(max(env, 0.0));
	y += (jag(d * 0.8, seed) * 0.26 + jag(d * 2.1, seed + 1.0) * 0.13 + jag(d * 5.7, seed + 2.0) * 0.06) * min(1.0, env * 2.5);
	if (quality >= 2) {
		y += jag(d * 14.0, seed + 3.0) * 0.022;
	}
	return 0.03 + max(y, 0.0);
}

// Light from a line that is f above or below here and climbs at this slope: measured across the line
// as it's seen (px and pd: world units a pixel, up and along), so steep stretches are as thick as flat ones.
vec3 bolt_light(float f, float slope, float px, float pd, float core_w, float glow_w) {
	float across = abs(f) * px / length(vec2(px, slope * pd));
	float glow = max(across, abs(f) * 0.75); // well above a steep stretch, that runs short
	float w = max(core_w, px * 0.8);
	float core = exp(-across * across / (w * w)) * min(1.0, core_w / w * 1.4);
	return CORE * core * 1.5 + GLOW * exp(-glow / glow_w) * 0.55 + DEEP * exp(-glow / (glow_w * 3.5)) * 0.35;
}

vec3 curtain(float t) {
	// d along the highway from the curtain's near end, y up from the deck.
	float d = local.x + size.x * 0.5;
	float y = local.y + size.y * 0.5;
	float px = length(vec2(dFdx(y), dFdy(y)));
	float pd = length(vec2(dFdx(d), dFdy(d)));
	float ends = smoothstep(0.7, 2.6, d) * (1.0 - smoothstep(size.x * 0.35, size.x * 0.8, d));
	float top = 1.0 - smoothstep(size.y * 0.75, size.y, y);

	// The beam the rail itself becomes.
	vec3 c = CORE * exp(-y / 0.02) * 0.4 + GLOW * exp(-y / 0.08) * 0.35;
	if (quality == 0) {
		return (c + GLOW * exp(-y / 0.3) * 0.14) * ends;
	}

	float front = 0.0;
	if (wave >= 0.0) {
		float dz = d - wave;
		front = (exp(-dz * dz / 0.5) + step(dz, 0.0) * exp(dz * 0.35) * 0.55) * wave_k;
	}

	// Blue fire off the rail, blown back toward the player: taller with more meter left, and leaping
	// up as the activation front goes by.
	float h = 0.34 + 0.22 * arcs + front * 0.75 + strike_k * 0.12;
	float warp = vnoise(vec2(d * 0.9 + t * 4.5, y * 2.2 - t * 1.6 + side * 7.0));
	float n = vnoise(vec2(d * 1.7 + t * 9.0 + warp * 1.8, y * 3.2 - t * 3.0 + side * 13.0));
	if (quality >= 2) {
		n = n * 0.64 + vnoise(vec2(d * 4.6 + t * 19.0 + warp * 3.0, y * 7.5 - t * 6.5)) * 0.36;
	}
	float fire = clamp(n * 1.25 + 0.22 - y / h, 0.0, 1.0);
	c += DEEP * fire * 0.75 + GLOW * fire * fire * 0.6 + CORE * fire * fire * fire * fire * 0.22;
	c += (CORE * exp(-y / 0.2) * 0.4 + GLOW * exp(-y / 0.5) * 0.4) * front * front;

	// A strike: one forked bolt leaping along the rail on the beat. It holds its shape and burns out,
	// so it reads as a hit of power; it never crawls.
	if (strike_k > 0.01) {
		float start = 1.6 + hash2(vec2(strike_seed, 1.0)) * 1.6;
		float len = 7.0 + hash2(vec2(strike_seed, 2.0)) * 4.0;
		float yc = bolt_path(d, start, len, strike_seed);
		float slope = (bolt_path(d + 0.05, start, len, strike_seed) - bolt_path(d - 0.05, start, len, strike_seed)) * 10.0;
		float on = smoothstep(start, start + 0.15, d) * (1.0 - smoothstep(start + len - 0.3, start + len, d));
		float thick = 0.4 + 0.6 * strike_k;
		vec3 b = bolt_light(y - yc, slope, px, pd, 0.02 * thick, 0.075) * on;
		// The air between the bolt and the rail lights up.
		b += GLOW * on * step(y, yc) * 0.10;

		if (quality >= 2) {
			for (int i = 0; i < 4; i++) {
				float sd = strike_seed + float(i) * 5.3 + 20.0;
				float from = start + len * (0.12 + 0.2 * float(i) + 0.1 * hash2(vec2(sd, 1.0)));
				float run = 0.7 + 1.1 * hash2(vec2(sd, 2.0));
				float u = (d - from) / run;
				if (u > 0.0 && u < 1.0) {
					float rise = 0.25 + 0.45 * hash2(vec2(sd, 3.0));
					float yb = bolt_path(from, start, len, strike_seed) + rise * u
						+ (jag(d * 3.1, sd) * 0.11 + jag(d * 8.0, sd + 1.0) * 0.045) * min(1.0, u * 4.0);
					b += bolt_light(y - yb, rise / run, px, pd, 0.011 * thick, 0.035) * (1.0 - u) * 0.8;
				}
			}
		}
		c += b * strike_k * 1.25;
	}

	return c * ends * top;
}

void fragment() {
	ALBEDO = (mode == 1 ? spill(surge_time) : curtain(surge_time)) * surge;
}
