using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets;

/// <summary>
/// What a planet knows of its station in orbit, set by the session (the planet never names space):
/// whether there is one, how much room its storage has, and how to make one or deliver to it.
/// Without a link (a planet made on its own, in a test) there is no station and none can be made.
/// </summary>
public interface IStationLink
{
    /// <summary>Whether this planet has a station.</summary>
    bool HasStation { get; }

    /// <summary>The Cargo its station's storage has free (0 with no station).</summary>
    float StationRoom { get; }

    /// <summary>Deploys a Station Core as this planet's station.</summary>
    void DeployStation();

    /// <summary>Adds a payload to the station's storage (it fits: the launcher checked <see cref="StationRoom"/>).</summary>
    void Deliver(IReadOnlyList<ResourceAmount> payload);
}

/// <summary>What a Cargo Launcher is waiting for before it can launch (<see cref="LauncherWait.None"/>: nothing).</summary>
public enum LauncherWait
{
    None,
    SwitchedOff,
    Offline,
    NoCore,
    NoManifest,
    Loading,
    StationFull,
    Fuel
}

/// <summary>
/// Cargo Launchers (space.md, "Stations"; buildings.md). With no station over the planet a launcher
/// can only launch the Station Core, which makes the station. With one, it loads its manifest from
/// storage onto its pad and launches the payload to the station, by hand or on repeat. Every launch
/// costs <see cref="CargoLaunchCost"/>. Payloads reach the station at once.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>What every launch takes from storage, core or cargo.</summary>
    public static readonly IReadOnlyList<ResourceAmount> CargoLaunchCost = new ResourceAmount[]
    {
        new(ResourceType.RocketFuel, 100f),
        new(ResourceType.LiquidOxygen, 40f)
    };

    /// <summary>The most a payload weighs (Cargo, by hold weight).</summary>
    public const float PayloadCapacity = 50f;

    /// <summary>The most lines a manifest has.</summary>
    public const int ManifestLines = 4;

    /// <summary>This planet's station in orbit, as the session tells it; null when there is none to know of.</summary>
    public IStationLink? Station { get; set; }

    /// <summary>Whether this planet has a station in orbit.</summary>
    public bool HasStation => Station?.HasStation == true;

    /// <summary>
    /// Sets a launcher's manifest: up to <see cref="ManifestLines"/> lines of a carriable resource
    /// and a positive whole amount, together at most <see cref="PayloadCapacity"/>; a resource named
    /// twice is one line. What the pad holds that the new manifest does not want goes back to storage
    /// in full. False (and nothing changes) for anything else.
    /// </summary>
    public bool SetManifest(int id, IReadOnlyList<ResourceAmount> lines)
    {
        Building? building = BuiltById(id);
        if (building is null || building.Type != BuildingType.CargoLauncher)
        {
            return false;
        }
        var merged = new List<ResourceAmount>();
        foreach (ResourceAmount line in lines)
        {
            if (!ResourceDefs.Carriable(line.Type) || line.Amount <= 0f || line.Amount != MathF.Floor(line.Amount))
            {
                return false;
            }
            int at = merged.FindIndex(m => m.Type == line.Type);
            if (at >= 0)
            {
                merged[at] = merged[at] with { Amount = merged[at].Amount + line.Amount };
            }
            else
            {
                merged.Add(line);
            }
        }
        if (merged.Count > ManifestLines || ResourceDefs.HoldWeight(merged) > PayloadCapacity + 1e-4f)
        {
            return false;
        }
        building.Manifest.Clear();
        building.Manifest.AddRange(merged);
        foreach (ResourceType type in building.Payload.Keys.ToList())
        {
            float wanted = merged.Where(m => m.Type == type).Sum(m => m.Amount);
            float extra = building.Payload[type] - wanted;
            if (extra > 0f)
            {
                AddToStockpile(type, extra);
                building.Payload[type] = wanted;
            }
            if (building.Payload[type] <= 0f)
            {
                building.Payload.Remove(type);
            }
        }
        return true;
    }

    /// <summary>Turns a launcher's repeat on or off. False unless it is a Cargo Launcher.</summary>
    public bool SetRepeatLaunch(int id, bool repeat)
    {
        Building? building = BuiltById(id);
        if (building is null || building.Type != BuildingType.CargoLauncher)
        {
            return false;
        }
        building.RepeatLaunch = repeat;
        return true;
    }

    /// <summary>The hold weight a launcher's pad holds (Cargo).</summary>
    public static float PayloadWeight(Building launcher) => launcher.Payload.Sum(p => ResourceDefs.HoldWeight(p.Key) * p.Value);

    /// <summary>The hold weight of a launcher's whole manifest (Cargo).</summary>
    public static float ManifestWeight(Building launcher) => ResourceDefs.HoldWeight(launcher.Manifest);

    /// <summary>Whether a launcher's pad holds its whole manifest (and the manifest names something).</summary>
    public static bool PayloadLoaded(Building launcher)
    {
        return launcher.Manifest.Count > 0
            && launcher.Manifest.All(line => launcher.Payload.GetValueOrDefault(line.Type) >= line.Amount);
    }

    /// <summary>
    /// What stops a launcher launching now: in core mode (no station) its Station Core or fuel; with a
    /// station, its manifest, its loading, the station's room, or the fuel. Switched off or offline
    /// first. <see cref="LauncherWait.None"/> when it can launch.
    /// </summary>
    public LauncherWait LauncherWaitOf(Building launcher)
    {
        if (!launcher.Enabled)
        {
            return LauncherWait.SwitchedOff;
        }
        if (!launcher.Online || CapacityBlock(launcher) is not null)
        {
            return LauncherWait.Offline;
        }
        if (!HasStation)
        {
            if (Station is null || Stock(ResourceType.StationCore) < 1f)
            {
                return LauncherWait.NoCore;
            }
            return HasAll(CargoLaunchCost) ? LauncherWait.None : LauncherWait.Fuel;
        }
        if (launcher.Manifest.Count == 0)
        {
            return LauncherWait.NoManifest;
        }
        if (!PayloadLoaded(launcher))
        {
            return LauncherWait.Loading;
        }
        if (Station!.StationRoom + 1e-4f < PayloadWeight(launcher))
        {
            return LauncherWait.StationFull;
        }
        return HasAll(CargoLaunchCost) ? LauncherWait.None : LauncherWait.Fuel;
    }

    /// <summary>
    /// Launches what the launcher can: the Station Core when the planet has no station (making it),
    /// else its loaded payload to the station. Takes <see cref="CargoLaunchCost"/>. False when it
    /// cannot (<see cref="LauncherWaitOf"/>).
    /// </summary>
    public bool TryLaunchCargo(int id)
    {
        Building? building = BuiltById(id);
        if (building is null || building.Type != BuildingType.CargoLauncher || LauncherWaitOf(building) != LauncherWait.None)
        {
            return false;
        }
        Launch(building);
        return true;
    }

    private void Launch(Building launcher)
    {
        foreach (ResourceAmount cost in CargoLaunchCost)
        {
            AddToStockpile(cost.Type, -cost.Amount);
        }
        if (!HasStation)
        {
            AddToStockpile(ResourceType.StationCore, -1f);
            Station!.DeployStation();
            Raise(new SimEvent(SimEventKind.StationCoreLaunched)
            {
                Building = BuildingType.CargoLauncher,
                BuildingId = launcher.Id
            });
            return;
        }
        var payload = launcher.Manifest.Select(line => new ResourceAmount(line.Type, line.Amount)).ToList();
        foreach (ResourceAmount line in payload)
        {
            launcher.Payload[line.Type] -= line.Amount;
            if (launcher.Payload[line.Type] <= 1e-4f)
            {
                launcher.Payload.Remove(line.Type);
            }
        }
        Station!.Deliver(payload);
        Raise(new SimEvent(SimEventKind.CargoLaunched)
        {
            Building = BuildingType.CargoLauncher,
            BuildingId = launcher.Id,
            Count = payload.Count
        });
    }

    /// <summary>
    /// A launcher's tick: with a station, it loads its manifest from storage onto its pad, a line at
    /// a time, taking what storage holds; on repeat it launches whenever it can. With no station it
    /// loads nothing (launching the core is by hand).
    /// </summary>
    private void StepLauncher(Building launcher)
    {
        if (!launcher.Online || CapacityBlock(launcher) is not null || !HasStation)
        {
            return;
        }
        foreach (ResourceAmount line in launcher.Manifest)
        {
            float have = launcher.Payload.GetValueOrDefault(line.Type);
            float take = MathF.Min(line.Amount - have, MathF.Floor(Stock(line.Type)));
            if (take > 0f)
            {
                AddToStockpile(line.Type, -take);
                launcher.Payload[line.Type] = have + take;
            }
            if (launcher.Payload.GetValueOrDefault(line.Type) < line.Amount)
            {
                break;
            }
        }
        if (launcher.RepeatLaunch && LauncherWaitOf(launcher) == LauncherWait.None)
        {
            Launch(launcher);
        }
    }

    private BuildingStatus LauncherStatus(Building launcher)
    {
        return LauncherWaitOf(launcher) switch
        {
            LauncherWait.None => new BuildingStatus(BuildingState.Working, null),
            LauncherWait.Offline => new BuildingStatus(BuildingState.Idle, "Offline: launches nothing"),
            LauncherWait.NoCore => new BuildingStatus(BuildingState.Idle, "No station: build a Station Core at a Shipyard"),
            LauncherWait.NoManifest => new BuildingStatus(BuildingState.Idle, "No cargo chosen"),
            LauncherWait.Loading => new BuildingStatus(BuildingState.Idle, "Loading cargo"),
            LauncherWait.StationFull => new BuildingStatus(BuildingState.Idle, "Station storage full"),
            LauncherWait.Fuel => new BuildingStatus(BuildingState.Idle, "Needs 100 Rocket Fuel and 40 Liquid Oxygen"),
            _ => new BuildingStatus(BuildingState.Off, "Switched off")
        };
    }

    private float Stock(ResourceType type) => _stockpile.GetValueOrDefault(type);
}
