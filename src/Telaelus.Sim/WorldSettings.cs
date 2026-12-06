namespace Telaelus.Sim;

/// <summary>What kind of world a simulation holds.</summary>
public enum WorldKind
{
    /// <summary>The fixed 16 x 16 test layout (bounded).</summary>
    TestMap,

    /// <summary>An empty, all-grass 24 x 24 map (bounded).</summary>
    Empty,

    /// <summary>An unbounded world generated chunk by chunk from a seed and a planet.</summary>
    Generated
}

/// <summary>
/// How to build a simulation's world. Bounded worlds (the test map and the empty
/// map) are a fixed rectangle of map cells; a generated world has no edge. With
/// <see cref="Fog"/> on, only the map cells the player has seen are explored (a
/// generated world always has fog; the bounded maps start fully explored unless asked).
/// </summary>
public sealed record WorldSettings(WorldKind Kind, int Seed, PlanetDef? Planet)
{
    /// <summary>The size of a bounded world in map cells: 16 for the test map, 24 for the empty map; 0 for a generated world.</summary>
    public int BoundedSize => Kind switch
    {
        WorldKind.TestMap => 16,
        WorldKind.Empty => 24,
        _ => 0
    };

    /// <summary>Where the player starts on a bounded world (fine cells), the test map's center; the empty map keeps the same spot.</summary>
    public const int BoundedSpawn = 32;

    public static WorldSettings TestMap { get; } = new(WorldKind.TestMap, 0, null);

    public static WorldSettings Empty { get; } = new(WorldKind.Empty, 0, null);

    public static WorldSettings Generated(int seed, PlanetDef? planet = null)
    {
        return new WorldSettings(WorldKind.Generated, seed, planet ?? PlanetDefs.Starter)
        {
            Fog = true
        };
    }

    /// <summary>Whether the world starts hidden and is revealed as the player sees it.</summary>
    public bool Fog { get; init; }

    public bool IsBounded => Kind != WorldKind.Generated;
}
