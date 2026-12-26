using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Tests;

/// <summary>The system generator: the same system for a key, always, and what it rolls.</summary>
public class SystemGeneratorTests
{
    private static readonly IReadOnlyList<SystemLayout> Many = Enumerable.Range(0, 1_000)
        .Select(id => SystemGenerator.Layout(new SystemKey(1, (ushort)id))).ToList();

    /// <summary>
    /// Everything 50 systems hold, as one hash. If it breaks by mistake, every player's systems have
    /// moved; if on purpose, raise SaveFormat.Version with the new hash, since saves name planets,
    /// fields, and rocks by index.
    /// </summary>
    [Fact]
    public void TheSameKey_MakesTheSameSystem_Always()
    {
        Assert.Equal("3621CE2FEBE63C0F", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Describe())))[..16]);
    }

    private static string Describe()
    {
        var text = new StringBuilder();
        void Add(FormattableString part) => text.Append(part.ToString(CultureInfo.InvariantCulture)).Append(';');
        void Place(SpacePos p) => Add($"{p.X:R} {p.Y:R} {p.Z:R}");
        void Turn(Quaternion q) => Add($"{q.X:R} {q.Y:R} {q.Z:R} {q.W:R}");
        void Way(Vector3 v) => Add($"{v.X:R} {v.Y:R} {v.Z:R}");

        for (int id = 0; id < 50; id++)
        {
            var key = new SystemKey(id % 5, (ushort)(id * 1_301));
            SystemLayout layout = SystemGenerator.Layout(key);
            Add($"{layout.DefaultStartPlanet?.Index ?? -1} {layout.Points.Count}");
            foreach (PlanetBody planet in layout.PlanetBodies)
            {
                Add($"{planet.Index} {planet.Name} {planet.Kind} {planet.Radius:R} {planet.Look}");
                Place(planet.Center);
            }
            foreach (AsteroidField field in layout.Fields)
            {
                Add($"{field.Index} {field.Name} {field.Near}");
                Place(field.Center);
                Turn(field.Rotation);
                PatrolSpec patrol = SystemGenerator.Patrol(key, field);
                Add($"{patrol.Ships} {patrol.Phase:R}");
                Way(patrol.Up);
                foreach (SpacePos waypoint in patrol.Waypoints)
                {
                    Place(waypoint);
                }
                foreach (RockSpec rock in SystemGenerator.Rocks(key, field))
                {
                    Add($"{rock.Points.Length} {rock.Dynamic}");
                    Way(rock.Points[0]);
                    Place(rock.Position);
                    Turn(rock.Rotation);
                    Way(rock.Velocity);
                    Way(rock.Spin);
                }
            }
        }
        return text.ToString();
    }

    [Fact]
    public void Planets_RangeFromOneToSix_OfEveryKind_AndSomeSystemsHaveNoLandableOne()
    {
        Assert.Equal(Enumerable.Range(1, 6).ToHashSet(), Many.Select(l => l.PlanetBodies.Count).ToHashSet());
        Assert.Equal(Enum.GetValues<PlanetKind>().ToHashSet(), Many.SelectMany(l => l.PlanetBodies).Select(p => p.Kind).ToHashSet());
        Assert.Contains(Many, l => l.PlanetBodies.All(p => !p.Landable));
    }

    [Fact]
    public void Planets_SitInOrder_InTheirRange_WithTheirKindsSizes()
    {
        foreach (SystemLayout layout in Many)
        {
            double previous = 0;
            foreach (PlanetBody planet in layout.PlanetBodies)
            {
                double orbit = SpacePos.Distance(planet.Center, SystemGenerator.StarPosition);
                Assert.InRange(orbit, SystemGenerator.InnerOrbit, SystemGenerator.OuterOrbit);
                Assert.True(orbit > previous * 1.45, $"orbit {orbit:E2} too near {previous:E2}");
                previous = orbit;
                (float min, float max) = PlanetKinds.Radius(planet.Kind);
                Assert.InRange(planet.Radius, min, max);
                double tilt = Math.Asin(planet.Center.Y / orbit) * 180 / Math.PI;
                Assert.InRange(Math.Abs(tilt), 0, SystemGenerator.MaxTilt + 1e-6);
            }
            Assert.Equal(new[] { "I", "II", "III", "IV", "V", "VI" }.Take(layout.PlanetBodies.Count), layout.PlanetBodies.Select(p => p.Name));
        }
    }

    [Fact]
    public void TheDefaultStartPlanet_IsTheInnermostTemperateOne_ElseTheInnermostLandableOne_ElseNone()
    {
        int temperate = 0;
        int barren = 0;
        int ice = 0;
        int none = 0;
        foreach (SystemLayout layout in Many)
        {
            List<PlanetKind> kinds = layout.PlanetBodies.Select(p => p.Kind).ToList();
            int at = kinds.IndexOf(PlanetKind.Temperate);
            if (at >= 0)
            {
                temperate++;
            }
            else if ((at = kinds.FindIndex(k => k is PlanetKind.Barren or PlanetKind.Ice)) >= 0)
            {
                barren += kinds[at] == PlanetKind.Barren ? 1 : 0;
                ice += kinds[at] == PlanetKind.Ice ? 1 : 0;
            }
            else
            {
                none++;
            }
            Assert.Equal(at, layout.DefaultStartPlanet?.Index ?? -1);
        }
        Assert.True(temperate > 0 && barren > 0 && ice > 0 && none > 0, $"{temperate} Temperate, {barren} Barren, {ice} Ice, {none} none");
    }

    [Fact]
    public void FieldA_IsAheadOfTheDefaultStartPlanetsLaunchPoint_WithALonePatrolShip_AndNoOtherFieldIsNear()
    {
        for (int id = 0; id < Many.Count; id++)
        {
            SystemLayout layout = Many[id];
            Assert.Equal(new[] { "Field A", "Field B", "Field C", "Field D" }.Take(layout.Fields.Count), layout.Fields.Select(f => f.Name));
            Assert.All(layout.Fields.Skip(1), f => Assert.False(f.Near));
            AsteroidField first = layout.Fields[0];
            Assert.Equal(layout.DefaultStartPlanet is not null, first.Near);
            if (layout.DefaultStartPlanet is PlanetBody start)
            {
                SpacePos launch = SystemGenerator.LaunchPointOver(start);
                Assert.Equal(SystemGenerator.FieldDistance + SystemGenerator.FieldSize.Z / 2f, SpacePos.Distance(launch, first.Center), 0.01);
                Assert.Equal(launch.Y, first.Center.Y, 0.01);
                Assert.True(StarSystem.AltitudeOver(start, first.Center) > SystemGenerator.FieldSize.Y, "Field A dips into its planet");
                Assert.Equal(1, SystemGenerator.Patrol(new SystemKey(1, (ushort)id), first).Ships);
            }
        }
    }

    [Fact]
    public void Fields_AreTwoToFour_AndNoArrivalSpheresOverlap_ExceptANearFieldInsideItsPlanets()
    {
        Assert.Equal(new HashSet<int> { 2, 3, 4 }, Many.Select(l => l.Fields.Count).ToHashSet());
        foreach (SystemLayout layout in Many)
        {
            IReadOnlyList<PointOfInterest> points = layout.Points;
            for (int i = 0; i < points.Count; i++)
            {
                for (int j = i + 1; j < points.Count; j++)
                {
                    PointOfInterest a = points[i];
                    PointOfInterest b = points[j];
                    if (a.Planet is PlanetBody planet && planet == layout.DefaultStartPlanet && b.Name == "Field A")
                    {
                        continue;
                    }
                    Assert.True(SpacePos.Distance(a.Center, b.Center) > a.ArrivalRadius + b.ArrivalRadius, $"{a.Name} and {b.Name} overlap");
                }
            }
        }
    }

    [Fact]
    public void OnlyALandablePlanet_HasALandingZone_AndAltitudeIsFromTheNearestPlanet()
    {
        int id = Enumerable.Range(0, Many.Count).First(i => Many[i].DefaultStartPlanet is not null && Many[i].PlanetBodies.Any(p => !p.Landable));
        using var system = new StarSystem(new SystemKey(1, (ushort)id));
        system.PlaceShipAtLaunch(ShipDef.Scout);
        PlanetBody other = system.PlanetBodies.First(p => !p.Landable);

        system.MoveShip(other.Center + new Vector3(0f, other.Radius + 5_000f, 0f), Quaternion.Identity, Vector3.Zero);

        Assert.Equal(other, system.NearestPlanet);
        Assert.Equal(5_000, system.Altitude, 1.0);
        Assert.False(system.InLandingZone);

        system.MoveShip(system.Start().Center + new Vector3(0f, system.Start().Radius + 5_000f, 0f), Quaternion.Identity, Vector3.Zero);
        Assert.True(system.InLandingZone);
    }

    [Fact]
    public void ASystemWithNoLandablePlanet_IsMadeAndSteps()
    {
        int id = Enumerable.Range(0, Many.Count).First(i => Many[i].PlanetBodies.All(p => !p.Landable));
        using var system = new StarSystem(new SystemKey(1, (ushort)id));

        system.PlaceShipAtLaunch(ShipDef.Scout, system.PlanetBodies[0]);
        system.Step(1f / 30f);

        Assert.Null(system.LandingPlanet);
        Assert.Equal(system.Layout.Fields.Count, system.Patrols.Count);
    }
}
