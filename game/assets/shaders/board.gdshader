// Highway board. Ported from web/components/stage/shaders.ts (boardFragment).
// Beat lines scroll with the real song clock; the left rail fills with multiplier progress.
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
uniform float meter;        // 0..1: progress through the multiplier meter
uniform float multiplier;   // 1..4, tints the meter
uniform float surge_meter;  // 0..1: the Surge meter, shown on the right rail
uniform float surge;        // 0..1 while Surge is on: the board goes electric
uniform vec3 fog_color;
uniform float fog_density;

varying vec3 world;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

float line(float d, float w) {
	return 1.0 - smoothstep(0.0, w, abs(d));
}

void fragment() {
	float x = world.x;
	float z = world.z;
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
	col += rail_col * inner * (1.3 + energy * 1.5);

	// Left rail: multiplier meter in segments. Right rail: the Surge meter (cyan glow when empty).
	float rail_band = step(half5 + 0.05, ax) * (1.0 - step(half5 + 0.17, ax));
	float seg = step(0.25, fract(z * 1.2));
	float meter_len = 6.0 * meter;
	float meter_fill = step(strike_z - z, meter_len) * step(z, strike_z + 0.3);
	vec3 meter_lo = vec3(0.24, 0.86, 0.52);
	vec3 meter_hi = multiplier >= 4.0 ? vec3(1.0, 0.7, 0.18) : vec3(1.0, 0.3, 0.37);
	vec3 meter_col = mix(meter_lo, meter_hi, clamp((strike_z - z) / 6.0, 0.0, 1.0));
	col += step(x, 0.0) * rail_band * seg * meter_fill * meter_col * 1.8;
	col += step(x, 0.0) * rail_band * seg * (1.0 - meter_fill) * vec3(0.06, 0.05, 0.08) * step(strike_z - z, 6.0) * step(z, strike_z + 0.3);
	float surge_fill = step(strike_z - z, 6.0 * surge_meter) * step(z, strike_z + 0.3);
	float surge_ready = step(0.5, surge_meter);
	vec3 surge_col = mix(vec3(0.45, 0.85, 1.0), vec3(0.85, 0.97, 1.0), surge_ready) * (1.6 + surge_ready * 0.8);
	col += step(0.0, x) * rail_band * seg * mix(vec3(0.25, 0.85, 1.0) * 0.9 * smoothstep(far_z, strike_z, z) * (1.0 - step(0.001, surge_meter)), surge_col, surge_fill);

	// Surge on: the lanes go electric blue, with a pulse running down the board.
	float pulse = 0.5 + 0.5 * sin(z * 0.8 + song_time * 10.0);
	col = mix(col, col * vec3(0.55, 0.95, 1.6) + vec3(0.02, 0.06, 0.12) * (0.6 + 0.4 * pulse) * step(ax, half5), surge);

	// Fade the far end into the stage, then fog by distance (exp2, matching the web scene).
	float alpha = smoothstep(far_z, far_z + 7.0, z);
	float dist = distance(CAMERA_POSITION_WORLD, world);
	float f = 1.0 - exp(-fog_density * fog_density * dist * dist);
	ALBEDO = mix(col, fog_color, clamp(f, 0.0, 1.0));
	ALPHA = alpha;
}
