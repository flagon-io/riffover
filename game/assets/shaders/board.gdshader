// Highway board. Ported from web/components/stage/shaders.ts (boardFragment).
// Beat lines scroll with the real song clock. The meters on the rails are StageScene.Rails.cs.
shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled, depth_draw_opaque;

uniform float song_time;
uniform float speed;
uniform float beat_len;     // world units between beat lines (speed * seconds per beat)
uniform float beat_origin;  // song time of a downbeat, so lines land on real beats
uniform int bar_count = -1; // -1: a bar line every 4 beats; else bar lines at bars[] (time signatures)
uniform float bars[16];      // world units ahead of the strike line of the next bar lines
uniform float lane_w;
uniform float lanes = 5.0;  // 5 for guitar, 4 pads for drums
uniform float strike_z;
uniform float far_z;
uniform float energy;
uniform float surge;        // 0..1 while Surge is on: the board goes electric (StageScene.Surge.cs)
// Surge's layers, all drawn here and only while surge > 0 (see StageScene.Surge.cs for what each is).
uniform int surge_quality = 2;    // 0: a steady glow only (highway effects off), 1: lighter (LOW), 2: full
uniform float surge_time;         // the stage clock, seconds: the power keeps flowing while paused
uniform float surge_arcs = 1.0;   // 0..1: how much power is left (thins out as the meter drains)
uniform float surge_wave = -1.0;  // the activation front's distance up the highway from the strike line (< 0: none)
uniform float surge_wave_k;       // its strength, 1 at activation, fading as it runs
uniform float strike_l;            // a strike on the left or right rail, 1 as it lands, burning out
uniform float strike_r;
uniform float surge_flash;        // the strike line's white flash at activation
uniform float hit_x[5];           // hits while Surge is on: each lane's x and its charge, 1 at the hit, fading
uniform float hit_k[5];
uniform float kick_k;             // drums: the kick's charge, across the whole highway
uniform vec3 fog_color;
uniform float fog_density;
// Where the board's mesh sits in its highway: lanes and beat lines are laid out in the highway's
// own space, so a highway can move and shrink (two players side by side) and still line up.
uniform vec3 mesh_origin;
uniform vec3 origin_tint = vec3(1.0); // a player on another PC: their rails take this colour (online or on this network)
uniform float origin_k = 0.0;         // 0 for a player here, 1 for another PC's

uniform int design = 0;               // the board's own look (Game/BoardDesigns.cs); 0 is the standard one

varying vec3 world;
varying vec3 lane_pos;
varying vec3 cam_pos; // the camera in the highway's own space, for the energy field's parallax

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	lane_pos = VERTEX + mesh_origin;
	cam_pos = (inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz + mesh_origin;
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

const vec3 SURGE_DEEP = vec3(0.03, 0.09, 0.42);  // the plasma below the board
const vec3 SURGE_GLOW = vec3(0.10, 0.55, 1.20);  // cyan glow (5cc8ff, pushed to bloom)
const vec3 SURGE_CORE = vec3(1.40, 1.80, 2.30);  // the white-hot core of the beams and the front

// Surge's layers on the board, in the highway's space (x across, z along, s scrolled with the notes).
vec3 surge_layers(vec3 col, float x, float z, float s, float half_w, float aa) {
	float ax = abs(x);
	float in_lanes = step(ax, half_w);
	float t = surge_time;
	float k = surge;
	float up = strike_z - z; // how far up the highway from the strike line

	// 1. The board darkens and cools, so the light on and under it reads as depth.
	vec3 c = col * mix(vec3(1.0), vec3(0.3, 0.5, 0.95), k);

	float edge_d = max(0.0, half_w - ax);
	if (surge_quality == 0) {
		c += (SURGE_DEEP * 0.25 + SURGE_GLOW * exp(-edge_d / 0.1) * 0.55) * in_lanes * k;
	} else {
		// 2. Plasma under the glass, rushing at the player: 0.7 units down, seen with real parallax
		// (LOW: on the board itself, one layer).
		vec3 q = vec3(x, 0.0, z);
		if (surge_quality >= 2) {
			vec3 dir = normalize(lane_pos - cam_pos);
			q = lane_pos + dir * (0.7 / max(-dir.y, 0.12));
		}
		vec2 p = vec2(q.x / lane_w, q.z);
		float warp = vnoise(vec2(p.x * 1.1, p.y * 0.3 - t * 2.4));
		float n = vnoise(vec2(p.x * 1.7 + warp * 2.2, p.y * 0.24 - t * 3.4));
		if (surge_quality >= 2) {
			n = n * 0.62 + vnoise(vec2(p.x * 5.0 + warp * 3.0, p.y * 0.5 - t * 8.0)) * 0.38;
		}
		float heat = smoothstep(0.38, 0.86, n);
		float depth_fade = smoothstep(far_z + 1.0, far_z + 12.0, z);
		vec3 field = SURGE_DEEP * (0.12 + 1.1 * n * n) + SURGE_GLOW * heat * heat * 0.13;
		c += field * depth_fade * in_lanes * k * (0.55 + 0.45 * surge_arcs);

		// 3. The lane dividers carry current: a steady line of light, and comets running down it.
		float lane_at = x / lane_w + lanes * 0.5;
		float divider = floor(lane_at + 0.5);
		if (divider > 0.5 && divider < lanes - 0.5) {
			float dx = abs(lane_at - divider) * lane_w;
			float w = max(0.011, aa);
			float core = exp(-dx * dx / (w * w)) * min(1.0, 0.011 / w * 1.6);
			float gap = 11.0;
			float run = fract(z / gap - t * 1.7 + hash2(vec2(divider, 3.0)));
			float comet = exp(-(1.0 - run) * gap / 1.5) * smoothstep(1.0, 0.985, run) * surge_arcs;
			c += (SURGE_GLOW * core * 0.5 + (SURGE_CORE * core * 1.3 + SURGE_GLOW * exp(-dx / 0.055) * 0.8) * comet) * k * depth_fade;
		}

		// 4. Both lane edges burn: a white-hot beam and its glow over the lanes beside it, brighter
		// where the power runs through, and flaring with a strike on that rail.
		float flow = 0.55 + 0.75 * vnoise(vec2(z * 0.8 - t * 9.0, x > 0.0 ? 4.0 : 11.0));
		float strike = x > 0.0 ? strike_r : strike_l;
		c += SURGE_CORE * exp(-edge_d / 0.02) * (0.45 + strike * 0.6) * in_lanes * k;
		c += SURGE_GLOW * (exp(-edge_d / 0.09) * 0.42 * flow + exp(-edge_d / 0.35) * (0.04 + strike * 0.13)) * in_lanes * k;

		// 5. A hit fires its charge: a ring bursts from the fret and a bolt of light shoots back up
		// the lane, under the notes.
		for (int i = 0; i < 5; i++) {
			if (hit_k[i] < 0.02) {
				continue;
			}
			float age = -log(hit_k[i]) / 9.0; // hit_k decays as exp(-9 t)
			float dx = x - hit_x[i];
			float r = length(vec2(dx, up));
			float ring = (r - 0.2 - age * 5.0) / (0.05 + age * 0.25);
			c += (SURGE_CORE * 0.2 + SURGE_GLOW * 0.6) * exp(-ring * ring) * hit_k[i] * in_lanes;
			float shot = up - age * 34.0;
			float in_lane = 1.0 - smoothstep(lane_w * 0.3, lane_w * 0.5, abs(dx));
			float beam = step(0.0, up) * (shot < 0.0 ? exp(shot * 0.35) : exp(-shot * shot * 6.0));
			c += (SURGE_GLOW * in_lane * 0.22 + SURGE_CORE * exp(-dx * dx / 0.003) * 0.35) * beam * sqrt(hit_k[i]) * in_lanes;
		}
		if (kick_k > 0.02) {
			float age = -log(kick_k) / 9.0;
			float shot = (up - age * 16.0) / (0.12 + age * 0.8);
			c += (SURGE_CORE * 0.25 + SURGE_GLOW * 0.7) * exp(-shot * shot) * kick_k * in_lanes * 0.9;
		}

		// 6. The activation front: a wall of charge racing up the highway, lighting what it passes.
		if (surge_wave >= 0.0) {
			float dz = surge_wave - up + (vnoise(vec2(x * 5.0, t * 22.0)) - 0.5) * 0.9;
			float front = exp(-dz * dz / (dz > 0.0 ? 0.5 : 0.06));
			float trail = step(0.0, dz) * exp(-dz * 0.2) * step(-0.5, up) * (0.5 + 0.8 * n);
			c += (SURGE_CORE * front * 0.8 + SURGE_GLOW * trail * 0.28) * surge_wave_k * in_lanes;
		}
	}

	// 7. The strike line flashes white as Surge goes on.
	// Squared by hand: pow() of a negative base is undefined, and NaN on phone GPUs (a flashing strike line).
	float sz = (z - strike_z) / 0.09;
	c += vec3(1.2, 1.4, 1.6) * exp(-sz * sz) * surge_flash * in_lanes * (surge_quality == 0 ? 0.35 : 1.0);
	return c;
}

float line(float d, float w) {
	return 1.0 - smoothstep(0.0, w, abs(d));
}

// How far a repeating pattern can still be told apart: 1 near the player, 0 where it's finer than a pixel (no shimmer).
float crisp(float period, float width) {
	return 1.0 - smoothstep(0.25, 0.6, width / period);
}

// The highway's own look, under the lanes, beat lines and notes. Every one stays dark (under about a tenth of full
// brightness), so notes read the same on all of them. s scrolls with the notes; up is 0 far away, 1 at the strike line.
vec3 board_design(vec3 base, float x, float z, float s, float half_w, float up) {
	float wx = fwidth(x);
	float ws = fwidth(z);
	float edge = abs(x) / half_w;
	if (design == 1) { // fretboard: rosewood, with pearl dots between the bars
		float grain = vnoise(vec2(x * 26.0, s * 0.55)) * 0.6 + vnoise(vec2(x * 70.0, s * 1.3)) * 0.4 * crisp(0.02, wx);
		vec3 wood = mix(vec3(0.022, 0.010, 0.006), vec3(0.085, 0.040, 0.020), grain) * (0.45 + 0.55 * up);
		float bar = beat_len * 4.0;
		float at = mod(s, bar) - bar * 0.5;
		float dot_d = length(vec2(x, at * 0.55));
		wood += vec3(0.17, 0.16, 0.15) * (1.0 - smoothstep(0.13, 0.13 + max(0.02, wx * 1.5), dot_d)) * (0.3 + 0.7 * up);
		return wood;
	}
	if (design == 2) { // carbon fibre: a twill weave under gloss
		vec2 c = vec2(x, s * 0.7) / 0.12;
		vec2 id = floor(c);
		vec2 f = fract(c);
		float over = step(2.0, mod(id.x + id.y, 4.0));
		float across = over > 0.5 ? f.x : f.y;
		float weave = sin(across * 3.14159) * (over > 0.5 ? 0.062 : 0.030);
		float k = crisp(0.12, max(wx, ws * 0.7));
		float gloss = exp(-pow(abs(x / half_w - 0.35) * 2.2, 2.0)) * 0.022;
		return vec3(0.95, 1.0, 1.1) * (mix(0.030, 0.008 + weave, k) + gloss) * (0.5 + 0.5 * up);
	}
	if (design == 3) { // checkers: lane by half a beat
		float cell = mod(floor(x / lane_w + lanes * 0.5) + floor(s / (beat_len * 0.5)), 2.0);
		float k = crisp(beat_len * 0.5, ws);
		return mix(vec3(0.030, 0.028, 0.036), mix(vec3(0.010, 0.009, 0.014), vec3(0.062, 0.058, 0.072), cell), k) * (0.4 + 0.6 * up);
	}
	if (design == 4) { // neon grid
		float gx = lane_w * 0.5;
		float gs = beat_len * 0.25;
		float dx = abs(mod(x + gx * 0.5, gx) - gx * 0.5);
		float ds = abs(mod(s + gs * 0.5, gs) - gs * 0.5);
		float lx = exp(-dx / max(0.012, wx)) * min(1.0, 0.02 / max(wx, 0.004));
		float ls = exp(-ds / max(0.02, ws)) * crisp(gs, ws);
		vec3 hue = mix(vec3(0.20, 0.02, 0.26), vec3(0.02, 0.18, 0.28), up);
		return vec3(0.012, 0.006, 0.026) + hue * (lx + ls) * 0.75;
	}
	if (design == 5) { // sunset: dusk far off, embers at your hands, dark slats between
		vec3 sky = mix(vec3(0.030, 0.008, 0.070), vec3(0.120, 0.016, 0.070), smoothstep(0.0, 0.6, up));
		sky = mix(sky, vec3(0.110, 0.034, 0.010), smoothstep(0.55, 1.0, up));
		float gs = beat_len;
		float slat = smoothstep(0.52, 0.52 + max(0.04, ws / gs * 1.5), abs(fract(s / gs) - 0.5) * 2.0);
		return sky * mix(0.55, mix(1.0, 0.28, slat), crisp(gs, ws)) * (1.0 - 0.35 * edge * edge);
	}
	if (design == 6) { // galaxy: slow clouds, and stars that come with the notes
		vec2 p = vec2(x * 0.9, s * 0.22);
		float n = vnoise(p + vnoise(p * 1.7 + 9.0) * 1.6);
		float m = vnoise(p * 2.3 + 31.0);
		vec3 sky = vec3(0.007, 0.007, 0.022) + vec3(0.085, 0.018, 0.120) * n * n + vec3(0.010, 0.060, 0.110) * m * m * 0.9;
		vec2 c = vec2(x, s * 0.6) / 0.24;
		vec2 id = floor(c);
		float h = hash2(mod(id, 289.0));
		vec2 at = vec2(0.25 + 0.5 * fract(h * 57.0), 0.25 + 0.5 * fract(h * 113.0));
		float size = 0.02 + 0.03 * fract(h * 311.0);
		float star = step(0.72, h) * (1.0 - smoothstep(size, size + 0.05, length(fract(c) - at)));
		return (sky + vec3(0.30, 0.33, 0.44) * star * crisp(0.24, max(wx, ws * 0.6))) * (0.45 + 0.55 * up);
	}
	if (design == 7) { // flames up both sides, licking away from the player
		float t = surge_time;
		float n = vnoise(vec2(x * 3.2, z * 0.55 + t * 2.2)) * 0.6 + vnoise(vec2(x * 7.5, z * 1.3 + t * 4.2)) * 0.4;
		float heat = smoothstep(0.62, 1.25, edge * 0.95 + n * 0.62 - 0.12);
		vec3 fire = mix(vec3(0.24, 0.012, 0.002), vec3(0.44, 0.12, 0.006), heat);
		return vec3(0.014, 0.010, 0.014) + fire * heat * (0.35 + 0.65 * up);
	}
	if (design == 8) { // gold: brushed plate with a slow shine
		float brush = vnoise(vec2(x * 90.0, s * 0.4)) * crisp(0.02, wx);
		float shine = exp(-pow(abs(fract((z + x * 1.2) * 0.045 + surge_time * 0.05) - 0.5) * 9.0, 2.0));
		vec3 plate = vec3(0.120, 0.056, 0.008) * (0.55 + 0.35 * brush) + vec3(0.24, 0.135, 0.030) * shine * 0.45;
		return plate * (0.35 + 0.65 * up);
	}
	return base;
}

void fragment() {
	float x = lane_pos.x;
	float z = lane_pos.z;
	float half5 = lane_w * lanes * 0.5;
	float ax = abs(x);

	// Base: near-black with a faint warm sheen toward the strike line.
	float to_strike = clamp((z - far_z) / (strike_z - far_z), 0.0, 1.0);
	vec3 col = mix(vec3(0.018, 0.016, 0.026), vec3(0.05, 0.042, 0.06), to_strike);
	float s = z - strike_z + (song_time - beat_origin) * speed;
	col += 0.012 * sin(z * 9.0 + sin(x * 40.0) * 0.6);

	if (design > 0) {
		col = mix(col, board_design(col, x, z, s, half5, to_strike), step(ax, half5));
	}

	// Lane separators.
	float sep = 0.0;
	for (int i = 1; i <= 4; i++) {
		sep += line(x - (float(i) - lanes * 0.5) * lane_w, 0.012) * step(float(i), lanes - 0.5);
	}
	col += sep * (design > 0 ? 0.09 : 0.06);

	// Beat lines scrolling toward the player; every 4th is a bar line.
	float beat_d = mod(s, beat_len);
	float beat_line = line(min(beat_d, beat_len - beat_d), 0.02);
	float bar_line;
	if (bar_count < 0) {
		float bar_d = mod(s, beat_len * 4.0);
		bar_line = line(min(bar_d, beat_len * 4.0 - bar_d), 0.04);
	} else {
		float nearest = 1e6;
		for (int i = 0; i < 16; i++) {
			if (i < bar_count) {
				nearest = min(nearest, abs(z - (strike_z - bars[i])));
			}
		}
		bar_line = line(nearest, 0.04);
	}
	col += (beat_line * 0.09 + bar_line * 0.16) * step(ax, half5);

	// Strike line.
	col += vec3(1.0) * line(z - strike_z, 0.03) * 0.6 * step(ax, half5);

	// Rails: metal edge with a hot inner line.
	float rail = smoothstep(half5, half5 + 0.02, ax);
	col = mix(col, vec3(0.07, 0.07, 0.08), rail);
	float inner = line(ax - half5, 0.025);
	vec3 rail_col = mix(vec3(1.0, 0.75, 0.35), vec3(0.3, 0.85, 1.0), step(0.0, x));
	rail_col = mix(rail_col, origin_tint, origin_k);
	col += rail_col * inner * (1.3 + energy * 1.5);
	// Another PC's highway: its lines a little quieter, and a faint wash of its colour.
	col = mix(col, col * 0.7 + origin_tint * 0.035, origin_k * step(ax, half5));

	// Surge on: electricity on, around and under the lanes (see surge_layers).
	if (surge > 0.001 || surge_flash > 0.001) {
		col = surge_layers(col, x, z, s, half5, fwidth(x));
	}

	// Fade the far end into the stage, then fog by distance (exp2, matching the web scene).
	float alpha = smoothstep(far_z, far_z + 7.0, z);
	float dist = distance(CAMERA_POSITION_WORLD, world);
	float f = 1.0 - exp(-fog_density * fog_density * dist * dist);
	ALBEDO = mix(col, fog_color, clamp(f, 0.0, 1.0));
	ALPHA = alpha;
}
