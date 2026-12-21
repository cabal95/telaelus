"""Ship models: the spacecraft flown in space, authored nose toward -Z, top toward +Y, in meters.

Unlike the planet's models, a ship's origin is its center, not its base: space has no ground.
`cargo_pod` is a wrecked ship's lost cargo, floating in space. `patrol` is the AI's patrol ship and
fills its physics hull, a box 23 wide, 6 tall, and 23 long.
`scout` is the outside of the player's first ship and fills its physics hull, a box 16 wide (X),
4.5 tall (Y), and 16 long (Z) centered on the origin. Each ship's body is drawn in a smaller frame
and stretched to its hull (`stretched`); its wings reach out to the hull's sides, where its running
lights are: red on the left wingtip, green on the right, white at the tail. `scout_cockpit` is the inside view drawn
around the pilot's camera: its origin is the pilot's eye, which sits at EYE in the scout's frame.
See src/Telaelus/assets/models/ships/README.md.
"""
import math

from mesh import Materials, Mesh, box, centroid, cylinder, quad, sub

HULL = (16.0, 4.5, 16.0)  # the scout's physics hull: width, height, length
PATROL_HULL = (23.0, 6.0, 23.0)  # the patrol ship's physics hull
SCOUT_STRETCH = (1.6, 1.5, 1.6)  # the scout's body is drawn 10 m long and stretched to 16
PATROL_STRETCH = (2.875, 2.4, 2.875)  # the patrol's body is drawn 8 m long and stretched to 23
EYE = (0.0, 0.9, -4.0)  # the pilot's eye in the scout's frame (0.6 up and 2.5 forward, stretched)


def stretched(m, k):
    """The mesh with every point scaled by k (x, y, z), all positive, so each face keeps its side."""
    s = lambda p: (p[0] * k[0], p[1] * k[1], p[2] * k[2])
    m.tris = [(mt, s(a), s(b), s(c)) for mt, a, b, c in m.tris]
    return m


def running_lights(m, mat, half_width, tip_y, tip_z, tail):
    """Small glowing lights: red on the left wingtip, green on the right, white at the tail."""
    r = 0.28
    for side, colour in ((-1, "light_red"), (1, "light_green")):
        x = side * (half_width - r)
        box_q(m, mat(colour), x - r, tip_y - r, tip_z - r, x + r, tip_y + r, tip_z + r)
    x, y, z = tail
    box_q(m, mat("light_white"), x - r, y - r, z - r, x + r, y + r, z + r)


# ---------------------------------------------------------------- shapes
def loft(m, rings, pick, cap_start=True, cap_end=True):
    """Skins a run of rings (each a list of points, the same count) into a closed tube. `pick(outward)`
    chooses each face's material from the direction it faces."""
    centres = [centroid(*r) for r in rings]
    for k in range(len(rings) - 1):
        a, b = rings[k], rings[k + 1]
        mid = centroid(centres[k], centres[k + 1])
        for i in range(len(a)):
            j = (i + 1) % len(a)
            out = sub(centroid(a[i], a[j], b[j], b[i]), mid)
            quad(m, pick(out), a[i], a[j], b[j], b[i], out)
    for ring, centre, on, sign in ((rings[0], centres[0], cap_start, -1), (rings[-1], centres[-1], cap_end, 1)):
        if not on:
            continue
        axis = sub(centres[-1], centres[0])
        out = tuple(sign * c for c in axis)
        for i in range(len(ring)):
            m.tri(pick(out), centre, ring[i], ring[(i + 1) % len(ring)], outward=out)


def hull_ring(z, c, w, h):
    """A chamfered-box cross section at z: center height c, half width w, half height h."""
    return [(0.6 * w, c + h, z), (w, c + 0.4 * h, z), (w, c - 0.4 * h, z), (0.6 * w, c - h, z),
            (-0.6 * w, c - h, z), (-w, c - 0.4 * h, z), (-w, c + 0.4 * h, z), (-0.6 * w, c + h, z)]


def dome_ring(z, b, w, h):
    """An arch cross section at z standing on height b: half width w, rising h above b."""
    return [(-w, b, z), (-0.8 * w, b + 0.6 * h, z), (-0.35 * w, b + h, z),
            (0.35 * w, b + h, z), (0.8 * w, b + 0.6 * h, z), (w, b, z)]


def circle_ring(x, y, z, r, segs=8):
    return [(x + r * math.cos(2 * math.pi * (i + 0.5) / segs), y + r * math.sin(2 * math.pi * (i + 0.5) / segs), z)
            for i in range(segs)]


def beam(m, mat, points, r):
    """A square beam along a polyline, one straight piece per segment, a cube at each joint."""
    for a, b in zip(points, points[1:]):
        cylinder(m, mat, a, b, r, segs=4)
    for p in points[1:-1]:
        cylinder(m, mat, (p[0], p[1] - r, p[2]), (p[0], p[1] + r, p[2]), r * 1.3, segs=4)


# ---------------------------------------------------------------- the scout
def scout():
    """A small, sturdy craft: a light fuselage tapering to the nose, a glass canopy bubble around
    the pilot's eye, two stubby wings carrying engine pods, and the pods' glowing nozzles at the
    back. The hull is `hull` (`hull_dark` underneath), the accent `band_blue`."""
    m, mat = Mesh(), Materials()

    def skin(light, dark):
        return lambda out: mat(dark) if out[1] < -0.35 * math.hypot(out[0], out[2]) else mat(light)

    # fuselage: (z, center height, half width, half height), nose at -Z
    stations = [(-5.0, 0.0, 0.12, 0.08), (-4.2, -0.05, 0.6, 0.35), (-3.4, -0.1, 0.95, 0.5),
                (-2.2, -0.1, 1.15, 0.6), (-0.6, 0.0, 1.2, 0.85), (2.6, 0.05, 1.15, 0.85),
                (4.5, 0.05, 1.0, 0.72)]
    loft(m, [hull_ring(*s) for s in stations], skin("hull", "hull_dark"))
    # a dark back plate with a blue rim
    loft(m, [hull_ring(4.5, 0.05, 0.98, 0.7), hull_ring(4.62, 0.05, 0.86, 0.6)], lambda o: mat("band_blue"),
         cap_start=False)
    loft(m, [hull_ring(4.62, 0.05, 0.86, 0.6), hull_ring(4.64, 0.05, 0.7, 0.48)], lambda o: mat("panel_dark"),
         cap_start=False)
    # canopy bubble around the eye, sunk a little into the fuselage
    canopy = [(-3.75, 0.28, 0.35, 0.05), (-3.25, 0.3, 0.68, 0.48), (-2.5, 0.38, 0.82, 0.78),
              (-1.6, 0.45, 0.8, 0.68), (-0.9, 0.62, 0.62, 0.32)]
    loft(m, [dome_ring(*c) for c in canopy], lambda o: mat("glass"))
    # canopy frame: a dark hoop across the middle and a rear fairing into the spine
    loft(m, [dome_ring(-2.15, 0.37, 0.84, 0.77), dome_ring(-1.95, 0.39, 0.84, 0.76)], lambda o: mat("panel_dark"))
    spine = [(-1.0, 0.6, 0.64, 0.34), (0.6, 0.8, 0.5, 0.3), (3.4, 0.85, 0.35, 0.18), (4.4, 0.8, 0.2, 0.06)]
    loft(m, [dome_ring(*s) for s in spine], skin("hull", "hull_dark"))
    # a short blue fin on the spine
    fin = [(-0.03, 0.95, 2.0), (0.03, 0.95, 2.0), (0.03, 0.95, 4.1), (-0.03, 0.95, 4.1)]
    top = [(-0.03, 1.45, 3.5), (0.03, 1.45, 3.5), (0.03, 1.45, 4.3), (-0.03, 1.45, 4.3)]
    loft(m, [fin, top], lambda o: mat("band_blue"))
    # blue nose band
    loft(m, [hull_ring(-4.25, -0.05, 0.58, 0.34), hull_ring(-4.0, -0.06, 0.7, 0.4)], lambda o: mat("band_blue"),
         cap_start=False, cap_end=False)

    # stubby wings, swept, out to the pods
    for side in (-1, 1):
        def wing_ring(x, zf, zb, t, s=side):
            y = -0.25
            return [(s * x, y + t, zf), (s * x, y + t, zb), (s * x, y - t, zb), (s * x, y - t, zf)]
        loft(m, [wing_ring(1.0, -0.2, 3.4, 0.14), wing_ring(2.2, 1.0, 3.6, 0.09)], skin("hull", "hull_dark"))
        # the outer wing past the pod, swept back to the tip, a blue band at its end
        loft(m, [wing_ring(2.2, 1.0, 3.6, 0.09), wing_ring(4.55, 2.3, 3.75, 0.06)], skin("hull", "hull_dark"))
        loft(m, [wing_ring(4.55, 2.3, 3.75, 0.06), wing_ring(4.98, 2.55, 3.8, 0.05)], lambda o: mat("band_blue"))

        # engine pod along Z, tipped by a blue nose cone, ending in a glowing nozzle at +Z
        px, py = side * 2.4, -0.25
        pod = [circle_ring(px, py, z, r) for z, r in ((0.3, 0.42), (1.0, 0.5), (3.9, 0.5), (4.3, 0.44))]
        loft(m, pod, skin("hull", "hull_dark"), cap_start=False, cap_end=False)
        cone = [circle_ring(px, py, z, r) for z, r in ((-0.5, 0.08), (0.0, 0.32), (0.3, 0.42))]
        loft(m, cone, lambda o: mat("band_blue"), cap_end=False)
        nozzle = [circle_ring(px, py, z, r) for z, r in ((4.3, 0.44), (4.95, 0.47), (4.95, 0.39), (4.82, 0.37))]
        loft(m, nozzle, lambda o: mat("nozzle"), cap_start=False, cap_end=False)
        glow = [circle_ring(px, py, z, r) for z, r in ((4.82, 0.37), (4.84, 0.37))]
        loft(m, glow, lambda o: mat("nozzle_hot"), cap_start=False)
        # a blue stripe round the pod
        stripe = [circle_ring(px, py, z, r) for z, r in ((1.4, 0.51), (1.7, 0.51))]
        loft(m, stripe, lambda o: mat("band_blue"), cap_start=False, cap_end=False)
    # landing skids: two legs each side down to a rail under the fuselage
    for side in (-1, 1):
        x = side * 0.85
        for z in (-2.0, 1.8):
            beam(m, mat("metal_dark"), [(x * 0.9, -0.6, z), (x, -1.25, z)], 0.07)
        loft(m, [[(x - 0.1, -1.22, -2.7), (x + 0.1, -1.22, -2.7), (x + 0.1, -1.36, -2.5), (x - 0.1, -1.36, -2.5)],
                 [(x - 0.1, -1.22, 2.4), (x + 0.1, -1.22, 2.4), (x + 0.1, -1.36, 2.4), (x - 0.1, -1.36, 2.4)]],
             lambda o: mat("metal_dark"))
    stretched(m, SCOUT_STRETCH)
    running_lights(m, mat, HULL[0] / 2, -0.25 * SCOUT_STRETCH[1], 2.9 * SCOUT_STRETCH[2],
                   (0.0, 1.45 * SCOUT_STRETCH[1] - 0.3, 4.3 * SCOUT_STRETCH[2] - 0.3))
    return m, mat.mats


# ---------------------------------------------------------------- the cockpit
def scout_cockpit():
    """The pilot's view, drawn around the eye (the origin), facing -Z: a console below the view
    with dark screen panels, two canopy struts arching over the head, a rim along each side, and
    the seat's back and headrest behind. The view ahead stays open (see view_blockers)."""
    m, mat = Mesh(), Materials()
    # console: a slab whose top tilts toward the pilot, near edge low, far edge high
    xn, xf = 0.62, 0.8
    near_top, far_top, bottom = -0.32, -0.2, -0.55
    zn, zf = -0.6, -1.0
    ring_near = [(-xn, bottom, zn), (xn, bottom, zn), (xn, near_top, zn), (-xn, near_top, zn)]
    ring_far = [(-xf, bottom, zf), (xf, bottom, zf), (xf, far_top, zf), (-xf, far_top, zf)]
    loft(m, [ring_near, ring_far], lambda o: mat("hull_dark", 0.8) if o[1] > 0.5 else mat("hull_dark"))
    # a lip along the far edge
    box_q(m, mat("metal_dark"), -xf, far_top, zf - 0.06, xf, far_top + 0.03, zf + 0.04)

    # screens on the top face, raised a hair along its normal
    def on_top(x, t):
        z = zn + (zf - zn) * t
        y = near_top + (far_top - near_top) * t
        return (x, y + 0.006, z)

    for x0, x1, t0, t1 in ((-0.55, -0.2, 0.15, 0.85), (-0.15, 0.15, 0.25, 0.9), (0.2, 0.55, 0.15, 0.85)):
        quad(m, mat("panel_dark"), on_top(x0, t0), on_top(x1, t0), on_top(x1, t1), on_top(x0, t1), (0, 1, 0.3))
        # a glowing readout band in each screen
        a, b = t0 + 0.15, t0 + 0.32
        quad(m, mat("screen"), lift(on_top(x0 + 0.05, a)), lift(on_top(x1 - 0.05, a)), lift(on_top(x1 - 0.05, b)),
             lift(on_top(x0 + 0.05, b)), (0, 1, 0.3))
    for x in (-0.12, -0.04, 0.04, 0.12):
        p = on_top(x, 0.08)
        quad(m, mat("led"), lift(p, 0.002), lift((p[0] + 0.04, p[1], p[2]), 0.002),
             lift((p[0] + 0.04, p[1] + 0.006, p[2] - 0.02), 0.002), lift((p[0], p[1] + 0.006, p[2] - 0.02), 0.002),
             (0, 1, 0.3))

    # canopy struts: up from each side of the console, over the head, meeting behind it
    for s in (-1, 1):
        path = [(s * 0.76, -0.22, -0.95), (s * 0.8, 0.3, -0.92), (s * 0.74, 0.72, -0.72),
                (s * 0.5, 0.98, -0.4), (s * 0.18, 1.1, -0.05), (0.0, 1.12, 0.1)]
        beam(m, mat("metal_dark"), path, 0.035)
    beam(m, mat("metal_dark"), [(0.0, 1.12, 0.1), (0.0, 1.08, 0.5)], 0.035)

    # canopy rim along each side, from the console back past the seat
    for s in (-1, 1):
        x0, x1 = sorted((s * 0.8, s * 0.95))
        box(m, mat("hull_dark"), x0, -0.26, -0.95, x1, -0.16, 0.45, bottom=True, mat_top=mat("hull"))
        xi = x0 if s > 0 else x1 - 0.015
        box_q(m, mat("band_blue"), xi, -0.22, -0.95, xi + 0.015, -0.18, 0.45)

    # seat: back and headrest behind the eye, blue side bolsters on the headrest
    seat = [(-0.3, -0.62, 0.36), (0.3, -0.62, 0.36), (0.26, -0.08, 0.3), (-0.26, -0.08, 0.3)]
    seat_back = [(-0.3, -0.62, 0.5), (0.3, -0.62, 0.5), (0.26, -0.08, 0.44), (-0.26, -0.08, 0.44)]
    loft(m, [seat, seat_back], lambda o: mat("rubber"))
    box_q(m, mat("rubber_light"), -0.16, -0.04, 0.22, 0.16, 0.26, 0.38)
    for s in (-1, 1):
        x0, x1 = sorted((s * 0.16, s * 0.22))
        box_q(m, mat("band_blue"), x0, -0.02, 0.2, x1, 0.24, 0.38)
    return m, mat.mats


def box_q(m, mat, x0, y0, z0, x1, y1, z1):
    """A closed box (every face, the bottom included: the cockpit is seen from all sides)."""
    box(m, mat, x0, y0, z0, x1, y1, z1, bottom=True)


def lift(p, d=0.003):
    return (p[0], p[1] + d, p[2])


# ---------------------------------------------------------------- checks
def bounds(m):
    pts = [p for _, a, b, c in m.tris for p in (a, b, c)]
    return tuple(min(p[i] for p in pts) for i in range(3)), tuple(max(p[i] for p in pts) for i in range(3))


def view_blockers(m, steps=12):
    """Triangles that cross the pilot's clear view: the cone from the eye through the rectangle
    x -0.7..0.7, y -0.15..0.6 at z = -1. Sampled over each triangle."""
    bad = []
    for mt, a, b, c in m.tris:
        for i in range(steps + 1):
            for j in range(steps + 1 - i):
                u, v = i / steps, j / steps
                w = 1 - u - v
                p = tuple(a[k] * w + b[k] * u + c[k] * v for k in range(3))
                if p[2] < -1e-6:
                    d = -p[2]
                    if -0.7 < p[0] / d < 0.7 and -0.15 < p[1] / d < 0.6:
                        bad.append((mt, p))
                        break
            else:
                continue
            break
    return bad


def station():
    """A station in orbit, in meters, origin at its center: a white drum (radius 20, its physics
    body a sphere of 22) with blue bands and lit windows, domed ends, two long solar wings out along
    Z on trusses, and a docking arm out along -X ending in an open berth at x -63 (Station.BerthOffset),
    where the Scout rests nose toward the drum: a cradle floor, side rails with guide lights, and a
    collar where the nose meets it. Beacons on the domes."""
    m, mat = Mesh(), Materials()
    # the drum and its domed ends
    cylinder(m, mat("hull"), (0, -11, 0), (0, 11, 0), 20, segs=24, caps=False)
    for y0, y1, r0, r1 in ((11, 15, 20, 13), (15, 17, 13, 5), (-11, -15, 20, 13), (-15, -17, 13, 5)):
        segs = 24
        for k in range(segs):
            a0, a1 = 2 * math.pi * k / segs, 2 * math.pi * (k + 1) / segs
            p = [(math.cos(a0) * r0, y0, math.sin(a0) * r0), (math.cos(a1) * r0, y0, math.sin(a1) * r0),
                 (math.cos(a1) * r1, y1, math.sin(a1) * r1), (math.cos(a0) * r1, y1, math.sin(a0) * r1)]
            mid = (math.cos((a0 + a1) / 2), 0.6 if y1 > y0 else -0.6, math.sin((a0 + a1) / 2))
            quad(m, mat("hull_dark" if abs(y1) > 16 else "hull"), p[0], p[1], p[2], p[3], mid)
    for y in (17, -17):
        cylinder(m, mat("hull_dark"), (0, y, 0), (0, y + (0.5 if y > 0 else -0.5), 0), 5, segs=16)
    for y in (6, -6):
        cylinder(m, mat("band_blue"), (0, y - 0.9, 0), (0, y + 0.9, 0), 20.15, segs=24)
    # rows of lit windows around the drum
    for y in (2.5, -2.5):
        for k in range(18):
            a = 2 * math.pi * (k + 0.5) / 18
            x, z = math.cos(a) * 20.05, math.sin(a) * 20.05
            if x < -15 and abs(z) < 6:
                continue  # leave the arm's root clear
            box_q(m, mat("screen"), x - 0.6 * abs(math.sin(a)) - 0.1, y - 0.6, z - 0.6 * abs(math.cos(a)) - 0.1,
                  x + 0.6 * abs(math.sin(a)) + 0.1, y + 0.6, z + 0.6 * abs(math.cos(a)) + 0.1)
    # beacons on the domes
    for y in (17.5, -17.5):
        cylinder(m, mat("metal"), (0, y, 0), (0, y + (3 if y > 0 else -3), 0), 0.3, segs=6)
        box_q(m, mat("nozzle_hot"), -0.6, y + (3 if y > 0 else -3.8), -0.6, 0.6, y + (3.8 if y > 0 else -3), 0.6)
    # two solar wings out along +Z and -Z, each on a truss
    for side in (-1, 1):
        cylinder(m, mat("metal_dark"), (0, 0, side * 19.5), (0, 0, side * 72), 0.8, segs=8)
        for k in range(3):
            z0 = side * (26 + k * 15.5)
            z1 = side * (26 + k * 15.5 + 14)
            lo, hi = min(z0, z1), max(z0, z1)
            box_q(m, mat("metal_dark"), -9.2, -0.35, lo - 0.2, 9.2, -0.15, hi + 0.2)
            box_q(m, mat("solar"), -9, -0.15, lo, 9, 0.15, hi)
            for x in (-4.5, 0, 4.5):
                box_q(m, mat("solar_line"), x - 0.12, 0.15, lo, x + 0.12, 0.2, hi)
    # the docking arm out along -X, a truss beam with a walkway
    cylinder(m, mat("metal"), (-19.5, 0, 0), (-50, 0, 0), 1.6, segs=10)
    for x in (-24, -32, -40, -48):
        cylinder(m, mat("band_blue"), (x - 0.4, 0, 0), (x + 0.4, 0, 0), 1.7, segs=10)
    # the collar where the docked ship's nose meets the arm
    cylinder(m, mat("hull_dark"), (-50, 0, 0), (-53.5, 0, 0), 4.2, segs=16, mat_cap=mat("metal_dark"))
    cylinder(m, mat("band_yellow"), (-53.0, 0, 0), (-53.6, 0, 0), 4.3, segs=16, caps=False)
    # the berth: a cradle floor under the ship (its hull reaches 2.25 below center), two side rails
    # outside its 8 m half-span, and guide lights along both
    x0, x1 = -73.0, -53.5
    rail = 9.6
    box_q(m, mat("metal_dark"), x0, -3.2, -rail - 0.6, x1, -2.5, rail + 0.6)
    box_q(m, mat("band_yellow"), x0, -2.5, -0.25, x1, -2.45, 0.25)
    for side in (-1, 1):
        box_q(m, mat("metal"), x0, -2.5, side * rail - 0.5, x1, 2.6, side * rail + 0.5)
        for k in range(8):
            x = x0 + 1.0 + k * 2.5
            box_q(m, mat("hub_accent"), x - 0.35, 2.6, side * rail - 0.35, x + 0.35, 3.0, side * rail + 0.35)
        box_q(m, mat("hub_accent"), x0 - 0.5, -2.5, side * rail - 0.3, x0, 2.6, side * rail + 0.3)
    return m, mat.mats


def cargo_pod():
    """A wrecked ship's cargo, floating where it was lost (space.md, "Cargo pods"), in meters, origin
    at its center: a dark crate 4 x 3 x 4 with yellow hazard bands and a metal frame on its edges,
    and a glowing beacon on a short mast on top so it can be spotted."""
    m, mat = Mesh(), Materials()
    w, h, d = 2.0, 1.5, 2.0
    box_q(m, mat("hull_dark"), -w, -h, -d, w, h, d)
    # hazard bands round the middle
    for y in (-0.6, 0.6):
        box_q(m, mat("band_yellow"), -w - 0.05, y - 0.18, -d - 0.05, w + 0.05, y + 0.18, d + 0.05)
    # the frame on all twelve edges
    t = 0.18
    for sx in (-1, 1):
        for sz in (-1, 1):
            box_q(m, mat("metal"), sx * w - t, -h - t, sz * d - t, sx * w + t, h + t, sz * d + t)
    for sy in (-1, 1):
        for sz in (-1, 1):
            box_q(m, mat("metal"), -w - t, sy * h - t, sz * d - t, w + t, sy * h + t, sz * d + t)
        for sx in (-1, 1):
            box_q(m, mat("metal"), sx * w - t, sy * h - t, -d - t, sx * w + t, sy * h + t, d + t)
    # the beacon
    cylinder(m, mat("metal_dark"), (0, h, 0), (0, h + 1.2, 0), 0.15, segs=6)
    box_q(m, mat("nozzle_hot"), -0.35, h + 1.2, -0.35, 0.35, h + 1.9, 0.35)
    return m, mat.mats


def patrol():
    """The AI's patrol ship, so it reads as not-the-Scout at a glance: an angular grey wedge (flat
    faces, no curves) with a slit of a canopy, a long swept wing out to the hull's sides with red
    tips, red bands across the nose, two canted fins, and a single large engine glowing at the
    back. Nose toward -Z, inside its physics hull (PATROL_HULL)."""
    m, mat = Mesh(), Materials()

    def skin(light, dark):
        return lambda out: mat(dark) if out[1] < -0.35 * math.hypot(out[0], out[2]) else mat(light)

    def wedge_ring(z, c, w, h):
        """A diamond-ish cross section: flat top, sharp chines at the sides, a keel underneath."""
        return [(0.45 * w, c + h, z), (w, c, z), (0.3 * w, c - 0.8 * h, z),
                (-0.3 * w, c - 0.8 * h, z), (-w, c, z), (-0.45 * w, c + h, z)]

    stations = [(-4.0, -0.05, 0.08, 0.05), (-3.0, -0.05, 0.55, 0.3), (-1.5, 0.0, 0.95, 0.55),
                (0.5, 0.0, 1.1, 0.65), (2.6, 0.0, 1.0, 0.6), (3.5, 0.0, 0.85, 0.5)]
    loft(m, [wedge_ring(*s) for s in stations], skin("metal", "metal_dark"))
    # a red band across the nose
    loft(m, [wedge_ring(-2.6, -0.04, 0.7, 0.4), wedge_ring(-2.25, -0.03, 0.8, 0.45)], lambda o: mat("band_red"),
         cap_start=False, cap_end=False)
    # the canopy: a narrow dark slit on top, set forward
    slit = [(-0.3, 0.42, -2.2), (0.3, 0.42, -2.2), (0.42, 0.56, -0.6), (-0.42, 0.56, -0.6)]
    raised = [(x, y + 0.06, z) for x, y, z in slit]
    loft(m, [slit, raised], lambda o: mat("glass"))

    # swept wings from the chines, red at the tips
    for side in (-1, 1):
        def wing_ring(x, zf, zb, t, s=side):
            return [(s * x, t, zf), (s * x, t, zb), (s * x, -t, zb), (s * x, -t, zf)]
        loft(m, [wing_ring(0.9, -0.6, 2.8, 0.12), wing_ring(1.75, 0.6, 3.3, 0.08)], skin("metal", "metal_dark"))
        loft(m, [wing_ring(1.75, 0.6, 3.3, 0.08), wing_ring(3.6, 2.6, 3.75, 0.05)], skin("metal", "metal_dark"))
        loft(m, [wing_ring(3.6, 2.6, 3.75, 0.05), wing_ring(3.98, 2.95, 3.85, 0.045)], lambda o: mat("band_red"))
        # a canted fin above each wing root
        foot = [(side * 0.55, 0.55, 1.6), (side * 0.6, 0.55, 3.3), (side * 0.66, 0.5, 3.3), (side * 0.61, 0.5, 1.6)]
        tip = [(side * 0.95, 1.2, 2.7), (side * 1.0, 1.2, 3.5), (side * 1.06, 1.15, 3.5), (side * 1.01, 1.15, 2.7)]
        loft(m, [foot, tip], lambda o: mat("metal_dark"))
        loft(m, [tip, [(x, y + 0.04, z) for x, y, z in tip]], lambda o: mat("band_red"), cap_start=False)

    # one big engine at the back, its nozzle glowing
    engine = [circle_ring(0.0, 0.0, z, r, segs=8) for z, r in ((3.3, 0.62), (3.6, 0.7), (3.82, 0.66))]
    loft(m, engine, lambda o: mat("nozzle"), cap_start=False, cap_end=False)
    rim = [circle_ring(0.0, 0.0, z, r, segs=8) for z, r in ((3.82, 0.66), (3.82, 0.5))]
    loft(m, rim, lambda o: mat("nozzle"), cap_start=False, cap_end=False)
    glow = [circle_ring(0.0, 0.0, z, r, segs=8) for z, r in ((3.7, 0.5), (3.72, 0.5))]
    loft(m, glow, lambda o: mat("nozzle_hot"), cap_start=False)
    stretched(m, PATROL_STRETCH)
    running_lights(m, mat, PATROL_HULL[0] / 2, 0.0, 3.4 * PATROL_STRETCH[2],
                   (0.0, 0.75 * PATROL_STRETCH[1], 3.5 * PATROL_STRETCH[2]))
    return m, mat.mats


SHIPS = {"scout": scout, "scout_cockpit": scout_cockpit, "station": station, "cargo_pod": cargo_pod,
         "patrol": patrol}


def build_all():
    for name, fn in SHIPS.items():
        m, mats = fn()
        lo, hi = bounds(m)
        print(name, "bounds", tuple(round(v, 3) for v in lo), tuple(round(v, 3) for v in hi))
        if name == "scout":
            assert all(abs(v) <= h / 2 for v, h in zip(lo + hi, HULL + HULL)), "the scout leaves its hull"
        elif name == "patrol":
            assert all(abs(v) <= h / 2 for v, h in zip(lo + hi, PATROL_HULL + PATROL_HULL)), "the patrol leaves its hull"
        elif name in ("station", "cargo_pod"):
            pass
        else:
            reach = max(math.sqrt(sum(v * v for v in p)) for _, a, b, c in m.tris for p in (a, b, c))
            print(name, "reach", round(reach, 3))
            assert reach <= 1.45, "the cockpit reaches too far from the eye"
            assert not view_blockers(m), "the cockpit blocks the view: %s" % view_blockers(m)[:3]
        m.write("ships/" + name, mats)


if __name__ == "__main__":
    build_all()
