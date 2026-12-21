using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets;

/// <summary>
/// The world's storage: chunks of map cells, and which kind of world they make up.
/// A bounded world (the test map or the empty map) is one chunk with a fixed
/// rectangle in bounds; a generated world creates each chunk the first time
/// anything needs it and keeps the chunks around the player generated.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>Chunks within this many chunks of the player's are kept generated.</summary>
    public const int LoadRadius = 1;

    private readonly Dictionary<(int ChunkX, int ChunkZ), Chunk> _chunks = new();

    // The chunk found last: lookups come in runs over neighbouring cells (a path search, a reveal),
    // so most skip the dictionary. Replaced whole, so a reader never sees a torn pair.
    private ChunkHit? _lastChunk;

    private sealed record ChunkHit(int ChunkX, int ChunkZ, Chunk Chunk);

    /// <summary>The generated chunk at chunk coordinates, if there is one (never generates).</summary>
    private bool TryGetChunk(int chunkX, int chunkZ, out Chunk chunk)
    {
        if (_lastChunk is ChunkHit hit && hit.ChunkX == chunkX && hit.ChunkZ == chunkZ)
        {
            chunk = hit.Chunk;
            return true;
        }
        if (_chunks.TryGetValue((chunkX, chunkZ), out Chunk? found))
        {
            _lastChunk = new ChunkHit(chunkX, chunkZ, found);
            chunk = found;
            return true;
        }
        chunk = null!;
        return false;
    }

    private void ClearChunks()
    {
        _chunks.Clear();
        _lastChunk = null;
    }
    private WorldGenerator? _generator;

    /// <summary>What kind of world this is, and its seed and planet when generated.</summary>
    public WorldSettings World { get; private set; } = WorldSettings.TestMap;

    /// <summary>The generator of a generated world, or null for a bounded one.</summary>
    public WorldGenerator? Generator => _generator;

    /// <summary>Raised when a chunk is generated (its chunk coordinates), so views can draw it.</summary>
    public event Action<int, int>? ChunkGenerated;

    /// <summary>How many chunks exist (generated, or the bounded world's one).</summary>
    public int ChunkCount => _chunks.Count;

    public bool IsChunkGenerated(int chunkX, int chunkZ)
    {
        return TryGetChunk(chunkX, chunkZ, out _);
    }

    /// <summary>Where the player starts: the generator's spawn point, or a bounded map's <see cref="WorldSettings.BoundedSpawn"/>.</summary>
    public Vector3 SpawnPoint => _generator?.SpawnPoint
        ?? new Vector3(WorldSettings.BoundedSpawn, 0f, WorldSettings.BoundedSpawn);

    /// <summary>The chunk containing a world point.</summary>
    public static (int ChunkX, int ChunkZ) ChunkAt(Vector3 point)
    {
        (int x, int z) = CellAt(point.X, point.Z);
        return (Chunk.Of(MapCellOf(x)), Chunk.Of(MapCellOf(z)));
    }

    /// <summary>
    /// Replaces the whole world: clears every chunk, field, building, the stockpile,
    /// launches, and discoveries, then builds the new world, places its HQ, and puts the player at
    /// its spawn.
    /// </summary>
    private void ResetWorld(WorldSettings settings)
    {
        Quietly(() => ResetWorldNow(settings));
    }

    private void ResetWorldNow(WorldSettings settings)
    {
        _blackoutRaised.Clear();
        _walk.Reset();
        World = settings;
        ClearChunks();
        _fields.Clear();
        _fieldsByMapCell.Clear();
        _buildings.Clear();
        StorageChanged();
        _workedOut.Clear();
        _trucks.Clear();
        _unreachable.Clear();
        _occupied.Clear();
        _stockpile.Clear();
        _discovered.Clear();
        ResetResearch();
        ResetRoads();
        HarvestTarget = null;
        HarvestProgress = 0f;
        ShipsLaunched = 0;
        ShipsLanded = 0;
        _shipPads.Clear();
        IsOutpost = false;
        Scouting = settings.Scouting;
        TimeOfDay = StartTimeOfDay;
        _revealedFrom = null;
        ExploredCount = 0;
        _exploredBounds = null;
        _generator = settings.Kind == WorldKind.Generated ? new WorldGenerator(settings.Seed, settings.Planet!) : null;

        if (settings.IsBounded)
        {
            _chunks[(0, 0)] = new Chunk(0, 0);
            if (settings.Kind == WorldKind.TestMap)
            {
                GenerateTerrain();
                SpawnInitialFields();
            }
            DiscoverChunkWithoutFog(_chunks[(0, 0)]);
        }

        if (!settings.Scouting)
        {
            (int hqX, int hqZ) = HqAnchor;
            AddBuilding(BuildingType.Hq, hqX, hqZ, Facing.South);
        }
        StopWalking();
        Player.Position = SpawnPoint;
        EnsureChunksAroundPlayer();
        RevealAroundPlayer();
    }

    /// <summary>The empty map's HQ sits in its north-east corner, clear of the ground where tests and scenarios build.</summary>
    public static readonly (int X, int Z) EmptyMapHqAnchor = (84, 2);

    /// <summary>The test map's HQ, on clear ground just west of the spawn.</summary>
    public static readonly (int X, int Z) TestMapHqAnchor = (22, 20);

    /// <summary>
    /// Where the world places the HQ (facing South): beside a generated world's spawn, or at a
    /// fixed spot on the bounded maps.
    /// </summary>
    private (int X, int Z) HqAnchor => World.Kind switch
    {
        WorldKind.Generated => _generator!.HqAnchor,
        WorldKind.TestMap => TestMapHqAnchor,
        _ => EmptyMapHqAnchor
    };

    /// <summary>Generates the player's chunk and every chunk within <see cref="LoadRadius"/> of it.</summary>
    private void EnsureChunksAroundPlayer()
    {
        if (_generator is null)
        {
            return;
        }
        (int cx, int cz) = ChunkAt(Player.Position);
        for (int dx = -LoadRadius; dx <= LoadRadius; dx++)
        {
            for (int dz = -LoadRadius; dz <= LoadRadius; dz++)
            {
                GetOrGenerateChunk(cx + dx, cz + dz);
            }
        }
    }

    /// <summary>
    /// Generates every chunk overlapping the square of map cells within a radius of a map cell,
    /// without exploring any of it. A bounded world already holds all its chunks, so does nothing.
    /// </summary>
    public void GenerateChunksWithin(int mapX, int mapZ, int radius)
    {
        if (_generator is null)
        {
            return;
        }
        for (int cx = Chunk.Of(mapX - radius); cx <= Chunk.Of(mapX + radius); cx++)
        {
            for (int cz = Chunk.Of(mapZ - radius); cz <= Chunk.Of(mapZ + radius); cz++)
            {
                GetOrGenerateChunk(cx, cz);
            }
        }
    }

    private Chunk GetOrGenerateChunk(int chunkX, int chunkZ)
    {
        if (TryGetChunk(chunkX, chunkZ, out Chunk chunk))
        {
            return chunk;
        }
        if (_generator is null)
        {
            throw new InvalidOperationException($"chunk ({chunkX}, {chunkZ}) is outside the bounded world");
        }

        GeneratedChunk generated = _generator.Generate(chunkX, chunkZ);
        _chunks[(chunkX, chunkZ)] = generated.Chunk;
        foreach ((ResourceType type, int mapX, int mapZ) in generated.Fields)
        {
            AddField(type, mapX, mapZ);
        }
        foreach ((ResourceType type, int mapX, int mapZ) in generated.StarterFields)
        {
            AddField(type, mapX, mapZ, WorldGenerator.StarterFieldAmount);
        }
        foreach ((MotherlodeType kind, int mapX, int mapZ) in generated.Motherlodes)
        {
            AddMotherlode(kind, mapX, mapZ);
        }
        DiscoverChunkWithoutFog(generated.Chunk);
        if (!World.Fog)
        {
            int fine = Chunk.Size * FineCellsPerMapCell;
            _walk.CellsChanged(chunkX * fine, chunkZ * fine, (chunkX + 1) * fine - 1, (chunkZ + 1) * fine - 1, opened: true);
        }
        ChunkGenerated?.Invoke(chunkX, chunkZ);
        return generated.Chunk;
    }

    /// <summary>The chunk holding an in-bounds map cell (generated on demand) and the cell's index in it.</summary>
    private (Chunk Chunk, int X, int Z) Cell(int mapX, int mapZ)
    {
        int cx = Chunk.Of(mapX);
        int cz = Chunk.Of(mapZ);
        return (GetOrGenerateChunk(cx, cz), mapX - Chunk.Origin(cx), mapZ - Chunk.Origin(cz));
    }
}
