// A gas giant's rings: a flat square in the planet's equatorial plane (the planet a unit sphere at
// the origin of the same space), cut to an annulus, banded, lit by the sun, and shadowed by the
// planet where it stands between them and the sun.
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;

uniform float inner = 1.4;
uniform float outer = 2.2;
uniform vec3 color_a : source_color = vec3(0.8, 0.75, 0.65);
uniform vec3 color_b : source_color = vec3(0.6, 0.55, 0.48);
// Toward the sun, in world space.
uniform vec3 sun_dir = vec3(1.0, 0.0, 0.0);
uniform float seed = 0.0;

varying vec3 local_pos;

void vertex()
{
	local_pos = VERTEX;
}

float hash1(float x)
{
	return fract(sin(x * 127.1 + seed * 311.7) * 43758.5453);
}

float noise1(float x)
{
	float i = floor(x);
	float f = fract(x);
	return mix(hash1(i), hash1(i + 1.0), f * f * (3.0 - 2.0 * f));
}

void fragment()
{
	float r = length(local_pos.xz);
	if (r < inner || r > outer)
	{
		discard;
	}
	float t = (r - inner) / (outer - inner);
	float density = 0.45 * noise1(t * 9.0) + 0.35 * noise1(t * 31.0) + 0.2 * noise1(t * 97.0);
	// A gap or two, and soft inner and outer edges.
	density *= smoothstep(0.0, 0.06, t) * (1.0 - smoothstep(0.9, 1.0, t));
	density *= 1.0 - 0.85 * (1.0 - smoothstep(0.0, 0.015, abs(t - (0.55 + 0.2 * hash1(7.0)))));
	vec3 sun_local = normalize((inverse(MODEL_MATRIX) * vec4(sun_dir, 0.0)).xyz);
	// The planet's shadow: does the ray from here toward the sun meet the unit sphere?
	float b = dot(local_pos, sun_local);
	float c = dot(local_pos, local_pos) - 1.0;
	float shadow = (b < 0.0 && b * b - c > 0.0) ? 0.12 : 1.0;
	vec3 color = mix(color_b, color_a, noise1(t * 53.0 + 3.0));
	ALBEDO = color * (0.25 + 0.75 * shadow);
	ALPHA = clamp(density * 1.15, 0.0, 0.9);
}
