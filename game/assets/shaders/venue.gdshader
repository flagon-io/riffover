// The walls, curtains, stands and sky of the venues (StageScene.Venues.cs). Unshaded: each surface carries its own light,
// so a room costs one quad a wall. `size` is the quad's size in meters, so a brick is a brick on any wall.
shader_type spatial;
render_mode unshaded, fog_disabled, cull_disabled, shadows_disabled;

uniform int kind = 0; // 0 brick, 1 roll-up door between block walls, 2 curtain, 3 stands, 4 night sky, 5 blocks, 6 plaster
uniform vec2 size = vec2(20.0, 6.0);
uniform vec3 light_a : source_color = vec3(1.0, 0.2, 0.5); // from the left, low
uniform vec3 light_b : source_color = vec3(0.2, 0.7, 1.0); // from the right, low
uniform float seed = 0.0;
uniform float song_time = 0.0;
uniform float beat = 0.0;   // 0..1 within the beat, 0 on it
uniform float energy = 0.0; // how lively the room is
uniform bool detail = true;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7)) + seed) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

// Two colored washes that climb the wall from the stage, brighter as the room gets going.
vec3 wash(vec2 m) {
	vec2 c = m / size;
	float up = exp(-c.y * 1.6);
	float l = exp(-pow((c.x - 0.18) * 2.6, 2.0));
	float r = exp(-pow((c.x - 0.82) * 2.6, 2.0));
	float pulse = 0.55 + 0.35 * energy + 0.2 * (1.0 - beat) * energy;
	return (light_a * l + light_b * r) * up * pulse;
}

vec3 masonry(vec2 m, vec2 unit, float mortar, vec3 low, vec3 high) {
	float row = floor(m.y / unit.y);
	vec2 b = vec2(m.x / unit.x + 0.5 * mod(row, 2.0), m.y / unit.y);
	vec2 id = floor(b);
	vec2 f = fract(b) * unit;
	vec2 e = min(f, unit - f);
	float w = max(fwidth(m.x), fwidth(m.y));
	float face = smoothstep(mortar - w, mortar + w, min(e.x, e.y));
	float shade = 0.55 + 0.6 * hash(id) + 0.25 * noise(m * 6.0);
	// Far away the joints are thinner than a pixel: settle on their average rather than shimmer.
	face = mix(face, 0.8, smoothstep(0.03, 0.12, w));
	return mix(low, high * shade, face);
}

void fragment() {
	vec2 m = vec2(UV.x, 1.0 - UV.y) * size;
	vec2 c = m / size;
	vec3 col = vec3(0.0);
	if (kind == 0 || kind == 5) {
		vec3 wall = kind == 0
			? masonry(m, vec2(0.62, 0.21), 0.014, vec3(0.05, 0.045, 0.05), vec3(0.42, 0.15, 0.1))
			: masonry(m, vec2(0.9, 0.42), 0.012, vec3(0.05), vec3(0.24, 0.24, 0.26));
		// Posters, pasted over each other.
		vec2 pg = vec2(m.x / 1.35, (m.y - 1.2) / 1.7);
		vec2 pid = floor(pg);
		vec2 pf = fract(pg) + (vec2(hash(pid + 3.0), hash(pid + 7.0)) - 0.5) * 0.12;
		float on = step(0.62, hash(pid + 11.0)) * step(0.0, pid.y) * step(pid.y, 0.0) * float(detail);
		float sheet = step(0.16, pf.x) * step(pf.x, 0.84) * step(0.12, pf.y) * step(pf.y, 0.9);
		float h = hash(pid + 19.0);
		vec3 ink = h < 0.33 ? vec3(0.9, 0.3, 0.1) : h < 0.66 ? vec3(0.1, 0.45, 0.6) : vec3(0.85, 0.75, 0.3);
		float bands = step(0.5, fract(pf.y * (2.0 + floor(h * 4.0)) + pf.x * (h - 0.5) * 2.0));
		wall = mix(wall, mix(vec3(0.75, 0.7, 0.62), ink, bands) * 0.5, on * sheet);
		col = wall * (wash(m) + vec3(0.035, 0.03, 0.045));
	} else if (kind == 1) {
		// A roll-up door in the middle, block wall either side, one warm lamp over it.
		float half_door = 4.6;
		float x = m.x - size.x * 0.5;
		vec3 wall = masonry(m, vec2(0.9, 0.42), 0.012, vec3(0.05), vec3(0.26, 0.25, 0.24));
		float slat = m.y / 0.34;
		float ridge = sin(fract(slat) * 3.14159);
		float w = fwidth(slat);
		ridge = mix(ridge, 0.64, smoothstep(0.35, 0.9, w));
		vec3 door = vec3(0.34, 0.33, 0.31) * (0.35 + 0.75 * ridge) * (0.85 + 0.15 * hash(vec2(floor(slat), 2.0)));
		door *= 0.8 + 0.2 * noise(m * vec2(0.8, 5.0));
		float in_door = step(abs(x), half_door) * step(m.y, 4.7);
		float frame = step(abs(x), half_door + 0.18) * step(m.y, 4.88) - in_door;
		vec3 base = mix(wall, door, in_door);
		base = mix(base, vec3(0.12, 0.11, 0.1), frame);
		float lamp = exp(-length(vec2(x * 0.42, m.y - size.y * 0.85)) * 0.55);
		col = base * (light_a * lamp * (1.5 + 0.25 * energy * (1.0 - beat)) + wash(m) * 0.35 + vec3(0.03, 0.028, 0.035));
	} else if (kind == 2) {
		// Heavy drapes: folds that sway a little, lit from the footlights.
		float sway = sin(song_time * 0.6 + c.y * 3.0) * 0.05;
		float fold = m.x * 2.1 + sway + 0.5 * noise(vec2(m.x * 0.7, 1.0));
		float s = 0.5 + 0.5 * sin(fold * 3.14159);
		s = 0.25 + 0.75 * s * s;
		float swag = 0.06 * abs(sin(c.x * 3.14159 * 5.0));
		float valance = smoothstep(0.80 - swag, 0.81 - swag, c.y);
		vec3 cloth = mix(vec3(0.5, 0.02, 0.05), vec3(0.62, 0.05, 0.07), valance) * s;
		float trim = smoothstep(0.012, 0.0, abs(c.y - (0.805 - swag)));
		float foot = exp(-c.y * 1.9) * (0.75 + 0.3 * energy + 0.2 * energy * (1.0 - beat));
		col = cloth * (foot * vec3(1.0, 0.8, 0.6) * 1.3 + wash(m) * 0.7 + valance * 0.12 + 0.03);
		col += vec3(1.0, 0.62, 0.18) * trim * 0.5;
	} else if (kind == 3) {
		// Stands: rows of heads, a few of them holding up a light, more as the room warms up.
		vec2 g = m / vec2(0.7, 0.86);
		g.x += 0.5 * mod(floor(g.y), 2.0);
		vec2 id = floor(g);
		vec2 f = fract(g) - 0.5;
		float w = max(fwidth(g.x), fwidth(g.y));
		float here = step(0.07, hash(id + 13.0));
		float bob = 0.1 * energy * (detail ? sin(6.2832 * beat + hash(id) * 1.5) : 0.0);
		vec2 q = f - vec2((hash(id + 5.0) - 0.5) * 0.3, bob);
		float head = 1.0 - smoothstep(0.13, 0.17 + w, length(q - vec2(0.0, 0.14)));
		float chest = 1.0 - smoothstep(0.24, 0.3 + w, length((q + vec2(0.0, 0.3)) * vec2(1.0, 0.8)));
		vec3 skin = mix(vec3(0.5, 0.33, 0.24), vec3(0.16, 0.09, 0.06), hash(id + 2.0));
		float hue = hash(id + 3.0);
		vec3 shirt = hue < 0.5 ? vec3(0.08, 0.07, 0.11) : hue < 0.68 ? vec3(0.32, 0.06, 0.08) : hue < 0.84 ? vec3(0.07, 0.12, 0.34) : vec3(0.36, 0.33, 0.3);
		float aisle = step(0.06, fract(m.x / 9.0));
		vec3 body = mix(shirt * chest, skin, head) * here;
		body = mix(body, vec3(0.07, 0.055, 0.08), smoothstep(0.5, 1.3, w));
		// Lit from the stage below, in patches: whole blocks fall into the dark.
		float patch_k = 0.25 + 0.75 * noise(m * 0.16 + song_time * 0.05);
		col = body * aisle * patch_k * (0.12 + 1.1 * wash(m) + 0.12 * energy);
		float lit = step(0.982 - 0.06 * energy, hash(id + 31.0)) * aisle;
		float twinkle = 0.55 + 0.45 * sin(song_time * (1.0 + hash(id + 8.0) * 2.0) + hash(id) * 40.0);
		float spark = lit * twinkle * (1.0 - smoothstep(0.05, 0.2 + w, length(f - vec2(0.15, 0.2))));
		col += vec3(0.85, 0.92, 1.0) * spark * 2.2;
		// A rail and a strip of light under each tier.
		float tier = fract(m.y / 4.4);
		col = mix(col, vec3(0.02), step(tier, 0.07));
		col += mix(light_a, light_b, c.x) * smoothstep(0.02, 0.0, abs(tier - 0.075)) * (0.16 + 0.2 * energy);
	} else if (kind == 6) {
		// A theater's side wall: deep red damask over a dark rail.
		vec2 g = m / vec2(1.1, 1.5);
		g.x += 0.5 * mod(floor(g.y), 2.0);
		vec2 f = abs(fract(g) - 0.5);
		float leaf = smoothstep(0.5, 0.42, f.x * 1.5 + f.y) * smoothstep(0.16, 0.24, f.x * 1.5 + f.y);
		vec3 paper = mix(vec3(0.16, 0.025, 0.035), vec3(0.3, 0.09, 0.05), leaf * 0.7);
		paper = mix(paper, vec3(0.1, 0.05, 0.025), step(m.y, 1.8));
		col = paper * (wash(m) * 1.1 + 0.16);
	} else if (kind == 4) {
		// A clear night over the stadium, its own glow along the bottom.
		vec2 g = m / 1.1;
		vec2 id = floor(g);
		vec2 f = fract(g) - vec2(hash(id + 1.0), hash(id + 2.0));
		float star = step(0.8, hash(id + 4.0)) * exp(-dot(f, f) * 320.0) * (0.4 + 0.6 * hash(id + 6.0));
		star *= 0.7 + 0.3 * sin(song_time * 0.8 + hash(id) * 30.0);
		vec3 sky = mix(vec3(0.05, 0.02, 0.075), vec3(0.004, 0.006, 0.02), smoothstep(0.0, 0.55, c.y));
		sky += (light_a * 0.05 + light_b * 0.03) * exp(-c.y * 5.0) * (0.7 + 0.5 * energy);
		col = sky + vec3(0.8, 0.88, 1.0) * star;
	}

	ALBEDO = col;
}
