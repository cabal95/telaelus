using System.Collections.Generic;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Godot;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// The minimap: a disc in the bottom-right corner showing the explored world around the camera's
/// ground point, turned to match the screen (up on the minimap is up on the screen). Each explored
/// map cell shows its field's, feature's, or terrain's color; unexplored cells are dark. Markers
/// show the player, the HQ, and the main view's footprint. A left press or drag moves the camera
/// there; the wheel steps the scale. It takes the mouse inside its circle only, and never keys.
/// <para>
/// Each generated chunk is one 64 x 64 image (a pixel per map cell), painted when first needed and
/// repainted when cells in it are revealed, when its fields change (checked once a second), or
/// when the map is changed outside play.
/// </para>
/// </summary>
public partial class Minimap : HudOverlay
{
    /// <summary>The disc's diameter in UI units.</summary>
    public const float Diameter = 256f;

    /// <summary>The disc's top (UI units): just under the top bar, at the window's right.</summary>
    public const float Top = TopBar.Height + UiTheme.Gap;

    /// <summary>Just under the disc, where the notifications start while it shows.</summary>
    public const float Bottom = Top + Diameter + UiTheme.Gap;

    /// <summary>The scales (UI units per map cell) the wheel steps through.</summary>
    public static readonly int[] Scales = { 1, 2, 4 };

    public const int DefaultScale = 2;

    /// <summary>Seconds between checks of which chunks' fields changed.</summary>
    private const double FieldCheckSeconds = 1.0;

    private Simulation _sim = null!;
    private CameraRig _camera = null!;
    private MapCanvas _canvas = null!;

    private readonly Dictionary<(int, int), ImageTexture> _textures = new();
    private readonly HashSet<(int, int)> _dirty = new();
    private Dictionary<(int, int), ResourceType> _fieldCells = new();
    private Dictionary<(int, int), long> _fieldSignatures = new();
    private double _sinceFieldCheck = FieldCheckSeconds;

    // The map's center (map cells) frozen for a left drag, so the map holds still under the pointer.
    private Vector2? _dragCenter;

    /// <summary>Whether the player wants it shown (M); it is also hidden under a modal.</summary>
    public bool Shown { get; set; } = true;

    /// <summary>UI units per map cell: one of <see cref="Scales"/>.</summary>
    public int MapScale { get; private set; } = DefaultScale;

    /// <summary>The map's center in map cells: the camera's ground point, or the point held for a drag.</summary>
    public Vector2 Center => _dragCenter ?? new Vector2(_camera.GroundCenter.X, _camera.GroundCenter.Z) / Simulation.FineCellsPerMapCell;

    public void Initialize(Simulation sim, CameraRig camera)
    {
        _sim = sim;
        _camera = camera;
        _sim.CellsRevealed += OnRevealed;
        _sim.MapChanged += OnMapChanged;
        _sim.ChunkGenerated += (x, z) => _dirty.Add((x, z));
    }

    public override void _ExitTree()
    {
        _sim.CellsRevealed -= OnRevealed;
        _sim.MapChanged -= OnMapChanged;
    }

    /// <summary>Sets the scale (one of <see cref="Scales"/>; anything else becomes the default).</summary>
    public void SetScale(int scale)
    {
        MapScale = System.Array.IndexOf(Scales, scale) >= 0 ? scale : DefaultScale;
        _canvas?.QueueRedraw();
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        TextureFilter = TextureFilterEnum.Nearest;
        Size = new Vector2(Diameter, Diameter);
        _canvas = new MapCanvas(this)
        {
            MouseFilter = MouseFilterEnum.Ignore,
            TextureFilter = TextureFilterEnum.Nearest
        };
        _canvas.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_canvas);
    }

    public override void Refresh(Simulation sim, Vector2 uiSize)
    {
        Position = new Vector2(uiSize.X - Diameter - UiTheme.Gap, Top);
        Size = new Vector2(Diameter, Diameter);
        if (!Visible)
        {
            return;
        }

        _sinceFieldCheck += GetProcessDeltaTime();
        if (_sinceFieldCheck >= FieldCheckSeconds)
        {
            _sinceFieldCheck = 0.0;
            CheckFields();
        }

        foreach ((int, int) chunk in VisibleChunks())
        {
            if (!_textures.ContainsKey(chunk) || _dirty.Contains(chunk))
            {
                Paint(chunk.Item1, chunk.Item2);
                _dirty.Remove(chunk);
            }
        }
        _canvas.QueueRedraw();
    }

    public override bool _HasPoint(Vector2 point)
    {
        Vector2 middle = new(Diameter / 2f, Diameter / 2f);
        return point.DistanceTo(middle) <= Diameter / 2f;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton button)
        {
            if (button.Pressed && button.ButtonIndex == MouseButton.WheelDown)
            {
                StepScale(-1);
            }
            else if (button.Pressed && button.ButtonIndex == MouseButton.WheelUp)
            {
                StepScale(1);
            }
            else if (button.ButtonIndex == MouseButton.Left && !button.CtrlPressed && button.Pressed)
            {
                _dragCenter = Center;
                MoveCameraTo(button.Position);
            }
            else if (button.ButtonIndex == MouseButton.Left && !button.Pressed)
            {
                _dragCenter = null;
            }
            // Every other button (right, Ctrl + left) is taken and does nothing: no walk.
            AcceptEvent();
        }
        else if (@event is InputEventMouseMotion motion && _dragCenter is not null)
        {
            MoveCameraTo(motion.Position);
            AcceptEvent();
        }
    }

    private void StepScale(int steps)
    {
        int index = Mathf.Clamp(System.Array.IndexOf(Scales, MapScale) + steps, 0, Scales.Length - 1);
        MapScale = Scales[index];
        _canvas.QueueRedraw();
    }

    private void MoveCameraTo(Vector2 local)
    {
        Vector2 map = ToMap(local);
        _camera.CenterOn(new Vector3(map.X, 0f, map.Y) * Simulation.FineCellsPerMapCell);
    }

    /// <summary>Map cells to the minimap's local units.</summary>
    public Transform2D MapTransform()
    {
        var turn = new Transform2D(CameraRig.ScreenTurn, Vector2.Zero);
        Vector2 middle = new(Diameter / 2f, Diameter / 2f);
        Vector2 origin = middle - turn.BasisXform(Center) * MapScale;
        return new Transform2D(CameraRig.ScreenTurn, new Vector2(MapScale, MapScale), 0f, origin);
    }

    private Vector2 ToMap(Vector2 local)
    {
        return MapTransform().AffineInverse() * local;
    }

    private IEnumerable<(int, int)> VisibleChunks()
    {
        Vector2 center = Center;
        float reach = Diameter / 2f / MapScale + 1f;
        int minX = Chunk.Of(Mathf.FloorToInt(center.X - reach));
        int maxX = Chunk.Of(Mathf.CeilToInt(center.X + reach));
        int minZ = Chunk.Of(Mathf.FloorToInt(center.Y - reach));
        int maxZ = Chunk.Of(Mathf.CeilToInt(center.Y + reach));
        for (int cx = minX; cx <= maxX; cx++)
        {
            for (int cz = minZ; cz <= maxZ; cz++)
            {
                if (_sim.IsChunkGenerated(cx, cz))
                {
                    yield return (cx, cz);
                }
            }
        }
    }

    private void OnRevealed(IReadOnlyList<(int MapX, int MapZ)> cells)
    {
        foreach ((int x, int z) in cells)
        {
            _dirty.Add((Chunk.Of(x), Chunk.Of(z)));
        }
    }

    private void OnMapChanged()
    {
        _textures.Clear();
        _dirty.Clear();
        _sinceFieldCheck = FieldCheckSeconds;
    }

    /// <summary>Rebuilds the field cells and marks the chunks whose fields changed.</summary>
    private void CheckFields()
    {
        var cells = new Dictionary<(int, int), ResourceType>();
        var signatures = new Dictionary<(int, int), long>();
        foreach (ResourceField field in _sim.Fields)
        {
            for (int dx = 0; dx < field.Size; dx++)
            {
                for (int dz = 0; dz < field.Size; dz++)
                {
                    int x = field.MapX + dx;
                    int z = field.MapZ + dz;
                    cells[(x, z)] = field.Type;
                    (int, int) chunk = (Chunk.Of(x), Chunk.Of(z));
                    signatures[chunk] = signatures.GetValueOrDefault(chunk) + System.HashCode.Combine(field.Id, x, z, field.Type);
                }
            }
        }
        foreach (((int, int) chunk, long signature) in signatures)
        {
            if (!_fieldSignatures.TryGetValue(chunk, out long old) || old != signature)
            {
                _dirty.Add(chunk);
            }
        }
        foreach ((int, int) chunk in _fieldSignatures.Keys)
        {
            if (!signatures.ContainsKey(chunk))
            {
                _dirty.Add(chunk);
            }
        }
        _fieldCells = cells;
        _fieldSignatures = signatures;
    }

    /// <summary>The color a map cell shows.</summary>
    private Color CellColor(int x, int z)
    {
        if (!_sim.IsExplored(x, z))
        {
            return MinimapColors.Unexplored;
        }
        if (_fieldCells.TryGetValue((x, z), out ResourceType type) && MinimapColors.Deposit(type) is Color deposit)
        {
            return deposit;
        }
        if (MinimapColors.Feature(_sim.MapFeatureAt(x, z)) is Color feature)
        {
            return feature;
        }
        return MinimapColors.Terrain(_sim.MapTerrainAt(x, z));
    }

    private void Paint(int chunkX, int chunkZ)
    {
        int ox = Chunk.Origin(chunkX);
        int oz = Chunk.Origin(chunkZ);
        byte[] data = new byte[Chunk.Size * Chunk.Size * 4];
        for (int lz = 0; lz < Chunk.Size; lz++)
        {
            for (int lx = 0; lx < Chunk.Size; lx++)
            {
                Color color = CellColor(ox + lx, oz + lz);
                int i = (lz * Chunk.Size + lx) * 4;
                data[i] = (byte)color.R8;
                data[i + 1] = (byte)color.G8;
                data[i + 2] = (byte)color.B8;
                data[i + 3] = 255;
            }
        }
        Image image = Image.CreateFromData(Chunk.Size, Chunk.Size, false, Image.Format.Rgba8, data);
        if (_textures.TryGetValue((chunkX, chunkZ), out ImageTexture? texture))
        {
            texture.Update(image);
        }
        else
        {
            _textures[(chunkX, chunkZ)] = ImageTexture.CreateFromImage(image);
        }
    }

    public override void _Draw()
    {
        Vector2 middle = new(Diameter / 2f, Diameter / 2f);
        DrawCircle(middle, Diameter / 2f, MinimapColors.Unexplored);
    }

    /// <summary>
    /// The map's cells and markers, clipped to the disc by geometry: each chunk is drawn as its quad
    /// cut to the disc's polygon. A cut that only grazes the disc's edge can leave a sliver a fraction
    /// of a pixel wide that Godot cannot triangulate, so a piece that does not triangulate is skipped
    /// (drawing it would log "triangulation failed"). (Godot's clip-children mask renders through an offscreen buffer
    /// that some GPUs garble when the window is wider than 2048 pixels.)
    /// </summary>
    private sealed partial class MapCanvas : Control
    {
        private const int DiscSides = 96;

        private readonly Minimap _map;
        private readonly Vector2[] _disc = new Vector2[DiscSides];

        public MapCanvas(Minimap map)
        {
            _map = map;
            Vector2 middle = new(Diameter / 2f, Diameter / 2f);
            for (int i = 0; i < DiscSides; i++)
            {
                float angle = Mathf.Tau * i / DiscSides;
                _disc[i] = middle + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (Diameter / 2f);
            }
        }

        private static bool InDisc(Vector2 point, float margin)
        {
            Vector2 middle = new(Diameter / 2f, Diameter / 2f);
            return point.DistanceTo(middle) <= Diameter / 2f - margin;
        }

        public override void _Draw()
        {
            Transform2D transform = _map.MapTransform();
            Transform2D toMap = transform.AffineInverse();
            foreach ((int cx, int cz) in _map.VisibleChunks())
            {
                if (!_map._textures.TryGetValue((cx, cz), out ImageTexture? texture))
                {
                    continue;
                }
                var origin = new Vector2(Chunk.Origin(cx), Chunk.Origin(cz));
                Vector2[] quad =
                {
                    transform * origin,
                    transform * (origin + new Vector2(Chunk.Size, 0f)),
                    transform * (origin + new Vector2(Chunk.Size, Chunk.Size)),
                    transform * (origin + new Vector2(0f, Chunk.Size))
                };
                foreach (Vector2[] piece in Geometry2D.IntersectPolygons(quad, _disc))
                {
                    if (Geometry2D.TriangulatePolygon(piece).Length == 0)
                    {
                        continue;
                    }
                    var uvs = new Vector2[piece.Length];
                    for (int i = 0; i < piece.Length; i++)
                    {
                        uvs[i] = (toMap * piece[i] - origin) / Chunk.Size;
                    }
                    DrawPolygon(piece, new[] { Colors.White }, uvs, texture);
                }
            }

            float cell = Simulation.FineCellsPerMapCell;

            // The main view's footprint.
            Vector3[] corners = _map._camera.GroundCorners();
            var outline = new Vector2[corners.Length + 1];
            for (int i = 0; i < corners.Length; i++)
            {
                outline[i] = transform * new Vector2(corners[i].X / cell, corners[i].Z / cell);
            }
            outline[corners.Length] = outline[0];
            foreach (Vector2[] part in Geometry2D.IntersectPolylineWithPolygon(outline, _disc))
            {
                DrawPolyline(part, new Color(UiTheme.Text, 0.6f), 1f);
            }

            // The HQ: a square at its footprint's center.
            foreach (Building building in _map._sim.Buildings)
            {
                if (building.Type == BuildingType.Hq)
                {
                    Vector2 hq = transform * new Vector2(
                        (building.AnchorX + building.Width / 2f) / cell,
                        (building.AnchorZ + building.Depth / 2f) / cell);
                    if (!InDisc(hq, 4f))
                    {
                        continue;
                    }
                    DrawRect(new Rect2(hq - new Vector2(3f, 3f), new Vector2(6f, 6f)), UiTheme.Text);
                }
            }

            // The player.
            Vector3 player = _map._sim.Player.Position;
            Vector2 at = transform * new Vector2(player.X / cell, player.Z / cell);
            if (InDisc(at, 4f))
            {
                DrawCircle(at, 4f, MinimapColors.Unexplored);
                DrawCircle(at, 3f, UiTheme.Accent);
            }

            // The rim.
            Vector2 middle = new(Diameter / 2f, Diameter / 2f);
            DrawArc(middle, Diameter / 2f - 0.5f, 0f, Mathf.Tau, 96, UiTheme.TextDim, 1f, true);
        }
    }
}
