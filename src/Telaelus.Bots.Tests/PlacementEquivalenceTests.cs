using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Telaelus.Bots.Bot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Saves;
using Placement = Telaelus.Bots.Bot.Placement;

namespace Telaelus.Bots.Tests;

/// <summary>
/// The placement search finds the same spot, and draws the same numbers from the Ties stream, as
/// the plain search it replaced (kept here as the reference: every candidate in the circle,
/// sorted, searched once avoiding Sand and once not).
/// </summary>
public class PlacementEquivalenceTests
{
    private static readonly BuildingType[] Types =
    {
        BuildingType.Mine,
        BuildingType.Warehouse,
        BuildingType.WaterPump,
        BuildingType.SandCollector,
        BuildingType.SmallHub,
        BuildingType.Relay,
        BuildingType.BurnerGenerator,
        BuildingType.WaterWheel
    };

    private static readonly float[] Radii =
    {
        6f,
        20f,
        40f,
        80f
    };

    private static Simulation Loaded()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "seed2-oil-stranded.save");
        return Simulation.FromSave(SaveFormat.Read(File.ReadAllBytes(path)).Sim);
    }

    private static IEnumerable<Vector3> Centers(Simulation sim)
    {
        Vector3 hq = sim.Buildings.First(b => b.Def.Storage == StorageRole.Hq).Position;
        yield return hq;
        yield return hq + new Vector3(37.3f, 0f, -12.6f);
        yield return hq + new Vector3(-55.5f, 0f, 41f);
        yield return hq + new Vector3(90f, 0f, 90f);
    }

    [Fact]
    public void Find_MatchesThePlainSearch_SpotAndDraws()
    {
        Simulation sim = Loaded();
        int compared = 0;
        int found = 0;
        foreach (BuildingType type in Types)
        {
            foreach (Vector3 center in Centers(sim))
            {
                foreach (float radius in Radii)
                {
                    foreach (bool online in new[] { true, false })
                    {
                        var expectedRandom = new BotRandom(7);
                        var actualRandom = new BotRandom(7);
                        Spot? expected = Reference.Find(sim, expectedRandom, type, center, radius, online, null);
                        Spot? actual = Placement.Find(sim, actualRandom, type, center, radius, online);

                        Assert.Equal(expected, actual);
                        Assert.Equal(expectedRandom.Pick(BotStream.Ties, 1000), actualRandom.Pick(BotStream.Ties, 1000));
                        compared++;
                        found += expected is null ? 0 : 1;
                    }
                }
            }
        }
        Assert.True(found > compared / 4, $"only {found} of {compared} searches found a spot");
        Assert.True(found < compared, "every search found a spot: none tested the failing path");
    }

    [Fact]
    public void Find_PastAMinimum_MatchesThePlainSearch_WhenTheInnerCircleHasNoSpot()
    {
        Simulation sim = Loaded();
        int compared = 0;
        foreach (BuildingType type in Types)
        {
            foreach (Vector3 center in Centers(sim))
            {
                for (int i = 0; i + 1 < Radii.Length; i++)
                {
                    float inner = Radii[i];
                    float outer = Radii[i + 1];
                    if (Reference.Find(sim, new BotRandom(7), type, center, inner, false, null) is not null)
                    {
                        continue;
                    }
                    foreach (bool online in new[] { true, false })
                    {
                        var expectedRandom = new BotRandom(7);
                        var actualRandom = new BotRandom(7);
                        Spot? expected = Reference.Find(sim, expectedRandom, type, center, outer, online, null);
                        Spot? actual = Placement.Find(sim, actualRandom, type, center, outer, online, minDistance: inner);

                        Assert.Equal(expected, actual);
                        Assert.Equal(expectedRandom.Pick(BotStream.Ties, 1000), actualRandom.Pick(BotStream.Ties, 1000));
                        compared++;
                    }
                }
            }
        }
        Assert.True(compared > 10, $"only {compared} searches past an empty inner circle");
    }

    [Fact]
    public void Find_CountsEachSearch_ByBuildingPurposeAndOutcome()
    {
        Simulation sim = Loaded();
        Vector3 hq = Centers(sim).First();
        var log = new SearchLog();

        Placement.Find(sim, new BotRandom(1), BuildingType.Warehouse, hq, 40f, requireOnline: true, log: log, purpose: "adds Cargo space");
        Placement.Find(sim, new BotRandom(1), BuildingType.Warehouse, hq, 40f, requireOnline: true, log: log, purpose: "adds Cargo space");
        Placement.Find(sim, new BotRandom(1), BuildingType.SandCollector, hq + new Vector3(500f, 0f, 500f), 6f, requireOnline: false, log: log, purpose: "more Sand");

        IReadOnlyList<SearchRow> rows = log.Rows();
        SearchRow warehouse = Assert.Single(rows, r => r.Building == "Warehouse");
        Assert.Equal(("adds Cargo space", "found online", 2), (warehouse.Purpose, warehouse.Outcome, warehouse.Count));
        SearchRow sand = Assert.Single(rows, r => r.Building == "Sand Collector");
        Assert.Equal(("more Sand", "none", 1), (sand.Purpose, sand.Outcome, sand.Count));
    }

    /// <summary>The placement search as it was before it searched in one pass by rings.</summary>
    private static class Reference
    {
        private const int MaxTies = 8;

        private static readonly Facing[] Facings =
        {
            Facing.South,
            Facing.East
        };

        private static readonly Facing[] AllFacings =
        {
            Facing.South,
            Facing.East,
            Facing.North,
            Facing.West
        };

        public static Spot? Find(Simulation sim, BotRandom random, BuildingType type, Vector3 center, float radius,
            bool requireOnline, Func<Spot, Vector3, bool>? accept)
        {
            if (BuildingDefs.For(type).Placement != Telaelus.Sim.Planets.Buildings.Placement.OnSand
                && Search(sim, random, type, center, radius, requireOnline, accept, avoidSand: true) is Spot clear)
            {
                return clear;
            }
            return Search(sim, random, type, center, radius, requireOnline, accept, avoidSand: false);
        }

        private static bool OnSand(Simulation sim, BuildingDef def, Spot spot)
        {
            (int width, int depth) = def.Footprint(spot.Facing);
            for (int x = spot.X; x < spot.X + width; x++)
            {
                for (int z = spot.Z; z < spot.Z + depth; z++)
                {
                    if (sim.TerrainAt(x, z) == TerrainType.Sand)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static Spot? Search(Simulation sim, BotRandom random, BuildingType type, Vector3 center, float radius,
            bool requireOnline, Func<Spot, Vector3, bool>? accept, bool avoidSand)
        {
            BuildingDef def = BuildingDefs.For(type);
            var candidates = new List<(float Distance, Spot Spot)>();
            int reach = (int)MathF.Ceiling(radius) + Math.Max(def.Width, def.Depth);
            int cx = (int)MathF.Floor(center.X);
            int cz = (int)MathF.Floor(center.Z);
            foreach (Facing facing in def.Placement is Telaelus.Sim.Planets.Buildings.Placement.FacingWater or Telaelus.Sim.Planets.Buildings.Placement.FacingRiver ? AllFacings : Facings)
            {
                (int width, int depth) = def.Footprint(facing);
                for (int x = cx - reach; x <= cx + reach; x++)
                {
                    for (int z = cz - reach; z <= cz + reach; z++)
                    {
                        float dx = x + width * 0.5f - center.X;
                        float dz = z + depth * 0.5f - center.Z;
                        float distance = MathF.Sqrt(dx * dx + dz * dz);
                        if (distance <= radius)
                        {
                            candidates.Add((distance, new Spot(x, z, facing)));
                        }
                    }
                }
            }
            candidates.Sort((a, b) =>
            {
                int byDistance = a.Distance.CompareTo(b.Distance);
                if (byDistance != 0)
                {
                    return byDistance;
                }
                return (a.Spot.X, a.Spot.Z, a.Spot.Facing).CompareTo((b.Spot.X, b.Spot.Z, b.Spot.Facing));
            });

            var found = new List<Spot>();
            float first = -1f;
            foreach ((float distance, Spot spot) in candidates)
            {
                if (first >= 0f && distance > first * 1.1f + 0.5f)
                {
                    break;
                }
                if ((avoidSand && OnSand(sim, def, spot)) || !Placement.Fits(sim, type, spot, requireOnline, accept))
                {
                    continue;
                }
                if (first < 0f)
                {
                    first = distance;
                }
                found.Add(spot);
                if (found.Count >= MaxTies)
                {
                    break;
                }
            }
            return found.Count == 0 ? null : found[random.Pick(BotStream.Ties, found.Count)];
        }
    }
}
