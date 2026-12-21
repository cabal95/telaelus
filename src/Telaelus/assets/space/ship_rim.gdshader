// The rim light on AI ships (space.md, "Seeing ships"): an additive glow that brightens the faces
// turned edge-on to the camera, faint face on, so a dark hull keeps its outline against space.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_back;

uniform vec3 rim_color : source_color = vec3(0.78, 0.86, 1.0);
// How sharply the glow gathers at the outline.
uniform float sharpness = 2.0;
// The glow at the outline, and the faint glow face on.
uniform float strength = 0.75;
uniform float face_on = 0.05;

void fragment()
{
	float edge = pow(1.0 - clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0), sharpness);
	ALBEDO = rim_color * (face_on + edge * strength);
}
