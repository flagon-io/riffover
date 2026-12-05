// The cap of a highway meter (StageScene.Rails.cs): a small upright tile at the strike-line end of a
// rail, in Riffover's cut with its chip, showing the meter's icon (0: the crowd, 1: Surge's bolt).
// Ported to the website in web/components/stage/shaders.ts (railCapFragment).
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_opaque, shadows_disabled;

uniform vec2 size = vec2(0.28, 0.28); // the tile, world units
uniform vec3 lit_color = vec3(1.0);   // the meter's color (linear)
uniform int icon = 0;
uniform vec3 icon_color = vec3(1.0);
uniform float live;                   // 0..1: lights the chip and border in the meter's color

const float SQ2 = 1.41421356;

// Signed distance inside a w x h rect (x right, y up) with its top-left and bottom-right corners cut by c.
float cut_rect(vec2 p, vec2 wh, float c) {
	float d = min(min(p.x, wh.x - p.x), min(p.y, wh.y - p.y));
	d = min(d, (p.x + (wh.y - p.y) - c) / SQ2);
	d = min(d, ((wh.x - p.x) + p.y - c) / SQ2);
	return d;
}

float sd_circle(vec2 p, vec2 c, float r) {
	return length(p - c) - r;
}

// The crowd: three heads and shoulders, the middle one in front.
float sd_crowd(vec2 p) {
	float d = sd_circle(p, vec2(0.0, 0.2), 0.2);
	d = min(d, max(sd_circle(p, vec2(0.0, -0.42), 0.4), -p.y - 0.62));
	float side = min(sd_circle(p, vec2(-0.52, 0.28), 0.15), sd_circle(p, vec2(0.52, 0.28), 0.15));
	side = min(side, max(min(sd_circle(p, vec2(-0.55, -0.22), 0.3), sd_circle(p, vec2(0.55, -0.22), 0.3)), -p.y - 0.42));
	// A gap around the middle figure, so the three read apart.
	float halo = sd_circle(p, vec2(0.0, 0.2), 0.27);
	halo = min(halo, max(sd_circle(p, vec2(0.0, -0.42), 0.47), -p.y - 0.62));
	return min(d, max(side, -halo));
}

// Surge: a bolt.
float sd_bolt(vec2 p) {
	vec2 v[6] = { vec2(0.2, 0.82), vec2(-0.42, -0.06), vec2(-0.03, -0.06), vec2(-0.2, -0.82), vec2(0.42, 0.1), vec2(0.03, 0.1) };
	float d = dot(p - v[0], p - v[0]);
	float s = 1.0;
	for (int i = 0, j = 5; i < 6; j = i, i++) {
		vec2 e = v[j] - v[i];
		vec2 w = p - v[i];
		vec2 b = w - e * clamp(dot(w, e) / dot(e, e), 0.0, 1.0);
		d = min(d, dot(b, b));
		bvec3 c = bvec3(p.y >= v[i].y, p.y < v[j].y, e.x * w.y > e.y * w.x);
		if (all(c) || all(not(c))) {
			s *= -1.0;
		}
	}
	return s * sqrt(d);
}

float coverage(float d) {
	float aa = max(fwidth(d), 1e-4);
	return clamp(d / aa + 0.5, 0.0, 1.0);
}

void fragment() {
	// UV.y runs down the tile; p is in world units with y up.
	vec2 wh = size;
	vec2 p = vec2(UV.x, 1.0 - UV.y) * wh;
	float c = min(wh.x, wh.y) * 0.24;
	float d = cut_rect(p, wh, c);
	float inside = coverage(d);

	// The chip: the cut-off piece, echoed as a small triangle tucked into the bottom-right corner.
	float k = min(c - 0.012 * SQ2, c * 0.55);
	float chip = coverage(k - ((wh.x - p.x) + p.y)) * step(p.x, wh.x) * step(0.0, p.y);

	float border = 1.0 - coverage(d - 0.008);
	vec3 col = vec3(0.012, 0.01, 0.018);
	col = mix(col, mix(vec3(0.16), lit_color * 0.8, live), border);

	vec2 q = (p / wh * 2.0 - 1.0) * vec2(wh.x / wh.y, 1.0) * 1.45;
	float sd = icon == 0 ? sd_crowd(q) : sd_bolt(q);
	float ink = coverage(-sd * wh.y / 2.9);
	col = mix(col, icon_color, ink);

	ALBEDO = mix(col, lit_color * (0.6 + 0.6 * live), chip * live);
	ALPHA = max(inside, chip * live);
}
