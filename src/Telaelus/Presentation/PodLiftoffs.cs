using System.Collections.Generic;
using Telaelus.Sim.Planets.Buildings;
using Godot;

namespace Telaelus.Presentation;

/// <summary>
/// A Cargo Launcher's launch as seen on the planet (presentation.md): a pod lifts off its pad on a
/// short flame, speeding up, and is gone after <see cref="Seconds"/>. Only a picture: the payload
/// reached the station the moment it launched (space.md, "Stations").
/// </summary>
public partial class PodLiftoffs : Node3D
{
    /// <summary>How long a liftoff shows.</summary>
    public const float Seconds = 3f;

    /// <summary>How high the pod is when it goes (world units, one a cell).</summary>
    private const float Height = 70f;

    /// <summary>Where the pod stands on the launcher's model, authored facing North (building_gen.py, CARGO_POD_AT).</summary>
    private static readonly Vector3 PodAt = new(0f, 0.32f, 0.4f);

    private readonly List<(Node3D Pod, Vector3 From, float Age)> _flying = new();

    /// <summary>How many pods are in the air, for the snapshot.</summary>
    public int Flying => _flying.Count;

    /// <summary>Starts a pod lifting off the launcher.</summary>
    public void Launch(Building launcher)
    {
        float yaw = Mathf.DegToRad(ModelLibrary.EdgeYaw(launcher.Facing));
        Vector3 from = launcher.Position + PodAt.Rotated(Vector3.Up, yaw);
        Node3D pod = ModelLibrary.Instance("buildings/cargo_pod");
        pod.Name = "Pod";
        var flame = new MeshInstance3D
        {
            Name = "Flame",
            Mesh = new CylinderMesh
            {
                TopRadius = 0.18f,
                BottomRadius = 0.02f,
                Height = 0.9f,
                RadialSegments = 8
            },
            Position = new Vector3(0f, -0.45f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(1f, 0.62f, 0.2f),
                EmissionEnabled = true,
                Emission = new Color(1f, 0.5f, 0.1f)
            }
        };
        pod.AddChild(flame);
        pod.Position = from;
        AddChild(pod);
        _flying.Add((pod, from, 0f));
    }

    public override void _Process(double delta)
    {
        for (int i = _flying.Count - 1; i >= 0; i--)
        {
            (Node3D pod, Vector3 from, float age) = _flying[i];
            age += (float)delta;
            if (age >= Seconds)
            {
                pod.QueueFree();
                _flying.RemoveAt(i);
                continue;
            }
            float t = age / Seconds;
            // Speeding up as a rocket does: the height goes as the square of the time.
            pod.Position = from + new Vector3(0f, Height * t * t, 0f);
            _flying[i] = (pod, from, age);
        }
    }
}
