using System;
using Godot;
using Telaelus.Sim;

namespace Telaelus.Presentation;

/// <summary>
/// The construction scene shown in place of a building while it (or its upgrade) builds: a pad of
/// foundation tiles, material piles, and scaffolding (wood and stone buildings) or a steel frame with
/// a tower crane (everything else) rising round the footprint in four stages. Every piece is a
/// multiple of 2 cells, so the same pieces fill any even footprint. Placed at the footprint's min
/// corner, with X along its width and Z along its depth.
/// </summary>
public partial class ConstructionView : Node3D
{
    /// <summary>The height of one scaffolding or frame level (the pieces are made to it).</summary>
    public const float LevelHeight = 1.6f;

    /// <summary>The height on the crane's cab where its jib attaches.</summary>
    public const float JibY = 0.6f;

    /// <summary>How far below its origin the jib's underside is, where the hook's trolley runs.</summary>
    public const float JibUnder = 0.3f;

    /// <summary>The foundation's height, which the material piles stand on.</summary>
    public const float FoundationHeight = 0.08f;

    /// <summary>The height of one crane mast segment.</summary>
    public const float MastHeight = 2f;

    /// <summary>The height of the crane's footing.</summary>
    public const float BaseHeight = 0.4f;

    /// <summary>How far the jib swings either way, in degrees, and the seconds of one full swing.</summary>
    public const float SwingDegrees = 60f;
    public const float SwingPeriod = 6f;

    private const string Folder = "construction/";

    private readonly int _width;
    private readonly int _depth;
    private readonly bool _crane;
    private Node3D? _pieces;
    private Node3D? _slew;
    private float _jibYaw;
    private float _clock;

    /// <summary>The stage shown, 1 to 4.</summary>
    public int Stage { get; private set; }

    /// <summary>The jib's swing now, in degrees from its rest toward the footprint center (0 without a crane).</summary>
    public float SwingNow { get; private set; }

    public ConstructionView(int width, int depth, bool crane)
    {
        _width = width;
        _depth = depth;
        _crane = crane;
    }

    /// <summary>The stage for a construction's progress (0 to 1): 1 below a quarter, then one more per quarter.</summary>
    public static int StageFor(float progress)
    {
        return Math.Clamp(1 + (int)(progress * 4f), 1, 4);
    }

    /// <summary>Shows the stage for a progress, rebuilding the pieces only when the stage changes.</summary>
    public void SetProgress(float progress)
    {
        int stage = StageFor(progress);
        if (stage == Stage)
        {
            return;
        }
        Stage = stage;
        _pieces?.QueueFree();
        _pieces = new Node3D
        {
            Name = "Pieces"
        };
        AddChild(_pieces);
        Build(_pieces, stage);
    }

    public override void _Process(double delta)
    {
        if (_slew is null)
        {
            return;
        }
        _clock = (_clock + (float)delta) % SwingPeriod;
        SwingNow = SwingDegrees * Mathf.Sin(_clock / SwingPeriod * Mathf.Tau);
        _slew.RotationDegrees = new Vector3(0f, _jibYaw + SwingNow, 0f);
    }

    private void Build(Node3D into, int stage)
    {
        int tilesX = _width / 2;
        int tilesZ = _depth / 2;
        for (int i = 0; i < tilesX; i++)
        {
            for (int j = 0; j < tilesZ; j++)
            {
                Place(into, "foundation", new Vector3(1 + 2 * i, 0f, 1 + 2 * j));
            }
        }

        string[] piles = _crane ? new[] { "pile_steel", "pile_stone", "pile_steel" } : new[] { "pile_logs", "pile_stone", "pile_logs" };
        int pileCount = stage == 4 ? 1 : 3;
        int placed = 0;
        foreach ((int i, int j) in PileTiles(tilesX, tilesZ))
        {
            if (placed >= pileCount)
            {
                break;
            }
            Place(into, piles[placed], new Vector3(1 + 2 * i, FoundationHeight, 1 + 2 * j));
            placed++;
        }

        int levels = stage - 1;
        string post = _crane ? "frame_column" : "scaffold_post";
        string bay = _crane ? "frame_beam" : "scaffold_bay";
        for (int level = 0; level < levels; level++)
        {
            float y = level * LevelHeight;
            for (int x = 0; x <= _width; x += 2)
            {
                for (int z = 0; z <= _depth; z += 2)
                {
                    bool edge = x == 0 || z == 0 || x == _width || z == _depth;
                    if (edge && !UnderMast(x, z))
                    {
                        Place(into, post, new Vector3(x, y, z));
                    }
                }
            }
            // Bays run from each grid point to the next along every edge, turned so their local -Z faces out.
            for (int x = 0; x < _width; x += 2)
            {
                Bay(into, bay, new Vector3(x, y, 0), 0f, (x, 0), (x + 2, 0));
                Bay(into, bay, new Vector3(x + 2, y, _depth), 180f, (x, _depth), (x + 2, _depth));
            }
            for (int z = 0; z < _depth; z += 2)
            {
                Bay(into, bay, new Vector3(0, y, z + 2), 90f, (0, z), (0, z + 2));
                Bay(into, bay, new Vector3(_width, y, z), -90f, (_width, z), (_width, z + 2));
            }
        }

        if (_crane)
        {
            BuildCrane(into);
        }
        else
        {
            _slew = null;
        }
    }

    private void Bay(Node3D into, string model, Vector3 at, float yaw, (int X, int Z) from, (int X, int Z) to)
    {
        if (UnderMast(from.X, from.Z) || UnderMast(to.X, to.Z))
        {
            return;
        }
        Place(into, model, at, yaw);
    }

    /// <summary>Whether a grid point is the corner the crane's mast stands on (its column and beams give way to it).</summary>
    private bool UnderMast(int x, int z)
    {
        return _crane && x == 0 && z == 0;
    }

    private void BuildCrane(Node3D into)
    {
        var mastFoot = new Vector3(1f, 0f, 1f);
        Place(into, "crane_base", mastFoot);
        int segments = 2 + (int)Mathf.Ceil(Math.Max(_width, _depth) / 4f);
        for (int k = 0; k < segments; k++)
        {
            Place(into, "crane_mast", mastFoot + new Vector3(0f, BaseHeight + k * MastHeight, 0f));
        }

        var center = new Vector3(_width / 2f, 0f, _depth / 2f);
        Vector3 toCenter = center - mastFoot;
        float reach = toCenter.Length();
        // Godot's yaw turns +X toward -Z, so the angle to the center is measured against -Z.
        _jibYaw = Mathf.RadToDeg(Mathf.Atan2(-toCenter.Z, toCenter.X));

        _slew = new Node3D
        {
            Name = "Slew",
            Position = mastFoot + new Vector3(0f, BaseHeight + segments * MastHeight, 0f),
            RotationDegrees = new Vector3(0f, _jibYaw + SwingNow, 0f)
        };
        into.AddChild(_slew);
        Place(_slew, "crane_cab", Vector3.Zero);
        int jibs = (int)Mathf.Ceil(reach / 2f) + 1;
        for (int k = 0; k < jibs; k++)
        {
            Place(_slew, "crane_jib", new Vector3(2f * k, JibY, 0f));
        }
        Place(_slew, "crane_hook", new Vector3(reach, JibY - JibUnder, 0f));
    }

    /// <summary>The tiles piles go on: the tiles off the edge, from the middle out; the center-most tile when every tile touches it.</summary>
    private static System.Collections.Generic.IEnumerable<(int I, int J)> PileTiles(int tilesX, int tilesZ)
    {
        var tiles = new System.Collections.Generic.List<(int I, int J)>();
        for (int i = 1; i < tilesX - 1; i++)
        {
            for (int j = 1; j < tilesZ - 1; j++)
            {
                tiles.Add((i, j));
            }
        }
        if (tiles.Count == 0)
        {
            tiles.Add((tilesX / 2, tilesZ / 2));
        }
        float ci = (tilesX - 1) / 2f;
        float cj = (tilesZ - 1) / 2f;
        tiles.Sort((a, b) =>
        {
            float da = Mathf.Abs(a.I - ci) + Mathf.Abs(a.J - cj);
            float db = Mathf.Abs(b.I - ci) + Mathf.Abs(b.J - cj);
            return da != db ? da.CompareTo(db) : a.I != b.I ? a.I.CompareTo(b.I) : a.J.CompareTo(b.J);
        });
        return tiles;
    }

    private static void Place(Node3D into, string model, Vector3 at, float yaw = 0f)
    {
        Node3D piece = ModelLibrary.Instance(Folder + model);
        piece.Position = at;
        piece.RotationDegrees = new Vector3(0f, yaw, 0f);
        into.AddChild(piece);
    }
}
