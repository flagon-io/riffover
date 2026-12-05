// A meter built into the highway's raised edge (StageScene.Rails.cs), ported to the website in
// web/components/stage/shaders.ts (railFragment). One draw per rail: the segments, their fill, the
// flash of a segment just earned and the hot glow are all drawn here from uniforms, so a frame costs
// a few uniform writes and nothing else.
//
// The rail is a box along z: its top face carries the segments in Riffover's cut (top-left and
// bottom-right corners cut off), lit from the strike line up. Its cap is rail_cap.gdshader.
shader_type spatial;
render_mode unshaded, cull_back, depth_draw_opaque, shadows_disabled;

uniform vec3 size = vec3(0.18, 0.06, 6.0); // the box, world units
uniform float inner = 1.0;           // which side faces the lanes: +1 the +x face (the left rail), -1 the -x face
uniform float seg_start = 0.0;       // world units from the near end where the segments begin (under the cap, before them, plain)

uniform int segments = 10;
uniform float fill;                  // 0..1: how much of the rail is lit, from the strike line up
uniform vec3 lit_color = vec3(1.0);  // linear, above 1 to bloom
uniform float pulse = 1.0;           // scales the lit segments (danger and ready pulse here)
uniform float zone = 0.0;            // 0..1: the bottom of the rail marked as a zone (the crowd's danger zone)
uniform vec3 zone_color = vec3(0.0);
uniform float mark = -1.0;           // 0..1: a notch across the rail (Surge's half-way); < 0 for none
uniform vec3 mark_color = vec3(1.0);
uniform float flash_lo;              // the stretch of the rail just earned (0..1), lit brighter while flash > 0
uniform float flash_hi;
uniform float flash;
uniform float hot;                   // 0..1: the whole rail runs hot (Surge on)
uniform vec3 hot_color = vec3(0.3, 0.8, 1.6);
uniform float rail_time;

varying vec3 local;
varying vec3 nrm;

void vertex() {
	local = VERTEX;
	nrm = NORMAL;
}

const float SQ2 = 1.41421356;
const vec3 METAL = vec3(0.04, 0.036, 0.05);
const vec3 SOCKET = vec3(0.055, 0.05, 0.068);

// Signed distance inside a w x h rect (x right, y up) with its top-left and bottom-right corners cut by c.
float cut_rect(vec2 p, vec2 wh, float c) {
	float d = min(min(p.x, wh.x - p.x), min(p.y, wh.y - p.y));
	d = min(d, (p.x + (wh.y - p.y) - c) / SQ2);       // top-left
	d = min(d, ((wh.x - p.x) + p.y - c) / SQ2);       // bottom-right
	return d;
}

float coverage(float d) {
	float aa = max(fwidth(d), 1e-4);
	return clamp(d / aa + 0.5, 0.0, 1.0);
}

void fragment() {
	vec3 n = nrm;
	float len = size.z - seg_start;
	float v = (size.z * 0.5 - local.z - seg_start) / len; // 0 at the strike line, 1 at the far end
	float on_rail = step(0.0, v);
	v = clamp(v, 0.0, 1.0);
	float nseg = float(segments);
	float seg_len = len / nseg;
	float s = v * nseg;
	float idx = min(floor(s), nseg - 1.0);
	float lit = clamp(fill * nseg - idx, 0.0, 1.0);
	float pos = (idx + 0.5) / nseg;
	float earned = flash * step(flash_lo * nseg - 0.001, idx) * step(idx, flash_hi * nseg - 0.001);

	// The rail's body: dark metal, running hot with Surge (a slow wave toward the strike line as it drains).
	float wave = 0.5 + 0.5 * sin(v * 18.0 + rail_time * 7.0);
	vec3 body = METAL + hot_color * hot * (0.22 + 0.2 * wave);

	vec3 seg_col = lit_color * (0.82 + 0.36 * pos) * pulse;
	vec3 socket = mix(SOCKET, zone_color, step(pos, zone));
	vec3 cell = mix(socket, seg_col, lit);
	cell += (lit_color * 0.9 + vec3(0.35)) * earned * max(lit, 0.35);
	cell += hot_color * hot * 0.18 * (1.0 - lit);

	vec3 col = body;
	if (n.y > 0.5) {
		// Top face: the segments, each in the cut.
		float inset = 0.026;
		float gap = min(0.07, seg_len * 0.22);
		vec2 wh = vec2(size.x - inset * 2.0, seg_len - gap);
		vec2 p = vec2(local.x + size.x * 0.5 - inset, (s - idx) * seg_len - gap * 0.5);
		float c = min(wh.x * 0.32, 0.045);
		float inside = coverage(cut_rect(p, wh, c)) * on_rail;
		col = mix(body, cell, inside);

		// The notch: a bright bar across the rail in the gap nearest the mark.
		if (mark >= 0.0) {
			float dm = abs(v - mark) * len;
			float notch = 1.0 - smoothstep(gap * 0.18, gap * 0.42, dm);
			col = mix(col, mark_color, notch);
		}
	} else if (n.x * inner > 0.5) {
		// The inner face, toward the lanes: a thin edge light along its top where the rail is lit,
		// so the meter still reads when the rail is seen almost edge-on.
		float edge = smoothstep(size.y * 0.1, size.y * 0.45, local.y);
		col = body + (seg_col * lit * 0.55 + (lit_color * 0.6 + vec3(0.3)) * earned * 0.5) * edge * on_rail;
	}

	ALBEDO = col;
}
