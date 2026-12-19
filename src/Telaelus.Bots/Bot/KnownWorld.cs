using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Bot;

/// <summary>
/// What the player has seen, kept up to date from the sim's reveal events rather than searched
/// for: per deposit, the fields in an explored map cell sorted by distance from the HQ, the
/// explored Sand map cells and water map cells the same way, the motherlodes seen, and the frontier (unexplored in-bounds map cells next to
/// an explored one). A world without fog has no
/// reveal events and no frontier, so its fields are re-read whenever the field count changes.
/// </summary>
public sealed class KnownWorld
{
    private readonly Simulation _sim;
    private readonly Vector3 _home;
    private readonly Dictionary<ResourceType, List<(float Distance, ResourceField Field)>> _fields = new();
    private readonly List<(float Distance, ResourceField Field)> _motherlodes = new();
    private readonly HashSet<int> _known = new();
    private readonly HashSet<(int X, int Z)> _frontier = new();
    private readonly List<(float Distance, int X, int Z)> _sand = new();
    private readonly List<(float Distance, int X, int Z)> _water = new();
    private readonly List<(float Distance, int X, int Z)> _rivers = new();
    private int _syncedCount = -1;

    public KnownWorld(Simulation sim, Vector3 home)
    {
        _sim = sim;
        _home = home;
        if (!sim.World.Fog)
        {
            return;
        }
        sim.CellsRevealed += Revealed;
        if (sim.ExploredBounds is (int minX, int minZ, int maxX, int maxZ))
        {
            var explored = new List<(int, int)>();
            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    if (sim.IsExplored(x, z))
                    {
                        explored.Add((x, z));
                    }
                }
            }
            Revealed(explored);
        }
    }

    public IReadOnlyCollection<(int X, int Z)> Frontier => _frontier;

    /// <summary>Explored Sand map cells, nearest the HQ first (in a world with fog).</summary>
    public IReadOnlyList<(float Distance, int X, int Z)> Sand => _sand;

    /// <summary>Explored map cells that hold water (shallow or deep, or a river), nearest the HQ first (in a world with fog).</summary>
    public IReadOnlyList<(float Distance, int X, int Z)> Water => _water;

    /// <summary>Explored map cells a river runs through, nearest the HQ first (in a world with fog).</summary>
    public IReadOnlyList<(float Distance, int X, int Z)> Rivers => _rivers;

    /// <summary>The known fields of a deposit, nearest the HQ first (ties by id), with worked-out ones dropped; growing ones stay, and every Forester's plot is known.</summary>
    public IReadOnlyList<(float Distance, ResourceField Field)> Fields(ResourceType type)
    {
        if (!_sim.World.Fog && _syncedCount != _sim.Fields.Count)
        {
            _syncedCount = _sim.Fields.Count;
            foreach (ResourceField field in _sim.Fields)
            {
                Know(field);
            }
        }
        // A Forester plants its plot in a cell the player explored long before, so no reveal brings it in.
        foreach (Building building in _sim.Buildings)
        {
            if (building.Plot is ResourceField plot)
            {
                Know(plot);
            }
        }
        if (!_fields.TryGetValue(type, out List<(float Distance, ResourceField Field)>? list))
        {
            return Array.Empty<(float, ResourceField)>();
        }
        list.RemoveAll(entry => entry.Field.Depleted);
        return list;
    }

    /// <summary>The motherlodes seen, nearest the HQ first (ties by id).</summary>
    public IReadOnlyList<(float Distance, ResourceField Field)> Motherlodes
    {
        get
        {
            // Fields(...) brings in what a world without fog holds.
            Fields(ResourceType.Wood);
            return _motherlodes;
        }
    }

    /// <summary>
    /// The worked-out map cells of a deposit the player has seen (the world marks each), nearest the
    /// HQ first (ties by cell).
    /// </summary>
    public List<(float Distance, int X, int Z)> WorkedOut(ResourceType deposit)
    {
        var cells = new List<(float Distance, int X, int Z)>();
        foreach (((int x, int z), ResourceType held) in _sim.WorkedOut)
        {
            if (held == deposit && (!_sim.World.Fog || _sim.IsExplored(x, z)))
            {
                cells.Add((Simulation.MapCellCenter(x, z).DistanceTo(_home), x, z));
            }
        }
        cells.Sort();
        return cells;
    }

    private void Revealed(IReadOnlyList<(int MapX, int MapZ)> cells)
    {
        foreach ((int x, int z) in cells)
        {
            _frontier.Remove((x, z));
            AddFrontier(x + 1, z);
            AddFrontier(x - 1, z);
            AddFrontier(x, z + 1);
            AddFrontier(x, z - 1);
            if (_sim.FieldAt(x * Simulation.FineCellsPerMapCell, z * Simulation.FineCellsPerMapCell) is ResourceField field)
            {
                Know(field);
            }
            TerrainType terrain = _sim.MapTerrainAt(x, z);
            if (terrain == TerrainType.Sand)
            {
                Insert(_sand, x, z);
            }
            else if (TerrainDefs.IsWater(terrain) || _sim.RiverFlowAt(x, z) is not null)
            {
                Insert(_water, x, z);
            }
            if (_sim.RiverFlowAt(x, z) is not null)
            {
                Insert(_rivers, x, z);
            }
        }
    }

    /// <summary>Adds a map cell to a list kept nearest the HQ first.</summary>
    private void Insert(List<(float Distance, int X, int Z)> cells, int x, int z)
    {
        var entry = (Simulation.MapCellCenter(x, z).DistanceTo(_home), x, z);
        int index = cells.BinarySearch(entry);
        cells.Insert(index < 0 ? ~index : index, entry);
    }

    private void AddFrontier(int x, int z)
    {
        if (_sim.MapInBounds(x, z) && !_sim.IsExplored(x, z))
        {
            _frontier.Add((x, z));
        }
    }

    private void Know(ResourceField field)
    {
        if (field.Depleted || !_known.Add(field.Id))
        {
            return;
        }
        List<(float Distance, ResourceField Field)>? list;
        if (field.IsMotherlode)
        {
            list = _motherlodes;
        }
        else if (!_fields.TryGetValue(field.Type, out list))
        {
            list = new List<(float, ResourceField)>();
            _fields[field.Type] = list;
        }
        var entry = (Simulation.DistanceToField(_home, field), field);
        int index = list.BinarySearch(entry, Comparer<(float Distance, ResourceField Field)>.Create(
            (a, b) => (a.Distance, a.Field.Id).CompareTo((b.Distance, b.Field.Id))));
        list.Insert(index < 0 ? ~index : index, entry);
    }
}
