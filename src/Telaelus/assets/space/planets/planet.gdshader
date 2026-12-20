// A planet's surface seen from space, with its clouds. The base map holds data, not colors
// (planet_gen.py): this shader colors it with the planet's palette (PlanetPalettes), by its kind.
// Unshaded: it lights itself from the sun's direction, so the night side stays dark whatever the
// scene's ambient fill, and the day fades into night over a band, not a hard line.
shader_type spatial;
render_mode unshaded, cull_back;

// The kinds, as PlanetKind numbers them.
const int TEMPERATE = 0;
const int BARREN = 1;
const int ICE = 2;
const int GAS_GIANT = 3;
const int MOLTEN = 4;

uniform sampler2D base_map : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D cloud_map : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform int kind = 0;
// Toward the sun, in world space.
uniform vec3 sun_dir = vec3(1.0, 0.0, 0.0);
// The kind's own level, 0 to 1 (PlanetLook.Level).
uniform float level = 0.5;
uniform float cloud_cover = 0.0;
uniform float cloud_turn = 0.0;
uniform vec3 cloud_color : source_color = vec3(1.0);
uniform float bands = 10.0;
// The palette: what each slot means depends on the kind (PlanetPalettes).
uniform vec3 c0 : source_color;
uniform vec3 c1 : source_color;
uniform vec3 c2 : source_color;
uniform vec3 c3 : source_color;
uniform vec3 c4 : source_color;
uniform vec3 c5 : source_color;
uniform vec3 c6 : source_color;
uniform vec3 atmosphere : source_color = vec3(0.4, 0.6, 1.0);
uniform float atmosphere_strength = 0.6;

varying vec3 local_pos;

void vertex()
{
	local_pos = VERTEX;
}

// The equirectangular lookup of a direction (as planet_gen.py paints: x = cos(lat) cos(lon),
// z = cos(lat) sin(lon), v from the north pole down), with derivatives taken on whichever of two
// longitudes is continuous here, so the mip level does not jump at the date line.
vec4 sample_map(sampler2D map, vec3 d, float turn)
{
	float lon = atan(d.z, d.x) + turn;
	float lat = asin(clamp(d.y, -1.0, 1.0));
	vec2 uv = vec2(lon / TAU, 0.5 - lat / PI);
	// uv.x jumps by one where atan wraps (opposite +x); fract(uv.x) jumps at +x instead.
	vec2 uv2 = vec2(fract(uv.x), uv.y);
	vec2 dx = dFdx(uv);
	vec2 dy = dFdy(uv);
	vec2 dx2 = dFdx(uv2);
	vec2 dy2 = dFdy(uv2);
	if (abs(dx2.x) + abs(dy2.x) < abs(dx.x) + abs(dy.x))
	{
		dx = dx2;
		dy = dy2;
	}
	return textureGrad(map, uv, dx, dy);
}

float hash(vec3 p)
{
	p = fract(p * 0.3183099 + 0.1);
	p *= 17.0;
	return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float value_noise(vec3 x)
{
	vec3 i = floor(x);
	vec3 f = fract(x);
	f = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y),
		f.z);
}

// Fine detail for close views, -0.5 to 0.5, faded out where a pixel already covers it.
float detail(vec3 d)
{
	float n = value_noise(d * 300.0) * 0.5 + value_noise(d * 1100.0) * 0.3 + value_noise(d * 4000.0) * 0.2;
	float footprint = length(fwidth(d));
	return (n - 0.5) * (1.0 - smoothstep(0.0004, 0.004, footprint));
}

vec3 ramp3(vec3 a, vec3 b, vec3 c, float t)
{
	return t < 0.5 ? mix(a, b, t * 2.0) : mix(b, c, t * 2.0 - 1.0);
}

void fragment()
{
	vec3 d = normalize(local_pos);
	vec4 m = sample_map(base_map, d, 0.0);
	float fine = detail(d);
	float lat = asin(clamp(d.y, -1.0, 1.0));
	vec3 color;
	vec3 glow = vec3(0.0);
	float wet = 0.0;

	if (kind == TEMPERATE)
	{
		// c0 deep sea, c1 shallow sea, c2 lush lowland, c3 dry lowland, c4 highland, c5 peak, c6 ice cap
		float sea = 0.45 + 0.3 * level;
		float h = m.r + fine * 0.03;
		if (h < sea)
		{
			color = mix(c0, c1, smoothstep(sea - 0.12, sea, h));
			wet = 1.0;
		}
		else
		{
			float t = (h - sea) / (1.0 - sea);
			vec3 low = mix(c3, c2, smoothstep(0.35, 0.65, m.g + fine * 0.2));
			color = t < 0.6 ? mix(low, c4, smoothstep(0.15, 0.6, t)) : mix(c4, c5, smoothstep(0.75, 0.98, t));
		}
		float cap = 1.12 - 0.12 * m.b - 0.05 * level;
		color = mix(color, c6, smoothstep(cap - 0.03, cap + 0.03, abs(lat) + fine * 0.05));
	}
	else if (kind == ICE)
	{
		// c0 frozen sea, c1 sea ice edge, c2 ice, c3 high ice, c4 cracks, c5 dusty patches
		float sea = 0.06 + 0.32 * (1.0 - level);
		float h = m.r + fine * 0.03;
		if (h < sea)
		{
			color = mix(c0, c1, smoothstep(sea - 0.08, sea, h));
			wet = 0.5;
		}
		else
		{
			color = mix(c2, c3, smoothstep(sea, 1.0, h));
			color = mix(color, c5, smoothstep(0.55, 0.85, m.b) * 0.5);
		}
		color = mix(color, c4, m.g * 0.85);
	}
	else if (kind == BARREN)
	{
		// c0 lowland, c1 plains, c2 highland, c3 patches, c4 crater floor, c5 crater rim
		float h = m.r + fine * 0.05;
		color = ramp3(c0, c1, c2, h);
		color = mix(color, c3, smoothstep(0.45, 0.8, m.b + fine * 0.2) * 0.55);
		float craters = 0.5 + 0.5 * level;
		color = mix(color, c4, smoothstep(0.5, 0.15, m.g) * craters);
		color = mix(color, c5, smoothstep(0.55, 0.85, m.g) * craters * 0.8);
	}
	else if (kind == MOLTEN)
	{
		// c0 dark crust, c1 high crust, c2 cooling crust, c3 lava, c4 hottest lava
		color = mix(c0, c1, m.r + fine * 0.1);
		float edge = 1.0 - (0.06 + 0.16 * level);
		float lava = smoothstep(edge - 0.03, edge + 0.03, m.g);
		float cooling = smoothstep(edge - 0.15, edge, m.g) * (1.0 - lava);
		color = mix(color, c2, cooling * 0.6);
		vec3 hot = mix(c3, c4, smoothstep(edge + 0.03, 1.0, m.g));
		color = mix(color, hot * 0.4, lava);
		glow = hot * (lava * 0.95 + m.b * 0.2 * (1.0 - lava));
	}
	else
	{
		// Gas giant. c0 to c3 band colors, c4 storm, c5 storm eye
		float t = (m.r + (m.g - 0.5) * 0.07) * bands;
		float band = floor(t);
		float f = fract(t);
		float pick = hash(vec3(band, 3.7, 1.3));
		float pick2 = hash(vec3(band, 8.1, 4.2));
		vec3 a = pick < 0.5 ? mix(c0, c1, pick * 2.0) : mix(c1, c2, pick * 2.0 - 1.0);
		vec3 b = mix(a, c3, pick2 * 0.6);
		float contrast = 0.65 + 0.35 * level;
		color = mix(mix(c1, a, contrast), mix(c1, b, contrast), smoothstep(0.3, 0.7, f));
		color *= 0.92 + 0.16 * m.g;
		color = mix(color, c4, smoothstep(0.05, 0.4, m.b));
		color = mix(color, c5, smoothstep(0.6, 0.95, m.b));
	}

	// Clouds, composited on the surface (a separate sphere this close above it would flicker in depth).
	float cloud = 0.0;
	float cloud_shadow = 0.0;
	vec3 n_world = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	float ndl = dot(n_world, sun_dir);
	if (cloud_cover > 0.0)
	{
		float threshold = 1.0 - cloud_cover;
		float c = sample_map(cloud_map, d, cloud_turn).r + fine * 0.22;
		cloud = smoothstep(threshold - 0.12, threshold + 0.3, c) * 0.88;
		// A faint shadow: the clouds looked up a little toward the sun.
		vec3 sun_local = normalize((inverse(MODEL_MATRIX) * vec4(sun_dir, 0.0)).xyz);
		float cs = sample_map(cloud_map, normalize(d + sun_local * 0.006), cloud_turn).r;
		cloud_shadow = smoothstep(threshold - 0.12, threshold + 0.3, cs) * (1.0 - cloud);
	}

	// Light: full at the sun's point, rolling off, then fading through a soft terminator to a dim night.
	float lit = smoothstep(-0.12, 0.3, ndl);
	// The night side keeps a little light (as from the stars and the ship's view), so a planet's shape still reads.
	float light = mix(0.06, 0.6 + 0.4 * max(ndl, 0.0), lit);
	color *= 1.0 - cloud_shadow * 0.35;
	color = mix(color, cloud_color, cloud);
	vec3 shaded = color * light;

	// A glint of the sun on open water.
	if (wet > 0.0)
	{
		vec3 view_world = normalize((INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz);
		vec3 halfway = normalize(sun_dir + view_world);
		shaded += vec3(1.0, 0.95, 0.85) * pow(max(dot(n_world, halfway), 0.0), 60.0) * 0.35 * wet * (1.0 - cloud) * lit;
	}

	// The atmosphere's haze over the disc, strongest toward the limb on the day side.
	float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
	shaded += atmosphere * rim * atmosphere_strength * smoothstep(-0.2, 0.4, ndl);

	// Lava glows whatever the light, dimmed under ash.
	shaded += glow * (1.0 - cloud * 0.7);
	ALBEDO = shaded;
}
