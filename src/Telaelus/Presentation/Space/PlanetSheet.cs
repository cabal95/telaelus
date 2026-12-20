using System;
using Godot;
using Telaelus.Sim.Space;
using Telaelus.Testing;

namespace Telaelus.Presentation.Space;

/// <summary>
/// <c>--render-planets</c>: draws every planet kind's base maps with three rolls each (a row per
/// kind, nine planets across), lit from the upper left, into a 2304 x 1280 image at
/// test-output/planets/&lt;timestamp&gt;.png (or <c>--output=&lt;file&gt;</c>), then quits. The quick
/// way to judge and tune the planets' looks without flying to each. Needs a window.
/// </summary>
public partial class PlanetSheet : Node
{
    public static readonly Vector2I Size = new(2304, 1280);

    private const int SettleFrames = 8;
    private const int Columns = PlanetLook.Variants * 3;
    private const float Spacing = 4f;

    private SubViewport _view = null!;
    private int _frames;

    public override void _Ready()
    {
        if (DisplayServer.GetName() == "headless")
        {
            GD.PrintErr("--render-planets needs a window; run without --headless.");
            GetTree().Quit(2);
            return;
        }
        _view = new SubViewport
        {
            Size = Size,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            Msaa3D = Viewport.Msaa.Msaa4X,
            OwnWorld3D = true
        };
        AddChild(_view);
        var world = new Node3D();
        _view.AddChild(world);
        world.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.02f, 0.02f, 0.03f),
                TonemapMode = Godot.Environment.ToneMapper.Linear
            }
        });
        PlanetKind[] kinds = Enum.GetValues<PlanetKind>();
        world.AddChild(new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal,
            Size = Spacing * kinds.Length,
            Position = new Vector3(Spacing * (Columns - 1) / 2f, -Spacing * (kinds.Length - 1) / 2f, 50f),
            Current = true
        });
        Vector3 sun = new Vector3(-1f, 0.6f, 0.7f).Normalized();
        for (int row = 0; row < kinds.Length; row++)
        {
            for (int column = 0; column < Columns; column++)
            {
                int variant = column / 3;
                int roll = column % 3;
                PlanetLook look = PlanetLook.Roll(new Random(row * 97 + column * 13 + 5), kinds[row]) with
                {
                    Variant = variant,
                    Palette = (roll + variant) % PlanetLook.Palettes,
                    // Leaned a little toward the camera, so the north and the rings show.
                    Tilt = 0.4f,
                    TiltToward = 0f
                };
                if (kinds[row] == PlanetKind.GasGiant)
                {
                    // One ringed giant in each three, so rings show beside plain ones.
                    look = look with
                    {
                        Rings = roll == 2,
                        RingInner = roll == 2 ? 1.3f : 0f,
                        RingOuter = roll == 2 ? 1.85f : 0f
                    };
                }
                var planet = new PlanetVisual
                {
                    Position = new Vector3(column * Spacing, -row * Spacing, 0f),
                    Scale = Vector3.One * 1.5f
                };
                planet.Initialize(kinds[row], look, row * 100 + column);
                world.AddChild(planet);
                planet.SetSun(sun);
            }
        }
    }

    public override void _Process(double delta)
    {
        if (_view is null || ++_frames < SettleFrames)
        {
            return;
        }
        SetProcess(false);
        Image image = _view.GetTexture().GetImage();
        string? output = null;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--output="))
            {
                output = arg["--output=".Length..];
            }
        }
        string path = output is null
            ? TestPaths.FromRepoRoot($"test-output/planets/{DateTime.Now:yyyyMMdd-HHmmss}.png")
            : TestPaths.FromRepoRoot(output);
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        Error error = image.SavePng(path);
        GD.Print(error == Error.Ok ? $"PLANETS saved {path}" : $"PLANETS failed: {error}");
        GetTree().Quit(error == Error.Ok ? 0 : 1);
    }
}
