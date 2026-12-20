"""Planet base maps and cloud maps for planets seen from space.

Each map is equirectangular (2048 x 1024; u around the equator, v from the north pole down), painted
from 3D noise sampled on the unit sphere, so it has no seam at the date line. The maps hold data, not
colors: the game's planet shader colors them with a palette rolled per planet (PlanetLook).

  temperate, ice, barren:  R height (equalized: the fraction of the planet below a value is that
                           value, so a sea level of 0.6 drowns 60%), G a terrain mask (temperate: wet
                           against dry; ice: cracks; barren: crater rims and floors), B shaping noise
                           (for caps and color patches)
  molten:                  R crust height, G lava (equalized like height), B cracks
  gasgiant:                R the band coordinate (latitude, turbulently warped), G turbulence,
                           B storm ovals
  clouds:                  one channel, equalized, so a cover of 0.3 shows clouds where it is above 0.7

Run: src/asset-factory/.venv/Scripts/python src/asset-factory/tools/planet_gen.py
Writes src/Telaelus/assets/space/planets/*.png and previews/planets/maps.png.
"""
import os

import numpy as np
from PIL import Image

WIDTH, HEIGHT = 2048, 1024
VARIANTS = 3
CLOUD_MAPS = 3
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "..", "Telaelus", "assets", "space", "planets"))
PREVIEW = os.path.normpath(os.path.join(HERE, "..", "previews", "planets"))


def sphere_points(width=WIDTH, height=HEIGHT):
    """The unit-sphere point under each pixel's center, as three (height, width) arrays."""
    u = (np.arange(width) + 0.5) / width
    v = (np.arange(height) + 0.5) / height
    lon = u * 2 * np.pi
    lat = (0.5 - v) * np.pi
    lon, lat = np.meshgrid(lon, lat)
    x = np.cos(lat) * np.cos(lon)
    y = np.sin(lat)
    z = np.cos(lat) * np.sin(lon)
    return x, y, z, lat


class Noise:
    """Smooth 3D value noise from a hashed lattice, and fractal sums of it."""

    def __init__(self, seed):
        rng = np.random.default_rng(seed)
        self.perm = rng.permutation(256)
        self.values = rng.random(256) * 2 - 1

    def _hash(self, xi, yi, zi):
        p = self.perm
        return self.values[p[(p[(p[xi & 255] + yi) & 255] + zi) & 255]]

    def value(self, x, y, z):
        xi, yi, zi = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64), np.floor(z).astype(np.int64)
        xf, yf, zf = x - xi, y - yi, z - zi
        sx, sy, sz = (t * t * t * (t * (t * 6 - 15) + 10) for t in (xf, yf, zf))
        out = 0
        for dx in (0, 1):
            wx = sx if dx else 1 - sx
            for dy in (0, 1):
                wy = sy if dy else 1 - sy
                for dz in (0, 1):
                    wz = sz if dz else 1 - sz
                    out = out + wx * wy * wz * self._hash(xi + dx, yi + dy, zi + dz)
        return out

    def fbm(self, x, y, z, octaves=6, frequency=1.0, gain=0.5, lacunarity=2.03):
        total, amplitude, norm = 0, 1.0, 0
        for i in range(octaves):
            # Each octave is offset, so the lattices do not line up at the origin.
            o = 17.3 * (i + 1)
            total = total + amplitude * self.value(x * frequency + o, y * frequency - o, z * frequency + 0.5 * o)
            norm += amplitude
            amplitude *= gain
            frequency *= lacunarity
        return total / norm

    def ridged(self, x, y, z, octaves=5, frequency=1.0):
        total, amplitude, norm = 0, 1.0, 0
        for i in range(octaves):
            o = 31.7 * (i + 1)
            n = 1 - np.abs(self.value(x * frequency + o, y * frequency + o, z * frequency - o))
            total = total + amplitude * n * n
            norm += amplitude
            amplitude *= 0.5
            frequency *= 2.1
        return total / norm


def equalize(a):
    """Remaps values so each is the fraction of the map at or below it, weighted by area (cos of latitude)."""
    _, _, _, lat = sphere_points(a.shape[1], a.shape[0])
    weights = np.cos(lat).ravel()
    order = np.argsort(a.ravel(), kind="stable")
    cumulative = np.cumsum(weights[order])
    out = np.empty(a.size)
    out[order] = cumulative / cumulative[-1]
    return out.reshape(a.shape)


def normalize(a):
    lo, hi = np.percentile(a, 1), np.percentile(a, 99)
    return np.clip((a - lo) / (hi - lo), 0, 1)


def warp(noise, x, y, z, amount, frequency):
    """The point pushed by low-frequency noise, so shapes bend instead of blobbing."""
    wx = noise.fbm(x, y, z, 3, frequency)
    wy = noise.fbm(x + 5.2, y + 1.3, z, 3, frequency)
    wz = noise.fbm(x, y + 9.1, z + 2.8, 3, frequency)
    return x + amount * wx, y + amount * wy, z + amount * wz


def craters(rng, x, y, z, count, small, large):
    """Crater rims (bright rings) and floors (dark bowls), as one signed field: rims positive, floors negative."""
    field = np.zeros_like(x)
    for _ in range(count):
        c = rng.normal(size=3)
        c /= np.linalg.norm(c)
        radius = small * (large / small) ** (rng.random() ** 2.2)
        d = np.arccos(np.clip(x * c[0] + y * c[1] + z * c[2], -1, 1)) / radius
        bowl = np.where(d < 1, -(1 - d * d), 0)
        rim = np.exp(-((d - 1) ** 2) / 0.02)
        field += bowl * 0.7 + rim * 0.5
    return field


def temperate(seed):
    n = Noise(seed)
    x, y, z, lat = sphere_points()
    wx, wy, wz = warp(n, x, y, z, 0.45, 1.2)
    continents = n.fbm(wx, wy, wz, 7, 1.6)
    mountains = n.ridged(wx, wy, wz, 5, 3.0)
    height = continents + 0.25 * mountains * np.clip(continents + 0.1, 0, None)
    wet = n.fbm(x + 3, y, z - 7, 5, 2.4)
    shape = n.fbm(x - 11, y + 4, z, 5, 3.5)
    return equalize(height), normalize(wet), normalize(shape)


def ice(seed):
    n = Noise(seed)
    x, y, z, lat = sphere_points()
    wx, wy, wz = warp(n, x, y, z, 0.3, 1.5)
    height = n.fbm(wx, wy, wz, 6, 1.8)
    cracks = n.ridged(x * 1.0, y * 1.0, z * 1.0, 5, 4.5)
    cracks = np.clip((cracks - 0.55) / 0.45, 0, 1) ** 2
    shape = n.fbm(x + 8, y, z, 5, 2.5)
    return equalize(height), normalize(cracks), normalize(shape)


def barren(seed):
    n = Noise(seed)
    rng = np.random.default_rng(seed)
    x, y, z, lat = sphere_points()
    wx, wy, wz = warp(n, x, y, z, 0.35, 1.3)
    plains = n.fbm(wx, wy, wz, 7, 2.0)
    ridges = n.ridged(wx, wy, wz, 5, 2.6)
    pits = craters(rng, x, y, z, 160, 0.02, 0.22)
    height = plains + 0.3 * ridges + 0.12 * pits
    mask = 0.5 + 0.5 * np.tanh(pits * 1.5)
    shape = n.fbm(x - 4, y + 9, z, 5, 3.0)
    return equalize(height), mask, normalize(shape)


def molten(seed):
    n = Noise(seed)
    x, y, z, lat = sphere_points()
    wx, wy, wz = warp(n, x, y, z, 0.5, 1.4)
    crust = n.fbm(wx, wy, wz, 6, 2.0)
    rivers = n.ridged(wx * 1.3, wy * 1.3, wz * 1.3, 5, 2.2)
    lava = rivers - 0.6 * crust
    cracks = n.ridged(x + 2, y, z, 4, 6.0)
    cracks = np.clip((cracks - 0.6) / 0.4, 0, 1)
    return equalize(crust), equalize(lava), cracks


def gasgiant(seed):
    n = Noise(seed)
    rng = np.random.default_rng(seed)
    x, y, z, lat = sphere_points()
    # Turbulence stretched along the bands: sample with the vertical squeezed, so swirls run east-west.
    turbulence = n.fbm(x * 1.0, y * 4.0, z * 1.0, 6, 2.2)
    swirl = n.fbm(x * 2.5 + 3, y * 9.0, z * 2.5, 4, 2.0)
    band = (np.sin(lat) * 0.5 + 0.5) + 0.035 * turbulence + 0.02 * swirl
    storms = np.zeros_like(x)
    for _ in range(int(rng.integers(1, 4))):
        c_lat = rng.uniform(-0.6, 0.6)
        c_lon = rng.uniform(0, 2 * np.pi)
        size_lon, size_lat = rng.uniform(0.12, 0.3), rng.uniform(0.05, 0.1)
        lon = np.arctan2(z, x) % (2 * np.pi)
        d_lon = (lon - c_lon + np.pi) % (2 * np.pi) - np.pi
        d = np.sqrt((d_lon / size_lon) ** 2 + ((lat - c_lat) / size_lat) ** 2)
        storms = np.maximum(storms, np.clip(1 - d, 0, 1) ** 0.7)
    return np.clip(band, 0, 1), normalize(turbulence), storms


def clouds(seed, style):
    n = Noise(seed)
    x, y, z, lat = sphere_points()
    if style == 0:  # thin streaks
        a = n.fbm(x * 1.0, y * 2.5, z * 1.0, 7, 2.5)
    elif style == 1:  # broken patches
        wx, wy, wz = warp(n, x, y, z, 0.4, 2.0)
        a = n.fbm(wx, wy, wz, 7, 3.0)
    else:  # swirls
        wx, wy, wz = warp(n, x, y, z, 0.9, 1.6)
        wx, wy, wz = warp(n, wx, wy, wz, 0.5, 3.0)
        a = n.fbm(wx, wy, wz, 7, 2.4)
    return equalize(a)


KINDS = {
    "temperate": temperate,
    "barren": barren,
    "ice": ice,
    "molten": molten,
    "gasgiant": gasgiant,
}


def save_rgb(path, r, g, b):
    image = np.stack([r, g, b], axis=-1)
    Image.fromarray(np.round(np.clip(image, 0, 1) * 255).astype(np.uint8), "RGB").save(path)


def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(PREVIEW, exist_ok=True)
    thumbs = []
    for k, (name, paint) in enumerate(KINDS.items()):
        row = []
        for variant in range(VARIANTS):
            seed = 1000 * (k + 1) + variant
            r, g, b = paint(seed)
            path = os.path.join(OUT, f"{name}_{variant}.png")
            save_rgb(path, r, g, b)
            print("wrote", os.path.relpath(path))
            row.append(Image.open(path).resize((512, 256)))
        thumbs.append(row)
    cloud_row = []
    for style in range(CLOUD_MAPS):
        a = clouds(9000 + style, style)
        path = os.path.join(OUT, f"clouds_{style}.png")
        Image.fromarray(np.round(a * 255).astype(np.uint8), "L").save(path)
        print("wrote", os.path.relpath(path))
        cloud_row.append(Image.open(path).convert("RGB").resize((512, 256)))
    thumbs.append(cloud_row)
    sheet = Image.new("RGB", (512 * VARIANTS, 256 * len(thumbs)))
    for j, row in enumerate(thumbs):
        for i, thumb in enumerate(row):
            sheet.paste(thumb, (i * 512, j * 256))
    sheet.save(os.path.join(PREVIEW, "maps.png"))
    print("wrote", os.path.relpath(os.path.join(PREVIEW, "maps.png")))


if __name__ == "__main__":
    main()
