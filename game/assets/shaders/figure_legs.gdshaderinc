// Knees for the crowd and band figures (included by crowd_rig and band_rig, after rot_x).
// Same as web/components/stage/crowd-glsl.ts (generated from this file): keep them matching.
//
// A bounce is the knees bending and the hips dropping, then the legs pushing back up: the feet stay
// planted, the shins tip forward from the ankles, the thighs lean back from the knees, and the
// body above the hips rides on top (stretched a touch on the way up, squashed on the way down).

const float HIP_Y = 0.86;
const float KNEE_Y = 0.47;
const float ANKLE_Y = 0.09;

// The knee angle for a hip drop of h (shin 0.38, thigh 0.39, kept above the feet).
float knee_angle(float h) {
	return acos(clamp((HIP_Y - ANKLE_Y - h) / (HIP_Y - ANKLE_Y), -1.0, 1.0));
}

// leg: a leg vertex (body rig, below the hips). a: the knee angle. s: stretch above the hips.
vec3 pose_legs(vec3 v, inout vec3 n, bool leg, float a, float s) {
	vec3 ankle = vec3(0.0, ANKLE_Y, 0.0);
	mat3 shin = rot_x(-a); // the knee goes forward (-Z, the way the figure faces)
	mat3 thigh = rot_x(a);
	vec3 knee = ankle + shin * vec3(0.0, KNEE_Y - ANKLE_Y, 0.0);
	vec3 hip = knee + thigh * vec3(0.0, HIP_Y - KNEE_Y, 0.0);
	if (leg) {
		if (v.y < ANKLE_Y) {
			return v; // feet planted
		}
		if (v.y < KNEE_Y + 0.001) {
			n = shin * n;
			return ankle + shin * (v - ankle);
		}
		n = thigh * n;
		return knee + thigh * (v - vec3(0.0, KNEE_Y, 0.0));
	}
	vec3 d = v - vec3(0.0, HIP_Y, 0.0);
	d.y *= s;
	return hip + d;
}

// The shape of one bounce over a beat (p = 0 on the beat): the knees bend into the beat with a soft
// landing, push up fast just after it, then hang extended until the next. 1 = deepest.
float bounce_dip(float p) {
	return p < 0.2 ? 1.0 - smoothstep(0.02, 0.2, p) : smoothstep(0.68, 1.0, p);
}

// Stretch on the push up, squash at the bottom (1 = none).
float bounce_stretch(float p, float dip) {
	return 1.0 + 0.035 * (smoothstep(0.02, 0.12, p) - smoothstep(0.12, 0.36, p)) - 0.03 * dip;
}

// Off the ground: a jump launched by the push, a hang at the top, down before the next dip. 0..1.
float bounce_air(float p) {
	// max: sin(pi) in float comes out a hair below 0, and pow of a negative is NaN on many GPUs (phones),
	// which dropped the jumpers out of the picture for the last third of every beat.
	return pow(max(0.0, sin(3.14159265 * clamp((p - 0.06) / 0.62, 0.0, 1.0))), 0.7);
}
