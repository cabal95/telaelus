"""Construction scene pieces: the foundation, scaffolding, steel frame, material piles, and the
tower crane the game lays over a building's footprint while it builds (docs/changesets
construction.md, "The construction scene").

1 unit is 1 fine cell. Every piece is a multiple of 2 cells and is placed unscaled by the rules in
src/Telaelus/assets/models/construction/README.md; construction_scene.py composes whole scenes by
the same rules for previews. Run: python construction_gen.py
"""
import math
import random

from mesh import Materials, Mesh, box, cylinder, quad

FOUNDATION_H = 0.08
LEVEL_H = 1.6
BASE_TOP = 0.4      # crane_base's top, where the first mast segment stands
MAST_H = 2.0
JIB_Y = 0.6         # the jib's attachment height above the cab's pivot
JIB_SEG = 2.0
JIB_UNDER = -0.3    # the jib's underside, relative to its attachment height (the trolley's track)
HOOK_DROP = 3.0     # cable length below the trolley

CRANE = "band_yellow"


def bar(m, mat, a, b, r):
    """A square strut from a to b, for lattice members and poles."""
    cylinder(m, mat, a, b, r, segs=4)


def foundation():
    """A 2 x 2 concrete slab, 0.08 high, with a faint seam round its top so a laid pad shows its
    tiles; a few flat darker patches break up the surface."""
    m, mat = Mesh(), Materials()
    h = FOUNDATION_H
    box(m, mat("concrete_dark"), -1, 0, -1, 1, h, 1, mat_top=mat("concrete"))
    seam, w = mat("concrete", 0.9), 0.025
    y = h + 0.002
    for x0, z0, x1, z1 in ((-1, -1, 1, -1 + w), (-1, 1 - w, 1, 1), (-1, -1 + w, -1 + w, 1 - w),
                           (1 - w, -1 + w, 1, 1 - w)):
        quad(m, seam, (x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1), (0, 1, 0))
    rnd = random.Random(7)
    for _ in range(5):
        cx, cz, r = rnd.uniform(-0.6, 0.6), rnd.uniform(-0.6, 0.6), rnd.uniform(0.08, 0.16)
        pts = [(cx + r * math.cos(a) * rnd.uniform(0.7, 1.2), y, cz + r * math.sin(a) * rnd.uniform(0.7, 1.2))
               for a in (k * math.pi / 3 for k in range(6))]
        for i in range(1, 5):
            m.tri(mat("concrete", 0.94), pts[0], pts[i], pts[i + 1], outward=(0, 1, 0))
    return m, mat.mats


# ---- Scaffolding ------------------------------------------------------------------------------

def scaffold_post():
    """A square timber pole one level tall on a small steel foot plate."""
    m, mat = Mesh(), Materials()
    box(m, mat("metal_dark"), -0.09, 0, -0.09, 0.09, 0.03, 0.09)
    box(m, mat("wood"), -0.05, 0, -0.05, 0.05, LEVEL_H, 0.05, mat_top=mat("log_end"))
    return m, mat.mats


def scaffold_bay():
    """One 2-cell side bay from x=0 to 2 along the post line z=0: ledgers near the top and middle,
    a diagonal brace, and a plank walkway at the top on brackets out to -Z (the outside), with a
    toe board on its outer edge. The posts are separate pieces."""
    m, mat = Mesh(), Materials()
    x0, x1 = 0.06, 1.94
    for y in (0.78, LEVEL_H - 0.12):
        box(m, mat("wood"), x0, y, -0.04, x1, y + 0.07, 0.04)
    bar(m, mat("wood_dark"), (x0, 0.08, 0.06), (x1, LEVEL_H - 0.14, 0.06), 0.035)
    deck = LEVEL_H - 0.05
    for x in (0.5, 1.5):
        box(m, mat("wood_dark"), x - 0.04, deck - 0.05, -0.56, x + 0.04, deck, 0.04)
        bar(m, mat("wood_dark"), (x, 1.12, -0.02), (x, deck - 0.05, -0.5), 0.03)
    planks = [(-0.56, -0.38), (-0.36, -0.2), (-0.18, -0.02)]
    for k, (z0, z1) in enumerate(planks):
        box(m, mat("plank" if k % 2 == 0 else "plank_dark"), x0, deck, z0, x1, LEVEL_H, z1)
    box(m, mat("plank_dark"), x0, LEVEL_H, -0.58, x1, LEVEL_H + 0.1, -0.54)
    return m, mat.mats


# ---- Steel frame ------------------------------------------------------------------------------

def _i_section(m, mat, x0, x1, y0, y1, half_w, flange, web):
    """An I-beam lying along X (flanges top and bottom) between x0 and x1."""
    box(m, mat, x0, y1 - flange, -half_w, x1, y1, half_w)
    box(m, mat, x0, y0, -half_w, x1, y0 + flange, half_w)
    box(m, mat, x0, y0 + flange, -web, x1, y1 - flange, web)


def frame_column():
    """A steel I-column one level tall on a base plate."""
    m, mat = Mesh(), Materials()
    box(m, mat("metal_dark"), -0.13, 0, -0.13, 0.13, 0.03, 0.13)
    s = mat("steel")
    box(m, s, -0.08, 0, -0.08, 0.08, LEVEL_H, -0.055, mat_top=mat("steel_light"))
    box(m, s, -0.08, 0, 0.055, 0.08, LEVEL_H, 0.08, mat_top=mat("steel_light"))
    box(m, s, -0.018, 0, -0.055, 0.018, LEVEL_H, 0.055, mat_top=mat("steel_light"))
    return m, mat.mats


def frame_beam():
    """A 2-cell I-beam from column face to column face along X, top flush with the level's top,
    in orange primer."""
    m, mat = Mesh(), Materials()
    _i_section(m, mat("fuel_orange"), 0.08, 1.92, LEVEL_H - 0.15, LEVEL_H, 0.065, 0.03, 0.014)
    return m, mat.mats


# ---- Material piles ---------------------------------------------------------------------------

def pile_logs():
    """Logs along X stacked five, four, three on two bearers."""
    m, mat = Mesh(), Materials()
    rnd = random.Random(11)
    for x in (-0.5, 0.5):
        box(m, mat("wood_dark"), x - 0.07, 0, -0.75, x + 0.07, 0.08, 0.75)
    r = 0.13
    for row, n in enumerate((5, 4, 3)):
        y = 0.08 + r + row * r * 1.75
        for i in range(n):
            z = (i - (n - 1) / 2) * r * 2.02
            half = rnd.uniform(0.72, 0.84)
            dx = rnd.uniform(-0.05, 0.05)
            cylinder(m, mat("bark", rnd.choice((0.92, 1.0, 1.06))), (dx - half, y, z), (dx + half, y, z), r, segs=7,
                     mat_cap=mat("log_end"))
    return m, mat.mats


def _pallet(m, mat, half, top):
    for z in (-half + 0.08, 0.0, half - 0.08):
        box(m, mat("wood_dark"), -half, 0, z - 0.07, half, top - 0.04, z + 0.07)
    n = 6
    step = 2 * half / n
    for i in range(n):
        x = -half + (i + 0.5) * step
        box(m, mat("plank" if i % 2 == 0 else "plank_dark"), x - step * 0.42, top - 0.04, -half, x + step * 0.42, top,
            half)


def pile_stone():
    """Cut stone blocks on a pallet: a full layer of nine and a part layer of four on top."""
    m, mat = Mesh(), Materials()
    top = 0.14
    _pallet(m, mat, 0.82, top)
    rnd = random.Random(5)
    s, gap = 0.46, 0.06
    for layer, cells in enumerate(([(i, j) for i in range(3) for j in range(3)], [(0, 0), (1, 0), (0, 1), (1, 1)])):
        y0 = top + layer * s
        for i, j in cells:
            x, z = (i - 1) * (s + gap), (j - 1) * (s + gap)
            key = rnd.choice(("boulder", "limestone", "boulder"))
            box(m, mat(key, 0.92), x - s / 2, y0, z - s / 2, x + s / 2, y0 + s * 0.94, z + s / 2,
                mat_top=mat(key, 1.06))
    return m, mat.mats


def pile_steel():
    """Steel I-beams along X on timber dunnage, four below and three above, beside a short stack
    of plates."""
    m, mat = Mesh(), Materials()
    for x in (-0.55, 0.55):
        box(m, mat("wood_dark"), x - 0.07, 0, -0.85, x + 0.07, 0.1, 0.15)
    beam_h, half_w = 0.2, 0.1
    y = 0.1
    for row, n in enumerate((4, 3)):
        for i in range(n):
            z = -0.35 + (i - (n - 1) / 2) * 0.24
            beam = Mesh()
            _i_section(beam, mat("steel" if (i + row) % 2 else "steel_light"), -0.85, 0.85, 0, beam_h, half_w, 0.035,
                       0.02)
            m.extend(beam.translated((0, y, z)))
        y += beam_h
        if row == 0:
            for x in (-0.55, 0.55):
                box(m, mat("wood_dark"), x - 0.06, y, -0.85, x + 0.06, y + 0.06, 0.15)
            y += 0.06
    for x in (-0.4, 0.4):
        box(m, mat("wood_dark"), x - 0.06, 0, 0.28, x + 0.06, 0.06, 0.86)
    for k in range(4):
        y0 = 0.06 + k * 0.06
        box(m, mat("steel_light" if k % 2 else "steel"), -0.72 + k * 0.02, y0, 0.3, 0.72 - k * 0.03, y0 + 0.05, 0.84)
    return m, mat.mats


# ---- Tower crane ------------------------------------------------------------------------------

def crane_base():
    """A 2 x 2 concrete footing with the mast's yellow foot frame and four anchor plates; its top
    (BASE_TOP) is where the first mast segment stands."""
    m, mat = Mesh(), Materials()
    box(m, mat("concrete_dark"), -0.95, 0, -0.95, 0.95, 0.25, 0.95, mat_top=mat("concrete"))
    box(m, mat(CRANE, 0.85), -0.66, 0.25, -0.66, 0.66, BASE_TOP, 0.66, mat_top=mat(CRANE))
    for sx in (-1, 1):
        for sz in (-1, 1):
            box(m, mat("metal_dark"), sx * 0.8 - 0.07, 0.25, sz * 0.8 - 0.07, sx * 0.8 + 0.07, 0.29, sz * 0.8 + 0.07)
    return m, mat.mats


def crane_mast():
    """One 2.0-tall lattice segment, 1.2 x 1.2: four corner chords, rings at the foot and the
    middle, and zig-zag diagonals on each face. Segments stack end to end."""
    m, mat = Mesh(), Materials()
    y = mat(CRANE)
    c, r = 0.54, 0.06
    for sx in (-1, 1):
        for sz in (-1, 1):
            box(m, y, sx * c - r, 0, sz * c - r, sx * c + r, MAST_H, sz * c + r, mat_top=mat(CRANE, 1.05))
    corners = [(-c, -c), (c, -c), (c, c), (-c, c)]
    for h in (0.0, MAST_H / 2):
        for k in range(4):
            (ax, az), (bx, bz) = corners[k], corners[(k + 1) % 4]
            box(m, mat(CRANE, 0.9), min(ax, bx) - 0.04, h, min(az, bz) - 0.04, max(ax, bx) + 0.04, h + 0.07,
                max(az, bz) + 0.04)
    for k in range(4):
        (ax, az), (bx, bz) = corners[k], corners[(k + 1) % 4]
        bar(m, mat(CRANE, 0.9), (ax, 0.07, az), (bx, MAST_H / 2, bz), 0.035)
        bar(m, mat(CRANE, 0.9), (bx, MAST_H / 2 + 0.07, bz), (ax, MAST_H - 0.04, az), 0.035)
    return m, mat.mats


def crane_cab():
    """The slewing top, pivot at its base: a turntable, a deck, the operator's cab on the +Z side,
    the counter-jib to -X with its winch and counterweight, and the tower top with pendants to the
    counter-jib's end and to the first jib segment's end. The jib attaches at (0, JIB_Y, 0)
    pointing +X."""
    m, mat = Mesh(), Materials()
    cylinder(m, mat("metal_dark"), (0, 0, 0), (0, 0.16, 0), 0.62, segs=12)
    box(m, mat(CRANE, 0.85), -0.7, 0.16, -0.66, 0.7, 0.28, 0.66, mat_top=mat(CRANE))
    # operator cab, hung off the +Z side under the jib heel
    cab_x0, cab_x1, cab_z0, cab_z1 = 0.0, 0.66, 0.66, 1.16
    box(m, mat("hull"), cab_x0, 0.0, cab_z0, cab_x1, 0.62, cab_z1, mat_top=mat(CRANE))
    box(m, mat(CRANE), cab_x0 - 0.03, 0.62, cab_z0 - 0.03, cab_x1 + 0.03, 0.68, cab_z1 + 0.03)
    g = mat("glass")
    quad(m, g, (cab_x1 + 0.002, 0.24, cab_z0 + 0.06), (cab_x1 + 0.002, 0.24, cab_z1 - 0.06),
         (cab_x1 + 0.002, 0.56, cab_z1 - 0.06), (cab_x1 + 0.002, 0.56, cab_z0 + 0.06), (1, 0, 0))
    quad(m, g, (cab_x0 + 0.06, 0.24, cab_z1 + 0.002), (cab_x1 - 0.06, 0.24, cab_z1 + 0.002),
         (cab_x1 - 0.06, 0.56, cab_z1 + 0.002), (cab_x0 + 0.06, 0.56, cab_z1 + 0.002), (0, 0, 1))
    # counter-jib: two rails at the jib's height, cross members, the winch and the counterweight
    tail = -2.5
    rail_y0, rail_y1 = JIB_Y - 0.16, JIB_Y
    for z in (-0.34, 0.34):
        box(m, mat(CRANE), tail, rail_y0, z - 0.05, 0.55, rail_y1, z + 0.05)
    for x in (-0.4, -1.1, -1.7):
        box(m, mat(CRANE, 0.9), x - 0.04, rail_y0, -0.34, x + 0.04, rail_y1 - 0.02, 0.34)
    for x in (0.4, -0.4):
        bar(m, mat(CRANE, 0.9), (x, 0.28, -0.34), (x, rail_y0, -0.34), 0.04)
        bar(m, mat(CRANE, 0.9), (x, 0.28, 0.34), (x, rail_y0, 0.34), 0.04)
    box(m, mat("metal_dark"), -1.55, rail_y1, -0.26, -0.95, rail_y1 + 0.34, 0.26, mat_top=mat("metal"))
    cylinder(m, mat("metal"), (-1.25, rail_y1 + 0.2, -0.3), (-1.25, rail_y1 + 0.2, 0.3), 0.14, segs=8)
    for k in range(3):
        y0 = 0.05 + k * 0.26
        box(m, mat("concrete_dark" if k % 2 else "concrete"), tail + 0.05, y0, -0.42, tail + 0.68, y0 + 0.25, 0.42)
    # tower top: four legs to the apex, a cap with a red light, and the pendants
    apex = (0.0, 2.3, 0.0)
    for sx in (-1, 1):
        for sz in (-1, 1):
            bar(m, mat(CRANE), (sx * 0.5, 0.28, sz * 0.5), apex, 0.05)
    box(m, mat(CRANE, 0.9), -0.1, apex[1] - 0.05, -0.1, 0.1, apex[1] + 0.1, 0.1)
    box(m, mat("band_red"), -0.04, apex[1] + 0.1, -0.04, 0.04, apex[1] + 0.18, 0.04)
    for z in (-0.34, 0.34):
        bar(m, mat("metal_dark"), (0, apex[1], 0), (tail + 0.1, rail_y1, z), 0.02)
    bar(m, mat("metal_dark"), (0, apex[1], 0), (JIB_SEG, JIB_Y - JIB_UNDER, 0), 0.02)
    return m, mat.mats


def crane_jib():
    """One 2.0-long triangular lattice jib segment along +X: two bottom chords (the trolley's
    track, underside at JIB_UNDER) and a top chord, with rungs and zig-zag diagonals. Segments
    repeat end to end."""
    m, mat = Mesh(), Materials()
    w, lo, hi, r = 0.3, JIB_UNDER, -JIB_UNDER, 0.04
    for z in (-w, w):
        box(m, mat(CRANE), 0, lo, z - r, JIB_SEG, lo + 2 * r, z + r)
    box(m, mat(CRANE), 0, hi - 2 * r, -r, JIB_SEG, hi, r, mat_top=mat(CRANE, 1.05))
    for x in (0.03, JIB_SEG / 2):
        box(m, mat(CRANE, 0.9), x - 0.03, lo, -w, x + 0.03, lo + 0.06, w)
    mid_lo, mid_hi = lo + r, hi - r
    for z in (-w, w):
        bar(m, mat(CRANE, 0.9), (0.03, mid_lo, z), (JIB_SEG / 2, mid_hi, 0), 0.03)
        bar(m, mat(CRANE, 0.9), (JIB_SEG / 2, mid_hi, 0), (JIB_SEG - 0.03, mid_lo, z), 0.03)
    return m, mat.mats


def crane_hook():
    """The trolley under the jib (origin at its top), twin cables HOOK_DROP long, and the hook
    block with its hook."""
    m, mat = Mesh(), Materials()
    box(m, mat("metal_dark"), -0.24, -0.14, -0.26, 0.24, 0.0, 0.26, mat_top=mat("metal"))
    for x in (-0.06, 0.06):
        bar(m, mat("metal_dark"), (x, -0.14, 0), (x, -HOOK_DROP, 0), 0.018)
    b0 = -HOOK_DROP
    box(m, mat(CRANE), -0.16, b0 - 0.3, -0.1, 0.16, b0, 0.1)
    box(m, mat("metal_dark"), -0.17, b0 - 0.2, -0.105, 0.17, b0 - 0.12, 0.105)
    hook = mat("metal_dark")
    bar(m, hook, (0, b0 - 0.3, 0), (0, b0 - 0.46, 0), 0.03)
    bar(m, hook, (0, b0 - 0.46, 0), (0.1, b0 - 0.52, 0), 0.03)
    bar(m, hook, (0.1, b0 - 0.52, 0), (0.14, b0 - 0.42, 0), 0.03)
    return m, mat.mats


PIECES = {"foundation": foundation,
          "scaffold_post": scaffold_post, "scaffold_bay": scaffold_bay,
          "frame_column": frame_column, "frame_beam": frame_beam,
          "pile_logs": pile_logs, "pile_stone": pile_stone, "pile_steel": pile_steel,
          "crane_base": crane_base, "crane_mast": crane_mast, "crane_cab": crane_cab, "crane_jib": crane_jib,
          "crane_hook": crane_hook}


def build_all():
    for name, fn in PIECES.items():
        m, mats = fn()
        m.write("construction/" + name, mats)


if __name__ == "__main__":
    build_all()
