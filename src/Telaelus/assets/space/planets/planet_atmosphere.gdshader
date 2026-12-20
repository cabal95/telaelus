// A planet's atmosphere: a shell a little larger than the planet, added over what is behind it,
// glowing most at its edge (where the eye looks through the most air) and on the day side.
shader_type spatial;
render_mode unshaded, blend_add, cull_back, depth_draw_never;

uniform vec3 color : source_color = vec3(0.4, 0.6, 1.0);
uniform float strength = 1.0;
// Toward the sun, in world space.
uniform vec3 sun_dir = vec3(1.0, 0.0, 0.0);
// How far the shell's edge sits above the planet's, as a fraction of the shell (sets the glow's falloff).
uniform float thickness = 0.025;

void fragment()
{
	float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	// Toward the shell's edge the glow rises; past the planet's limb it fades out into space.
	float edge = 1.0 - facing;
	float limb = sqrt(1.0 - pow(1.0 - thickness, 2.0));
	float inside = smoothstep(0.0, 1.0, edge / max(1.0 - limb, 0.001));
	float glow = pow(edge, 2.5) * (1.0 - smoothstep(0.85, 1.0, edge)) + 0.15 * inside * (1.0 - edge);
	vec3 n_world = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	float day = smoothstep(-0.3, 0.35, dot(n_world, sun_dir));
	ALBEDO = color * glow * day * strength;
}
