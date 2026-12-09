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
uniform float surge_time;         // the stage clock, seconds: arcs keep crackling while paused
uniform float surge_arcs = 1.0;   // 0..1: how many arcs are alive (thins out as the meter drains)
uniform float surge_wave = -1.0;  // the activation front's distance up the highway from the strike line (< 0: none)
uniform float surge_wave_k;       // its strength, 1 at activation, fading as it runs
uniform float surge_flash;        // the strike line's white flash at activation
uniform float hit_x[5];           // hits while Surge is on: each lane's x and crackle, 0..1
uniform float hit_k[5];
uniform float kick_k;             // drums: the kick's crackle along the whole strike line
uniform vec3 fog_color;
uniform float fog_density;
// Where the board's mesh sits in its highway: lanes and beat lines are laid out in the highway's
// own space, so a highway can move and shrink (two players side by side) and still line up.
uniform vec3 mesh_origin;
uniform vec3 origin_tint = vec3(1.0); // a player on another PC: their rails take this colour (online or on this network)
uniform float origin_k = 0.0;         // 0 for a player here, 1 for another PC's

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

// Jagged noise in -1..1: straight runs between random kinks, like a lightning bolt.
float jag(float x, float seed) {
	float i = floor(x);
	return mix(hash2(vec2(i, seed)), hash2(vec2(i + 1.0, seed)), fract(x)) * 2.0 - 1.0;
}

// A bolt at distance d (world units): a white-hot core a pixel or two wide and a soft glow.
vec3 bolt(float d, float aa, float core_w, float glow_w) {
	float w = max(core_w, aa);
	float core = exp(-d * d / (w * w)) * min(1.0, core_w / w * 1.5);
	float glow = exp(-abs(d) / glow_w);
	return vec3(1.5, 1.9, 2.4) * core + vec3(0.08, 0.42, 1.0) * glow * 0.55;
}

const vec3 SURGE_DEEP = vec3(0.03, 0.09, 0.42);  // the energy field below the board
const vec3 SURGE_GLOW = vec3(0.10, 0.55, 1.20);  // cyan glow (5cc8ff, pushed to bloom)
const vec3 SURGE_CORE = vec3(1.40, 1.80, 2.30);  // the white-hot core of arcs and the front

// Surge's layers on the board, in the highway's space (x across, z along, s scrolled with the notes).
vec3 surge_layers(vec3 col, float x, float z, float s, float half_w, float aa) {
	float ax = abs(x);
	float in_lanes = step(ax, half_w);
	float t = surge_time;
	float k = surge;

	// 1. The board darkens and cools, so the light on and under it reads as depth.
	vec3 c = col * mix(vec3(1.0), vec3(0.3, 0.5, 0.95), k);

	if (surge_quality >= 2) {
		// 2. An energy field 0.9 units under the board, seen through it with real parallax: a
		// circuit grid moving with the notes, its nodes lit, and charge running down its traces.
		vec3 dir = normalize(lane_pos - cam_pos);
		float depth = 0.9;
		vec3 q = lane_pos + dir * (depth / max(-dir.y, 0.05));
		float qz = q.z - (song_time - beat_origin) * speed;
		float cell_z = lane_w * 1.6;
		vec2 g = vec2(q.x / lane_w + 0.5, qz / cell_z);
		vec2 f = abs(fract(g) - 0.5);
		vec2 gw = fwidth(g) * 1.2 + 0.008;
		float grid = max(1.0 - smoothstep(0.0, gw.x, 0.5 - f.x), 1.0 - smoothstep(0.0, gw.y, 0.5 - f.y));
		float node = exp(-dot(0.5 - f, 0.5 - f) * 90.0);
		vec2 cell = floor(g);
		// Charge: a pulse runs down every other trace toward the player.
		float lane_line = 1.0 - smoothstep(0.0, gw.x, 0.5 - f.x);
		float col_id = floor(q.x / lane_w + 1.0);
		float run = fract(qz / (cell_z * 5.0) + t * 0.9 + hash2(vec2(col_id, 3.0)));
		float charge = exp(-abs(run - 0.5) * 30.0) * lane_line * step(0.5, hash2(vec2(col_id, 9.0)));
		float lit = 0.45 + 0.55 * hash2(cell + floor(t * 1.5));
		float far_fade = smoothstep(far_z, far_z + 14.0, q.z) * exp(-max(0.0, depth / max(-dir.y, 0.05) - 1.0) * 0.25);
		vec3 field = SURGE_DEEP * (grid * 0.55 + 0.1) + SURGE_GLOW * (node * lit * 0.3 + charge * 0.7);
		c += field * far_fade * in_lanes * k * 0.75;
	} else if (surge_quality == 1) {
		// LOW: the field's grid on the board itself, no parallax.
		float gx = abs(fract(x / lane_w + 0.5) - 0.5);
		float gz = abs(fract(s / (lane_w * 1.6)) - 0.5);
		float grid = max(smoothstep(0.47, 0.5, gx), smoothstep(0.47, 0.5, gz));
		c += SURGE_DEEP * (grid * 0.6 + 0.2) * in_lanes * k;
	} else {
		c += SURGE_DEEP * 0.25 * in_lanes * k;
	}

	// 3. Glow along both lane edges, the light the arcs on the rails throw onto the board.
	float edge = exp(-max(0.0, half_w - ax) / 0.1) * in_lanes;
	float flow = 0.75 + 0.25 * sin(z * 1.3 + t * 7.0);
	c += SURGE_GLOW * edge * 0.55 * k * (surge_quality == 0 ? 1.0 : flow);

	if (surge_quality > 0) {
		// 4. Arcs jumping between nodes along the lane dividers: each a jagged bolt pinned at both
		// ends, its shape re-rolled 14 times a second, fading in and out on its own (never a strobe).
		float zc = z + t * 3.0; // they creep toward the player
		float seg_len = 2.4;
		float seg = floor(zc / seg_len);
		float u = fract(zc / seg_len);
		float shape = floor(t * 14.0);
		for (int i = 1; i <= 4; i++) {
			if (float(i) > lanes - 0.5) {
				break;
			}
			float x0 = (float(i) - lanes * 0.5) * lane_w;
			if (abs(x - x0) > 0.3) {
				continue;
			}
			float id = float(i) * 17.0 + seg * 3.1;
			float phase = t * 1.1 + hash2(vec2(id, 1.0)) * 7.0;
			float life = fract(phase);
			float alive = step(hash2(vec2(id, floor(phase))), 0.6 * surge_arcs) * sin(3.14159 * life);
			if (alive <= 0.0) {
				continue;
			}
			float sd = id + shape * 7.3;
			float off = jag(zc * 2.6, sd) * 0.07 + jag(zc * 8.0, sd + 5.0) * 0.025;
			if (surge_quality >= 2) {
				off += jag(zc * 21.0, sd + 9.0) * 0.009;
			}
			off *= sin(3.14159 * u); // pinned at its two nodes
			vec3 b = bolt(x - x0 - off, aa, 0.007, 0.05) * alive;
			b += SURGE_GLOW * exp(-length(vec2(x - x0, (u - 0.0) * seg_len)) / 0.06) * alive; // its nodes
			c += b * k * smoothstep(far_z + 2.0, far_z + 10.0, z);
		}

		// 5. Hits while Surge is on crackle: short bolts out from the fret, for a moment.
		for (int i = 0; i < 5; i++) {
			if (hit_k[i] < 0.02) {
				continue;
			}
			vec2 p = vec2(x - hit_x[i], (z - strike_z) * 1.2);
			float r = length(p);
			float reach = 0.3 + 0.55 * hit_k[i];
			if (r > reach + 0.1 || r < 0.22) {
				continue;
			}
			float a = atan(p.y, p.x) / 6.28318 * 7.0;
			float b_id = floor(a);
			float sd = b_id + float(i) * 13.0 + floor(t * 20.0) * 3.7;
			float da = (fract(a) - 0.5 - (hash2(vec2(sd, 2.0)) - 0.5) * 0.5) * 6.28318 / 7.0 * r;
			da += jag(r * 16.0, sd) * 0.03;
			float span = smoothstep(0.22, 0.3, r) * (1.0 - smoothstep(reach - 0.15, reach + 0.05, r));
			c += bolt(da, aa, 0.006, 0.03) * span * hit_k[i] * 0.9;
		}
		if (kick_k > 0.02) {
			float d = z - strike_z - jag(x * 5.0, floor(t * 20.0)) * 0.08 * kick_k;
			c += bolt(d, aa, 0.007, 0.05) * kick_k * in_lanes * 0.8;
		}

		// 6. The activation front: a jagged wall of charge racing up the highway, lighting what it passes.
		if (surge_wave >= 0.0) {
			float zf = strike_z - surge_wave + jag(x * 6.0, floor(t * 24.0)) * 0.18;
			float dz = z - zf;
			float front = exp(-dz * dz / 0.2);
			float trail = step(0.0, dz) * exp(-dz * 0.22) * step(z, strike_z + 0.5);
			c += (SURGE_CORE * front * 1.1 + SURGE_GLOW * trail * 0.7) * surge_wave_k * in_lanes;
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

void fragment() {
	float x = lane_pos.x;
	float z = lane_pos.z;
	float half5 = lane_w * lanes * 0.5;
	float ax = abs(x);

	// Base: near-black with a faint warm sheen toward the strike line.
	float to_strike = clamp((z - far_z) / (strike_z - far_z), 0.0, 1.0);
	vec3 col = mix(vec3(0.018, 0.016, 0.026), vec3(0.05, 0.042, 0.06), to_strike);
	col += 0.012 * sin(z * 9.0 + sin(x * 40.0) * 0.6);

	// Lane separators.
	float sep = 0.0;
	for (int i = 1; i <= 4; i++) {
		sep += line(x - (float(i) - lanes * 0.5) * lane_w, 0.012) * step(float(i), lanes - 0.5);
	}
	col += sep * 0.06;

	// Beat lines scrolling toward the player; every 4th is a bar line.
	float s = z - strike_z + (song_time - beat_origin) * speed;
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
