using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets;
using Godot;

namespace Telaelus.Presentation;

/// <summary>
/// Roads and bridges on the map, rebuilt whenever the sim's <see cref="Simulation.RoadVersion"/>
/// changes. Each road cell is drawn as four quarter pieces, each picked from the cells beside its two
/// outer edges and the one diagonal to it (open, an edge's verge, a rounded outer corner, or an inside
/// corner's notch) and turned to fit, so roads join at any offset; bridge cells count as road. The
/// quarters are drawn with one multimesh per piece, with pebbles scattered over some cells. Each
/// bridge tile takes a deck along its span, its end tiles a ramp down to the bank, and every other
/// tile a pier.
/// </summary>
public partial class RoadViews : Node3D
{
    // Each quarter of a cell: its center in the cell, its yaw in quarter turns (each turning North to
    // West), and its first outer edge, second outer edge, and diagonal as cell steps. The pieces are
    // authored for the North-West quarter: the first edge is their North, the second their West.
    private static readonly (float X, float Z, int Turns, (int Dx, int Dz) First, (int Dx, int Dz) Second, (int Dx, int Dz) Diagonal)[] Quarters =
    {
        (0.25f, 0.25f, 0, (0, -1), (-1, 0), (-1, -1)),
        (0.75f, 0.25f, 3, (1, 0), (0, -1), (1, -1)),
        (0.75f, 0.75f, 2, (0, 1), (1, 0), (1, 1)),
        (0.25f, 0.75f, 1, (-1, 0), (0, 1), (-1, 1))
    };

    public const string Open = "infrastructure/road_quarter_open";
    public const string Edge = "infrastructure/road_quarter_edge";
    public const string Outer = "infrastructure/road_quarter_outer";
    public const string Inner = "infrastructure/road_quarter_inner";
    private const string Pebbles = "infrastructure/road_pebbles";

    // Edges in order North, East, South, West, as bridge tile steps.
    private static readonly (int Dx, int Dz)[] Edges = { (0, -2), (2, 0), (0, 2), (-2, 0) };

    private int _version = -1;

    public void Sync(Simulation sim)
    {
        if (sim.RoadVersion == _version)
        {
            return;
        }
        _version = sim.RoadVersion;
        foreach (Node child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
        var groups = new Dictionary<string, List<Transform3D>>();
        foreach ((int X, int Z) cell in sim.RoadCells)
        {
            for (int q = 0; q < Quarters.Length; q++)
            {
                (string piece, int turns) = QuarterPiece(sim, cell, q);
                var (x, z, _, _, _, _) = Quarters[q];
                AddTo(groups, piece, new Vector3(cell.X + x, 0f, cell.Z + z), turns * Mathf.Pi / 2f);
            }
            uint hash = ModelLibrary.CellHash(cell.X, cell.Z);
            if (hash % 3 == 0)
            {
                // Pebbles on about a third of the cells, each at its own spot and turn, fixed by the cell.
                float px = cell.X + 0.3f + (hash >> 4) % 40 / 100f;
                float pz = cell.Z + 0.3f + (hash >> 10) % 40 / 100f;
                AddTo(groups, Pebbles, new Vector3(px, 0f, pz), (hash >> 16) % 4 * Mathf.Pi / 2f);
            }
        }
        foreach ((string path, List<Transform3D> transforms) in groups)
        {
            (Mesh mesh, Transform3D inner) = ModelLibrary.Mesh(path);
            var multimesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = mesh,
                InstanceCount = transforms.Count
            };
            for (int i = 0; i < transforms.Count; i++)
            {
                multimesh.SetInstanceTransform(i, transforms[i] * inner);
            }
            AddChild(new MultiMeshInstance3D
            {
                Name = path.Replace('/', '_'),
                Multimesh = multimesh
            });
        }
        foreach (Bridge bridge in sim.Bridges)
        {
            AddBridge(bridge);
        }
    }

    /// <summary>
    /// The piece and quarter turns for one quarter of a road cell: open when both cells beside its outer
    /// edges and the one diagonal to it are paved, an inside corner's notch when only the diagonal is
    /// not, an edge's verge along the one side that is not, and a rounded outer corner when neither is.
    /// </summary>
    public static (string Piece, int Turns) QuarterPiece(Simulation sim, (int X, int Z) cell, int quarter)
    {
        var (_, _, turns, first, second, diagonal) = Quarters[quarter];
        bool a = sim.IsPaved(cell.X + first.Dx, cell.Z + first.Dz);
        bool b = sim.IsPaved(cell.X + second.Dx, cell.Z + second.Dz);
        if (a && b)
        {
            return sim.IsPaved(cell.X + diagonal.Dx, cell.Z + diagonal.Dz) ? (Open, 0) : (Inner, turns);
        }
        if (a)
        {
            // The verge runs along the second edge: the authored North turned one more step, to the West.
            return (Edge, (turns + 1) % 4);
        }
        return b ? (Edge, turns) : (Outer, turns);
    }

    private static void AddTo(Dictionary<string, List<Transform3D>> groups, string path, Vector3 position, float yaw)
    {
        if (!groups.TryGetValue(path, out List<Transform3D>? list))
        {
            list = new List<Transform3D>();
            groups[path] = list;
        }
        list.Add(new Transform3D(new Basis(Vector3.Up, yaw), position));
    }

    private void AddBridge(Bridge bridge)
    {
        // Decks are authored running North-South; a span along X turns a quarter.
        int along = bridge.AlongX ? 1 : 0;
        int count = bridge.Tiles.Count;
        for (int i = 0; i < count; i++)
        {
            (int X, int Z) tile = bridge.Tiles[i];
            bool first = i == 0;
            bool last = i == count - 1;
            if (count > 1 && (first || last))
            {
                // The ramp is authored low end North; turn it so its low end faces the land beyond.
                (int X, int Z) beyond = first ? bridge.Tiles[1] : bridge.Tiles[count - 2];
                int outward = EdgeToward(tile, beyond) is int inward ? (inward + 2) % 4 : 0;
                Add("infrastructure/bridge_ramp", tile, (4 - outward) % 4, 0f);
            }
            else
            {
                Add("infrastructure/bridge_deck", tile, along, 0f);
            }
            if (i % 2 == 1 || count == 1)
            {
                Add("infrastructure/bridge_pier", tile, along, 0f);
            }
        }
    }

    /// <summary>Which edge of a tile faces a neighbouring tile (0 North, 1 East, 2 South, 3 West), or null.</summary>
    private static int? EdgeToward((int X, int Z) tile, (int X, int Z) other)
    {
        for (int e = 0; e < 4; e++)
        {
            if (tile.X + Edges[e].Dx == other.X && tile.Z + Edges[e].Dz == other.Z)
            {
                return e;
            }
        }
        return null;
    }

    private void Add(string model, (int X, int Z) tile, int turns, float y)
    {
        Node3D piece = ModelLibrary.Instance(model);
        piece.Position = new Vector3(tile.X + 1f, y, tile.Z + 1f);
        piece.Rotation = new Vector3(0f, turns * Mathf.Pi / 2f, 0f);
        AddChild(piece);
    }
}
