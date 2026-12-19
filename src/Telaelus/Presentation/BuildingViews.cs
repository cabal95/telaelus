using System.Collections.Generic;
using Telaelus.Sim.Planets.Buildings;
using Godot;

namespace Telaelus.Presentation;

/// <summary>
/// Mirrors the simulation's buildings onto their models (see <see cref="BuildingModels"/>),
/// turned to each building's facing, creating and freeing them as buildings appear or are
/// removed, and swapping a building's model in place when it goes up a level. While a building
/// or its upgrade builds, its <see cref="ConstructionView"/> stands in place of the model.
/// </summary>
public partial class BuildingViews : Node3D
{
    private readonly Dictionary<int, Node3D> _views = new();
    private readonly Dictionary<int, (int Level, bool Built)> _shown = new();

    /// <summary>The construction scene of a building under construction, or null.</summary>
    public ConstructionView? ConstructionOf(int id)
    {
        return _views.TryGetValue(id, out Node3D? view) ? view as ConstructionView : null;
    }

    public void Sync(IReadOnlyList<Building> buildings)
    {
        var present = new HashSet<int>();
        foreach (Building building in buildings)
        {
            present.Add(building.Id);
            if (_views.TryGetValue(building.Id, out Node3D? shown))
            {
                if (_shown[building.Id] == (building.Level, building.Built))
                {
                    if (shown is ConstructionView construction)
                    {
                        construction.SetProgress(building.BuildProgress);
                    }
                    continue;
                }
                shown.QueueFree();
            }

            Node3D view;
            if (building.Built)
            {
                view = BuildingModels.Create(building.Type, building.Facing, building.Level);
                view.Position = building.Position;
            }
            else
            {
                var construction = new ConstructionView(building.Width, building.Depth, building.Def.UsesCrane)
                {
                    Position = new Vector3(building.AnchorX, 0f, building.AnchorZ)
                };
                construction.SetProgress(building.BuildProgress);
                view = construction;
            }
            view.Name = $"Building{building.Id}";
            _views[building.Id] = view;
            _shown[building.Id] = (building.Level, building.Built);
            AddChild(view);
        }

        RemoveMissing(present);
    }

    private void RemoveMissing(HashSet<int> present)
    {
        var gone = new List<int>();
        foreach (int id in _views.Keys)
        {
            if (!present.Contains(id))
            {
                gone.Add(id);
            }
        }

        foreach (int id in gone)
        {
            _views[id].QueueFree();
            _views.Remove(id);
            _shown.Remove(id);
        }
    }
}
