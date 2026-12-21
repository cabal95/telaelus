using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets;

/// <summary>What kind of moment a <see cref="SimEvent"/> marks.</summary>
public enum SimEventKind
{
    /// <summary>A resource was discovered for the first time.</summary>
    Discovered,

    /// <summary>A research project completed.</summary>
    ResearchComplete,

    /// <summary>A capacity type went into blackout (raised again only after it is back to normal).</summary>
    Blackout,

    /// <summary>A ship launched.</summary>
    ShipLaunched,

    /// <summary>A Cargo Launcher sent its payload to the planet's station (<see cref="SimEvent.BuildingId"/>).</summary>
    CargoLaunched,

    /// <summary>A Cargo Launcher sent the Station Core up, making the planet's station (<see cref="SimEvent.BuildingId"/>).</summary>
    StationCoreLaunched,

    /// <summary>An Outpost Kit was deployed, founding the planet's base (<see cref="SimEvent.BuildingId"/> is the HQ).</summary>
    OutpostFounded,

    /// <summary>
    /// A load removed buildings of a type that no longer fit their placement rule, refunding them
    /// in full (Water Wheels from before they faced rivers); <see cref="SimEvent.Count"/> says how many.
    /// </summary>
    BuildingsRemoved
}

/// <summary>
/// A moment during play the presentation may tell the player about, raised by
/// <see cref="Simulation.Happened"/>. Only the field its kind names is meaningful.
/// </summary>
public sealed record SimEvent(SimEventKind Kind)
{
    public BuildingType Building { get; init; }
    public ResourceType Resource { get; init; }
    public ResearchProject Project { get; init; }
    public CapacityType Capacity { get; init; }
    public int Count { get; init; }
    public int BuildingId { get; init; }
}
