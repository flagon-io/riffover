// The band's rig and behaviour, shared by band.gdshader and band_outline.gdshader. Same maths as
// web/components/stage/crowd-glsl.ts (generated from this file): keep them matching.
//
// The members are crowd figures (see crowd_rig.gdshaderinc for the mesh attributes) with a guitar
// (part 13) and drumsticks (part 14); the static props (riser, kit, mic stand, amps) are rig 4, in
// world space. INSTANCE_CUSTOM is the crowd's packing with z = role | member index << 3.

uniform vec3 palette[46];
uniform vec3 band_palette[9];
uniform float beat;      // beats since the song's first beat
uniform float energy;    // the room's energy (the player's performance, eased), 0..1
uniform float anim = 1.0; // 0: hold the pose (LOW), 1: play
uniform float burst_age = 100.0; // seconds since the last big moment (Surge, a streak, the end)

const float SHOULDER_Y = 1.375;
const float SHOULDER_K = 0.47;
const float BASE_SW = 0.45;
const float ELBOW_Y = -0.29;
const vec3 NECK = vec3(0.0, 1.53, 0.0);
const float PI_ = 3.14159265;
const float NECK_ANGLE = 0.45;
const float DRUMMER_SIT = 0.42;

// Arm poses (rx, rz, bend, twist) for the right arm; BandModel.cs has the same numbers.
const vec4 STRUM = vec4(0.284, 0.320, 1.154, 1.071);
const vec4 STRUM_UP = vec4(0.281, 0.420, 1.496, 0.925);
const vec4 FRET_LEFT = vec4(-0.125, -0.365, 1.851, 0.553);
const vec4 DRUM_DOWN = vec4(0.332, 0.324, 1.042, 0.695);
const vec4 DRUM_UP = vec4(0.302, 0.502, 1.884, 0.478);
const vec4 CRASH = vec4(0.615, 0.506, 1.347, 0.260);
const vec4 MIC = vec4(1.058, -0.033, 1.966, 0.708);
const vec4 HANG = vec4(0.0, 0.1, 0.28, 0.0);
// A fist up with the elbow bent: upper arm up and a little forward, forearm upright. Never a
// straight arm reaching forward.
const vec4 FIST_UP = vec4(2.2, 0.3, 1.0, 0.0);

mat3 rot_x(float a) { float c = cos(a), s = sin(a); return mat3(vec3(1.0, 0.0, 0.0), vec3(0.0, c, s), vec3(0.0, -s, c)); }
mat3 rot_y(float a) { float c = cos(a), s = sin(a); return mat3(vec3(c, 0.0, -s), vec3(0.0, 1.0, 0.0), vec3(s, 0.0, c)); }
mat3 rot_z(float a) { float c = cos(a), s = sin(a); return mat3(vec3(c, s, 0.0), vec3(-s, c, 0.0), vec3(0.0, 0.0, 1.0)); }

#include "res://assets/shaders/figure_legs.gdshaderinc"

vec4 mirror_pose(vec4 p) { return vec4(p.x, -p.y, p.z, -p.w); }

vec3 band_color(uint slot, uint role) {
	if (slot == 13u) return band_palette[role == 1u ? 1 : 0];
	return band_palette[min(int(slot) - 12, 8)];
}

// Moves one vertex; false if the part is hidden for this member (then v collapses).
bool band_rig(inout vec3 v, inout vec3 n, vec4 attr, vec2 deform, vec4 custom, out vec3 albedo) {
	uint slot = uint(attr.x * 255.0 + 0.5);
	uint part = uint(attr.y * 255.0 + 0.5);
	uint rig = uint(attr.z * 255.0 + 0.5);
	bool forearm = attr.w > 0.5;
	uint cx = uint(custom.x + 0.5), cy = uint(custom.y + 0.5), cz = uint(custom.z + 0.5), cw = uint(custom.w + 0.5);
	uint role = cz & 7u;
	float index = float(cz >> 3u);

	if (rig == 4u) {
		albedo = band_color(slot, role) * 0.62;
		return true;
	}

	uint mask = cy & 8191u;
	uint top = (cy >> 15u) & 3u;
	float belly = float((cy >> 17u) & 15u) / 15.0;
	float sw = 0.4 + float((cw >> 13u) & 7u) / 7.0 * 0.1;

	float e = clamp(energy, 0.0, 1.0);
	float a = anim;
	float bounce = abs(sin(PI_ * beat));
	// A big moment: each member reacts a beat apart (a jump, a lean back, both arms up).
	float age = burst_age - index * 0.08;
	float jump = age > 0.0 && age < 0.6 ? sin(PI_ * age / 0.6) * a : 0.0;
	float hype = age > 0.0 ? smoothstep(0.0, 0.15, age) * (1.0 - smoothstep(1.4, 2.2, age)) * a : 0.0;

	bool hidden = part != 255u && (part == 12u || (part < 12u && ((mask >> part) & 1u) == 0u)
		|| (part == 13u && role > 1u) || (part == 14u && role != 2u));

	if (rig == 0u && part != 13u) {
		vec2 radial = normalize(vec2(v.x, v.z / 0.62) + vec2(1e-5, 0.0));
		v.xz += vec2(radial.x, radial.y * 0.62) * (deform.x * belly + deform.y * (sw - BASE_SW));
	}
	if (part == 13u && role == 1u) {
		v += vec3(-cos(NECK_ANGLE), sin(NECK_ANGLE), 0.0) * 0.22 * deform.x; // the bass's longer neck
	}

	if (rig == 1u) {
		// Head-bob on the beat, a headbang when the room is going; the singer looks out more.
		float nod = bounce * (0.05 + 0.3 * e * e) * a * (role == 3u ? 0.5 : 1.0) + hype * (role == 3u ? -0.2 : 0.15);
		mat3 r = rot_x(-nod);
		v = r * v + NECK;
		n = r * n;
	} else if (rig >= 2u) {
		bool left = rig == 2u;
		float side = left ? -1.0 : 1.0;
		vec4 pose = HANG;
		float amt = (0.35 + 0.65 * e) * a;
		if (role <= 1u) {
			if (left) {
				pose = FRET_LEFT + vec4(sin(PI_ * beat * 0.5) * 0.05 * a, 0.0, 0.0, 0.0);
			} else {
				// Guitar strums eighths, bass plays quarters.
				float s = 0.5 + 0.5 * cos(2.0 * PI_ * beat * (role == 0u ? 2.0 : 1.0));
				pose = mix(STRUM_UP, STRUM, mix(0.5, s, amt));
				pose = mix(pose, FIST_UP, hype * 0.85); // the strumming hand up on a big moment
			}
		} else if (role == 2u) {
			// Right hand on eighths (hats, ride), left on the backbeat (snare); the stick snaps down
			// on the hit and lifts for the next. Both crash on a big moment.
			float ph = left ? fract((beat - 1.0) * 0.5) * 2.0 : fract(beat * 2.0);
			float h = exp(-ph * 7.0);
			pose = mix(mix(DRUM_DOWN, DRUM_UP, 0.4), mix(DRUM_UP, DRUM_DOWN, h), amt);
			float crash = hype * (0.5 + 0.5 * sin(beat * PI_ * 4.0));
			pose = mix(pose, CRASH, crash);
			if (left) {
				pose = mirror_pose(pose);
			}
		} else {
			if (left) {
				// A fist up with the room: short bent-elbow pumps on the beat, higher on a big moment.
				float up = max(smoothstep(0.55, 0.8, e) * a, hype);
				float punch = pow(max(0.0, cos(2.0 * PI_ * (beat - 0.1))), 3.0) * up;
				pose = mix(vec4(0.15, 0.15, 0.5, 0.0), FIST_UP + vec4(0.16 * punch + 0.25 * hype, 0.0, -0.06 * punch - 0.2 * hype, 0.0), up);
				pose = mirror_pose(pose);
			} else {
				pose = MIC;
			}
		}
		if (forearm) {
			mat3 b = rot_x(pose.z);
			v = b * (v - vec3(0.0, ELBOW_Y, 0.0)) + vec3(0.0, ELBOW_Y, 0.0);
			n = b * n;
		}
		mat3 r = rot_x(pose.x) * rot_z(pose.y) * rot_y(pose.w);
		v = r * v + vec3(side * sw * SHOULDER_K, SHOULDER_Y, 0.0);
		n = r * n;
	}

	// The whole member: knees bending on the beat, jumps, guitarists lean back on a big moment.
	float y = 0.0;
	float lean = 0.0;
	if (role == 2u) {
		y = -DRUMMER_SIT;
	} else {
		float p = fract(beat);
		float dip = bounce_dip(p);
		float drop = dip * (0.02 + 0.06 * e) * a + (age > -0.2 && age < 0.05 ? 0.08 * a : 0.0);
		bool leg = rig == 0u && v.y < HIP_Y && (slot == 4u || slot == 5u);
		v = pose_legs(v, n, leg, knee_angle(drop), mix(1.0, bounce_stretch(p, dip), e * a));
		y += jump * 0.32;
		lean = role <= 1u ? hype * 0.28 - bounce * 0.06 * e * a : -bounce * 0.03 * e * a;
	}
	vec3 hip = vec3(0.0, 0.9, 0.0);
	mat3 l = rot_x(lean);
	v = l * (v - hip) + hip + vec3(0.0, y, 0.0);
	n = l * n;

	if (hidden) {
		v = vec3(0.0);
	}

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
	albedo = (slot >= 13u ? band_color(slot, role) : palette[idx]) * 0.62;
	return !hidden;
}
