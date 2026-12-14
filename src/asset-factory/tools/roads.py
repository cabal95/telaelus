"""Road cells to quarter pieces: the rule the game's RoadViews uses, for models and scenes built here.

A road is a set of paved cells (x, z). Each cell is drawn as four quarter pieces, each picked from
the cells beside its two outer edges and the one diagonal to it, and turned to fit. The pieces are
authored for the North-West quarter (outer edges North and West); a yaw of +90 degrees turns North
to West, as Godot's rotation about Y does.
"""

# Each quarter: its center within the cell, its yaw, and its first outer edge, second outer edge,
# and diagonal as cell steps. The first edge is the authored North, the second the authored West.
QUARTERS = (
    ((0.25, 0.25), 0, (0, -1), (-1, 0), (-1, -1)),     # North-West
    ((0.75, 0.25), 270, (1, 0), (0, -1), (1, -1)),     # North-East
    ((0.75, 0.75), 180, (0, 1), (1, 0), (1, 1)),       # South-East
    ((0.25, 0.75), 90, (-1, 0), (0, 1), (-1, 1)),      # South-West
)


def quarter_pieces(cells):
    """Yield (piece, x, z, yaw degrees) for every quarter of every road cell, x and z the quarter's center."""
    cells = set(cells)
    for cx, cz in sorted(cells, key=lambda c: (c[1], c[0])):
        for (ox, oz), yaw, first, second, diag in QUARTERS:
            a = (cx + first[0], cz + first[1]) in cells
            b = (cx + second[0], cz + second[1]) in cells
            d = (cx + diag[0], cz + diag[1]) in cells
            if a and b:
                piece, turn = ("road_quarter_open", 0) if d else ("road_quarter_inner", yaw)
            elif a:
                piece, turn = "road_quarter_edge", yaw + 90    # the verge along the second edge
            elif b:
                piece, turn = "road_quarter_edge", yaw         # the verge along the first edge
            else:
                piece, turn = "road_quarter_outer", yaw
            yield piece, cx + ox, cz + oz, turn % 360
