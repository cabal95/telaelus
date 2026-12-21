using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Space;

/// <summary>
/// What a wrecked ship's hold held, floating where it was wrecked (space.md, "Cargo pods"). A pod
/// has no physics body: nothing moves it and the ship flies through it.
/// </summary>
public sealed class CargoPod
{
    private readonly List<ResourceAmount> _items;

    public CargoPod(string name, SpacePos position, IEnumerable<ResourceAmount> items)
    {
        Name = name;
        Position = position;
        _items = items.Where(a => a.Amount > 0f).ToList();
    }

    /// <summary>"Lost cargo", or "Lost cargo 2" and on when there are several.</summary>
    public string Name { get; }

    public SpacePos Position { get; }

    /// <summary>What it holds, in the hold's order.</summary>
    public IReadOnlyList<ResourceAmount> Items => _items;

    public bool Empty => _items.Count == 0;

    /// <summary>Moves its contents into a hold in order, as far as the hold has room in whole units; returns what moved.</summary>
    internal List<ResourceAmount> MoveInto(CargoHold hold)
    {
        var moved = new List<ResourceAmount>();
        for (int i = 0; i < _items.Count; i++)
        {
            ResourceAmount item = _items[i];
            float amount = MathF.Min(item.Amount, hold.RoomFor(item.Type));
            if (amount <= 0f)
            {
                continue;
            }
            hold.Add(item.Type, amount);
            moved.Add(new ResourceAmount(item.Type, amount));
            _items[i] = new ResourceAmount(item.Type, item.Amount - amount);
        }
        _items.RemoveAll(a => a.Amount <= 1e-4f);
        return moved;
    }
}

public sealed partial class StarSystem
{
    /// <summary>How near a pod the ship must be to recover it (m).</summary>
    public const float RecoverRange = 50f;

    /// <summary>A pod's arrival sphere, so the cruise drive can drop out beside it (m).</summary>
    public const double PodArrivalRadius = 2_000;

    /// <summary>The name every pod's starts with.</summary>
    public const string PodName = "Lost cargo";

    private readonly List<CargoPod> _pods = new();

    /// <summary>Every cargo pod, in the order left.</summary>
    public IReadOnlyList<CargoPod> Pods => _pods;

    /// <summary>Leaves a pod with these contents at a position; none when they are empty. Returns it, or null.</summary>
    public CargoPod? AddPod(SpacePos at, IEnumerable<ResourceAmount> items)
    {
        var pod = new CargoPod(NextPodName(), at, items);
        if (pod.Empty)
        {
            return null;
        }
        _pods.Add(pod);
        RebuildPoints();
        return pod;
    }

    private string NextPodName()
    {
        for (int n = 1; ; n++)
        {
            string name = n == 1 ? PodName : $"{PodName} {n}";
            if (!_pods.Exists(p => p.Name == name))
            {
                return name;
            }
        }
    }

    /// <summary>
    /// The pod the ship can recover now: the nearest within <see cref="RecoverRange"/>, while the ship
    /// is slower than <see cref="DockSpeed"/>, flying free, and not cruising or charging; null otherwise.
    /// </summary>
    public CargoPod? RecoverablePod
    {
        get
        {
            if (Ship is not Ship ship || Dock != DockState.None || Cruise.State != CruiseState.Off
                || ship.Velocity.Length() >= DockSpeed)
            {
                return null;
            }
            CargoPod? nearest = null;
            double best = RecoverRange;
            foreach (CargoPod pod in _pods)
            {
                double distance = SpacePos.Distance(pod.Position, ship.Position);
                if (distance <= best)
                {
                    best = distance;
                    nearest = pod;
                }
            }
            return nearest;
        }
    }

    /// <summary>
    /// Recovers the pod in reach into a hold, as far as it has room; an emptied pod is gone. Returns
    /// what came aboard (empty when nothing did or no pod is in reach).
    /// </summary>
    public List<ResourceAmount> TryRecover(CargoHold hold)
    {
        if (RecoverablePod is not CargoPod pod)
        {
            return new List<ResourceAmount>();
        }
        List<ResourceAmount> moved = pod.MoveInto(hold);
        if (pod.Empty)
        {
            _pods.Remove(pod);
            RebuildPoints();
        }
        return moved;
    }

    /// <summary>
    /// The points of interest: the layout's, then each station in the order deployed, then each pod.
    /// A station keeps its index while pods come and go after it.
    /// </summary>
    private void RebuildPoints()
    {
        _points.Clear();
        _points.AddRange(Layout.Points);
        foreach (Station station in _stations)
        {
            _points.Add(new PointOfInterest
            {
                Index = _points.Count,
                Name = station.Name,
                Kind = PointKind.Station,
                Center = station.Center,
                ArrivalRadius = Station.ArrivalRadius,
                StationOf = station.Planet
            });
        }
        foreach (CargoPod pod in _pods)
        {
            _points.Add(new PointOfInterest
            {
                Index = _points.Count,
                Name = pod.Name,
                Kind = PointKind.Pod,
                Center = pod.Position,
                ArrivalRadius = PodArrivalRadius
            });
        }
    }

    private List<PodSaveData>? SavePods()
    {
        return _pods.Count == 0
            ? null
            : _pods.Select(p => new PodSaveData
            {
                Name = p.Name,
                Position = new[] { p.Position.X, p.Position.Y, p.Position.Z },
                Items = p.Items.Select(a => new CargoSaveData
                {
                    Type = a.Type,
                    Amount = a.Amount
                }).ToList()
            }).ToList();
    }

    private void LoadPods(List<PodSaveData>? pods)
    {
        foreach (PodSaveData saved in pods ?? new List<PodSaveData>())
        {
            if (saved.Position.Length != 3)
            {
                continue;
            }
            var position = new SpacePos(saved.Position[0], saved.Position[1], saved.Position[2]);
            var pod = new CargoPod(saved.Name, position, saved.Items
                .Where(a => ResourceDefs.Carriable(a.Type))
                .Select(a => new ResourceAmount(a.Type, a.Amount)));
            if (!pod.Empty)
            {
                _pods.Add(pod);
            }
        }
        RebuildPoints();
    }
}

/// <summary>A cargo pod: its name, position (3 doubles), and contents in order.</summary>
public sealed class PodSaveData
{
    public string Name { get; set; } = StarSystem.PodName;
    public double[] Position { get; set; } = new double[3];
    public List<CargoSaveData> Items { get; set; } = new();
}
