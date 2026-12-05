// The crowd's rig and behaviour, shared by crowd.gdshader (the people) and crowd_outline.gdshader
// (their ink outline). Same maths as web/components/stage/crowd-glsl.ts (generated from this file): keep them matching.
//
// Mesh (see CrowdModel.BuildFigure): COLOR = (slot, part, rig, forearm) as bytes; UV = (belly push,
// shoulder factor). Body vertices are in figure space, head vertices relative to the neck, arm
// vertices relative to the shoulder with the forearm hanging straight.
// Instance (CrowdModel.Pack): INSTANCE_CUSTOM = four exact integers of packed per-person data.

uniform vec3 palette[46];
uniform float beat;       // beats since the song's first beat (continuous)
uniform float crowd_time; // seconds
uniform float energy;     // how excited the room is (the player's performance, eased), 0..1
uniform float perf;       // the player's performance right now, 0..1
uniform float burst;      // a big moment (streak, Surge, solo, the end), easing back to 0
uniform int mode;         // 0 spreads from the front, 1 everyone together, 2 big moments
uniform float beat_len = 0.5; // seconds per beat: fast songs bounce every other beat

const float SHOULDER_Y = 1.375;
const float SHOULDER_K = 0.47;
const float BASE_SW = 0.45;
const float ELBOW_Y = -0.29;
const vec3 NECK = vec3(0.0, 1.53, 0.0);
const float HALF_W = 0.33;
const float PI_ = 3.14159265;

mat3 rot_x(float a) { float c = cos(a), s = sin(a); return mat3(vec3(1.0, 0.0, 0.0), vec3(0.0, c, s), vec3(0.0, -s, c)); }
mat3 rot_z(float a) { float c = cos(a), s = sin(a); return mat3(vec3(c, s, 0.0), vec3(-s, c, 0.0), vec3(0.0, 0.0, 1.0)); }

#include "res://assets/shaders/figure_legs.gdshaderinc"

// Moves one vertex. Returns false if the part is hidden for this person (then v collapses).
// Also gives the vertex's colour (albedo) and glow (the phone screen).
bool crowd_rig(inout vec3 v, inout vec3 n, vec4 attr, vec2 deform, vec4 custom, vec3 inst_origin, float sx,
		out vec3 albedo, out vec3 glow) {
	uint slot = uint(attr.x * 255.0 + 0.5);
	uint part = uint(attr.y * 255.0 + 0.5);
	uint rig = uint(attr.z * 255.0 + 0.5);
	bool forearm = attr.w > 0.5;

	uint cx = uint(custom.x + 0.5), cy = uint(custom.y + 0.5), cz = uint(custom.z + 0.5), cw = uint(custom.w + 0.5);
	uint mask = cy & 8191u;
	uint move = (cy >> 13u) & 3u;
	uint top = (cy >> 15u) & 3u;
	float belly = float((cy >> 17u) & 15u) / 15.0;
	float keen = float(cz & 63u) / 63.0;
	float lag = float((cz >> 6u) & 31u) / 31.0 * 0.2;
	float phone_at = float((cz >> 11u) & 63u) / 63.0;
	float fist_at = float((cz >> 17u) & 63u) / 63.0;
	float depth = float(cw & 127u) / 127.0;
	float room = float((cw >> 7u) & 63u) * 0.005;
	float sw = 0.4 + float((cw >> 13u) & 7u) / 7.0 * 0.1;

	// How much this person is into it.
	float e0 = energy;
	if (mode == 2) {
		e0 = min(0.4, e0 * 0.6) + burst * e0;
	} else {
		e0 = clamp(e0 + burst * 0.25, 0.0, 1.0);
	}
	float e = mode == 0 ? e0 * (1.0 - depth * (1.0 - e0) * 0.85) : e0;
	float want = clamp((e - (1.0 - keen) * 0.6) * 1.9, 0.0, 1.0);
	float pk = mode == 0 ? perf * (1.0 - depth * (1.0 - perf) * 0.8) : perf;
	// Narrow ramps: the room's energy moves slowly, so an arm comes up in a fraction of a second
	// as it crosses this person's threshold, and nobody hangs halfway.
	float phone_w = smoothstep(0.0, 0.006, (pk - 0.3) * 0.55 - phone_at) * step(0.3, pk);
	float up_w = smoothstep(0.0, 0.01, want * 0.7 - fist_at) * smoothstep(0.54, 0.56, want) * (1.0 - phone_w);

	// The beat, a touch late for each person; when the player is on fire, a wave across the room.
	// One bounce a beat, or every other beat when the song is fast.
	float ph = beat - lag * 0.6 - smoothstep(0.8, 0.9, perf) * (inst_origin.x + 8.0) * 0.06;
	float bp = beat_len < 0.4 ? ph * 0.5 : ph;
	float p = fract(bp);
	float dip = bounce_dip(p);
	float half_beat = sin(PI_ * ph * 0.5);
	// The head and arms follow the body a little late (overlapping action).
	float head_dip = bounce_dip(fract(bp - 0.07));

	// Hidden parts, and the phone only while filming.
	bool hidden = part != 255u && (((mask >> part) & 1u) == 0u || (part == 12u && phone_w < 0.5));

	// Body shape: belly and shoulder width (the mesh is built at BASE_SW).
	vec2 radial = normalize(vec2(v.x, v.z / 0.62) + vec2(1e-5, 0.0));
	float push = deform.x * belly + deform.y * (sw - BASE_SW);
	if (rig == 0u) {
		v.xz += vec2(radial.x, radial.y * 0.62) * push;
	}

	if (rig == 1u) {
		// Nods toward the stage on the beat (everyone but the jumpers).
		uint nod_style = ((cz >> 6u) * 2654435761u) >> 30u;
		float nod = head_dip * (move != 0u ? 0.16 * (0.3 + want) : 0.07 * want) * (nod_style == 3u ? 1.8 : 1.0);
		mat3 r = rot_x(-nod);
		v = r * v + NECK;
		n = r * n;
	} else if (rig >= 2u) {
		float side = rig == 2u ? -1.0 : 1.0;
		// Raised arms stay inside this person's slot: the narrower the gap, the straighter up.
		float spread = asin(clamp((HALF_W + room * 0.5 / sx - sw * SHOULDER_K - 0.045) / 0.575, 0.0, 1.0));
		// Each person has a style for when their arms are up (the hash of their timing bits):
		// 0 both hands up, waving left and right; 1 clapping overhead; 2 one bent-arm fist pump;
		// 3 hands down, nodding harder instead.
		uint style = ((cz >> 6u) * 2654435761u) >> 30u;
		float own = float((cz >> 11u) & 15u) / 16.0; // their own phase for the wave
		float w = style == 3u ? 0.0 : up_w;
		if (style == 2u && rig == 2u) {
			w = 0.0; // the fist pump is the right hand only
		}
		// Rest: hanging, a little out, the elbow soft.
		float rx = 0.0;
		float rz = side * 0.1;
		float bend = 0.28;
		float fold = 0.0; // the forearm folding in toward the head, across the body's plane
		if (style == 2u) {
			// A short pump with the elbow bent: upper arm up and a little forward, forearm upright,
			// the fist punching up and down with the beat. Never a locked-out arm.
			float pump = pow(max(0.0, cos(2.0 * PI_ * (fract(bp) - 0.1))), 3.0);
			rx = 2.2 + 0.16 * pump;
			rz = side * min(0.25, spread);
			bend = 0.98 - 0.06 * pump;
		} else {
			// Both arms up through the front, past vertical (a touch back, never forward), out in a V
			// as far as the slot allows, elbows bent so the hands lean in over the head.
			rx = PI_ + 0.06;
			float lean = 0.0;
			if (style == 0u) {
				// Waving: both arms lean left, then right, one sway every two beats.
				lean = sin(PI_ * (ph + own * 2.0)) * 0.32;
				fold = 0.42;
			} else {
				// Clapping: the forearms swing in until the hands meet over the head, on the beat.
				float clap = pow(max(0.0, cos(2.0 * PI_ * (fract(bp) - 0.05))), 4.0);
				fold = mix(0.6, 1.35, clap);
			}
			float out_v = min(0.28, spread);
			rz = clamp(side * out_v + lean, side > 0.0 ? -0.35 : -spread, side > 0.0 ? spread : 0.35);
			bend = 0.0;
		}
		// Blend from rest. On the way up the elbow folds hard, so the arm never passes through a
		// straight arm reaching forward; it curls up close to the body instead.
		rx = rx * w;
		rz = mix(side * 0.1, rz, w);
		bend = mix(0.28, bend, w) + sin(PI_ * w) * 1.9;
		fold = -side * fold * w;
		if (rig == 3u) {
			rz = mix(rz, 0.12, phone_w);
			rx = mix(rx, 0.55, phone_w);
			bend = mix(bend, 2.35, phone_w);
			fold = mix(fold, 0.0, phone_w);
		}
		if (forearm) {
			mat3 b = rot_x(bend) * rot_z(fold);
			v = b * (v - vec3(0.0, ELBOW_Y, 0.0)) + vec3(0.0, ELBOW_Y, 0.0);
			n = b * n;
		}
		mat3 r = rot_x(rx) * rot_z(rz);
		v = r * v + vec3(side * sw * SHOULDER_K, SHOULDER_Y, 0.0);
		n = r * n;
	}

	// Legs: everyone into it bends their knees on the beat; bouncers deepest, a few at the front
	// (and the keenest) leave the ground at peak energy. Feet stay planted, so nobody slides.
	float amp = (move == 0u ? 1.0 : 0.35) * (0.6 + 0.4 * keen) * (phone_w > 0.5 ? 0.4 : 1.0);
	float drop = dip * (0.03 + 0.08 * want) * amp * smoothstep(0.05, 0.3, want);
	float stretch = mix(1.0, bounce_stretch(p, dip), want * amp);
	bool leg = rig == 0u && v.y < HIP_Y && (slot == 4u || slot == 5u); // trousers and shoes
	v = pose_legs(v, n, leg, knee_angle(drop), stretch);
	float jumper = move == 0u && phone_w < 0.5 ? smoothstep(0.75, 0.9, want) * step(depth * 0.7 + (1.0 - keen) * 0.5, 0.45) : 0.0;
	float y = bounce_air(p) * 0.15 * jumper;
	float sway = 0.0;
	float shift = 0.0;
	if (move == 1u) {
		float max_rot = room * 0.25 / (1.9 * sx);
		sway = clamp(half_beat * 0.06 * (0.3 + want), -max_rot, max_rot);
		shift = half_beat * min(room * 0.25, 0.05) / sx;
	}
	mat3 s = rot_z(sway);
	v = s * v + vec3(shift, y, 0.0);
	n = s * n;

	if (hidden) {
		v = vec3(0.0);
	}

	// Colours: palette indices per person, resolved per slot.
	uint skin = cx & 7u, hair_c = (cx >> 3u) & 7u, top_c = (cx >> 6u) & 15u, jacket_c = (cx >> 10u) & 3u;
	uint bottom_c = (cx >> 12u) & 7u, shoe = (cx >> 15u) & 1u, beanie_c = (cx >> 16u) & 3u;
	uint idx = skin;
	if (slot == 1u) idx = 6u + hair_c;
	else if (slot == 2u) idx = 14u + top_c;
	else if (slot == 3u) idx = 26u + jacket_c;
	else if (slot == 4u) idx = 30u + bottom_c;
	else if (slot == 5u) idx = 36u + shoe;
	else if (slot == 6u) idx = 38u + beanie_c;
	else if (slot == 7u) idx = top_c == 7u ? 43u : 42u;
	else if (slot == 8u) idx = 43u;
	else if (slot == 9u) idx = top == 3u ? skin : top == 2u ? 26u + jacket_c : 14u + top_c;
	else if (slot == 10u) idx = top == 3u || top == 0u ? skin : top == 1u ? 14u + top_c : 26u + jacket_c;
	else if (slot == 11u) idx = 44u;
	else if (slot == 12u) idx = 45u;
	albedo = palette[idx] * 0.62;
	glow = vec3(0.0);
	if (slot == 12u) {
		albedo = vec3(0.0);
		glow = palette[45] * (1.5 + 0.2 * sin(crowd_time * 2.0 + inst_origin.x * 3.0));
	}
	return !hidden;
}
