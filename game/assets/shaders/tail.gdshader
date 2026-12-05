// Sustain tails: unlit instance color that blooms, plus a wave along the tail while the whammy is
// down. Custom data: x = wave amplitude (0 = straight), y = tail length in world units, z = lane.
shader_type spatial;
render_mode unshaded, fog_disabled;

void vertex() {
	float amp = INSTANCE_CUSTOM.x;
	if (amp > 0.0) {
		float along = (VERTEX.z + 0.5) * INSTANCE_CUSTOM.y; // world units from the far end
		// Pinned at the fret end so the tail stays attached; each lane out of step.
		float pin = smoothstep(0.0, 0.6, INSTANCE_CUSTOM.y - along);
		VERTEX.x += sin(along * 7.0 - TIME * 16.0 + INSTANCE_CUSTOM.z * 1.7) * amp * pin;
	}
}

void fragment() {
	ALBEDO = COLOR.rgb;
}
