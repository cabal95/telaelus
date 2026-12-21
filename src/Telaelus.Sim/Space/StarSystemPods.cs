using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Space;

/// <summary>
/// Goods floating in space (space.md, "Cargo pods"): what a wrecked ship's hold held, or a destroyed
/// patrol ship's salvage, which also holds Fuel and is gone after a time. A pod has no physics body:
/// nothing moves it and the ship flies through it.
/// </summary>
public sealed class CargoPod
{
    private readonly List<ResourceAmount> _items;

    public CargoPod(string name, SpacePos position, IEnumerable<ResourceAmount> items, float fuel = 0f, double? expiresAt = null)
    {
        Name = name;
        Position = position;
        _items = items.Where(a => a.Amount > 0f).ToList();
        Fuel = MathF.Max(0f, fuel);
        ExpiresAt = expiresAt;
    }

    /// <summary>"Lost cargo" or "Salvage", then " 2" and on when there are several.</summary>
    public string Name { get; }

    public SpacePos Position { get; }

    /// <summary>What it holds, in the hold's order.</summary>
    public IReadOnlyList<ResourceAmount> Items => _items;

    /// <summary>Fuel it holds, which goes into the tank (0 for lost cargo: Fuel only exists in a tank or salvage).</summary>
    public float Fuel { get; internal set; }

    /// <summary>The system clock (s) it is gone at; null for lost cargo, which never expires.</summary>
    public double? ExpiresAt { get; }

    public bool Empty => _items.Count == 0 && Fuel <= 1e-4f;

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

    /// <summary>
    /// Leaves a pod with these contents (and Fuel) at a position, named from <paramref name="prefix"/>,
    /// gone at <paramref name="expiresAt"/> when given; none when it would be empty. Returns it, or null.
    /// </summary>
    public CargoPod? AddPod(SpacePos at, IEnumerable<ResourceAmount> items, float fuel = 0f, double? expiresAt = null, string prefix = PodName)
    {
        var pod = new CargoPod(NextPodName(prefix), at, items, fuel, expiresAt);
        if (pod.Empty)
        {
            return null;
        }
        _pods.Add(pod);
        RebuildPoints();
        return pod;
    }

    private string NextPodName(string prefix)
    {
        for (int n = 1; ; n++)
        {
            string name = n == 1 ? prefix : $"{prefix} {n}";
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
    /// Recovers the pod in reach: its goods into a hold and its Fuel into the tank, each as far as
    /// there is room; an emptied pod is gone. Returns what came aboard (nothing when nothing did or
    /// no pod is in reach).
    /// </summary>
    public PodRecovery TryRecover(CargoHold hold)
    {
        if (RecoverablePod is not CargoPod pod)
        {
            return new PodRecovery(new List<ResourceAmount>(), 0f);
        }
        List<ResourceAmount> moved = pod.MoveInto(hold);
        float fuel = AddFuel(pod.Fuel);
        pod.Fuel -= fuel;
        if (pod.Empty)
        {
            _pods.Remove(pod);
            RebuildPoints();
        }
        return new PodRecovery(moved, fuel);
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
                Fuel = p.Fuel,
                ExpiresAt = p.ExpiresAt,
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
                .Select(a => new ResourceAmount(a.Type, a.Amount)), saved.Fuel, saved.ExpiresAt);
            if (!pod.Empty)
            {
                _pods.Add(pod);
            }
        }
        RebuildPoints();
    }
}

/// <summary>What recovering a pod brought aboard: goods into the hold, and Fuel into the tank.</summary>
public sealed record PodRecovery(List<ResourceAmount> Goods, float Fuel)
{
    public bool Any => Goods.Count > 0 || Fuel > 0f;
}

/// <summary>A cargo pod: its name, position (3 doubles), contents in order, Fuel, and when it is gone (absent: never).</summary>
public sealed class PodSaveData
{
    public string Name { get; set; } = StarSystem.PodName;
    public double[] Position { get; set; } = new double[3];
    public List<CargoSaveData> Items { get; set; } = new();
    public float Fuel { get; set; }
    public double? ExpiresAt { get; set; }
}
