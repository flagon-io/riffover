// Soft additive billboard points for sparks and haze dust (MultiMesh of quads).
// Per instance: COLOR = rgb (HDR), INSTANCE_CUSTOM.x = size in world units, .y = alpha.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, fog_disabled, shadows_disabled;

varying float alpha;
varying vec3 tint;

void vertex() {
	float size = INSTANCE_CUSTOM.x;
	alpha = INSTANCE_CUSTOM.y;
	tint = COLOR.rgb;
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0] * size, INV_VIEW_MATRIX[1] * size, INV_VIEW_MATRIX[2] * size, MODEL_MATRIX[3]);
}

void fragment() {
	float d = length(UV - 0.5);
	float a = (1.0 - smoothstep(0.1, 0.5, d)) * alpha;
	ALBEDO = tint * a * a; // a²: matches three.js AdditiveBlending
}
