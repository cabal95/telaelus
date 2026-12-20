using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Tests;

/// <summary>The system generator: the same system for a seed, Home and Field A as before, and what it rolls.</summary>
public class SystemGeneratorTests
{
    private static readonly IReadOnlyList<SystemLayout> Many = Enumerable.Range(1, 400).Select(SystemGenerator.Layout).ToList();

    /// <summary>
    /// Every planet's place, kind, and size, every field, and every point of seeds 1 to 50, as one
    /// hash. Pinned before planets had looks, so rolling the looks provably changed none of it.
    /// </summary>
    [Fact]
    public void Systems_AreAsBeforeTheirLooks()
    {
        var text = new System.Text.StringBuilder();
        foreach (int seed in Enumerable.Range(1, 50))
        {
            SystemLayout layout = SystemGenerator.Layout(seed);
            foreach (PlanetBody planet in layout.PlanetBodies)
            {
                text.Append($"{planet.Index} {planet.Name} {planet.Kind} {planet.Center.X:R} {planet.Center.Y:R} {planet.Center.Z:R} {planet.Radius:R};");
            }
            foreach (AsteroidField field in layout.Fields)
            {
                text.Append($"{field.Name} {field.Center.X:R} {field.Center.Y:R} {field.Center.Z:R};");
            }
            text.Append(layout.Points.Count).Append('|');
        }
        byte[] hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.ToString()));

        Assert.Equal("95C7601A0401858B", Convert.ToHexString(hash)[..16]);
    }

    [Fact]
    public void TheSameSeed_MakesTheSameSystem()
    {
        SystemLayout a = SystemGenerator.Layout(5);
        SystemLayout b = SystemGenerator.Layout(5);

        Assert.Equal(a.PlanetBodies, b.PlanetBodies);
        Assert.Equal(a.Fields, b.Fields);
        Assert.Equal(a.Points, b.Points);
    }

    [Theory]
    // Values drawn by the generator as it was before the system grew (commit b748b6c).
    [InlineData(1, 0, 99998492.01147461, 219221.48791503906, -31065.978645324707, -0.36891237f, false)]
    [InlineData(1, 150, 99999183.70135498, 219791.865524292, -30288.82061767578, 0.5847815f, true)]
    [InlineData(7, 299, 99999877.93588257, 220319.0916748047, -31812.6435546875, -0.18717715f, true)]
    [InlineData(42, 0, 100001008.63861084, 219281.8145751953, -31748.963439941406, 0.05816473f, true)]
    [InlineData(42, 299, 100000679.72113037, 219356.6190185547, -31128.59994506836, 0.23167007f, false)]
    public void FieldARocks_AreExactlyAsBefore(int seed, int index, double x, double y, double z, float rotationX, bool dynamic)
    {
        SystemLayout layout = SystemGenerator.Layout(seed);
        RockSpec rock = SystemGenerator.Rocks(seed, layout.Fields[0])[index];

        Assert.Equal(new SpacePos(x, y, z), rock.Position);
        Assert.Equal(rotationX, rock.Rotation.X);
        Assert.Equal(dynamic, rock.Dynamic);
    }

    [Fact]
    public void Home_IsTheFirstPlanet_WhereItAlwaysWas_AndTheOnlyHome()
    {
        foreach (SystemLayout layout in Many)
        {
            PlanetBody home = layout.PlanetBodies[0];
            Assert.True(home.Home);
            Assert.Equal(PlanetKind.Temperate, home.Kind);
            Assert.Equal(SystemGenerator.PlanetCenter, home.Center);
            Assert.Equal(SystemGenerator.PlanetRadius, home.Radius);
            Assert.Single(layout.PlanetBodies, p => p.Home);
            Assert.Equal("Field A", layout.Fields[0].Name);
            Assert.Equal(SystemGenerator.FieldCenter, layout.Fields[0].Center);
        }
    }

    [Fact]
    public void RolledPlanets_RangeFromNoneToFive_OfEveryKind_AndSomeSystemsHaveNoLandableOne()
    {
        var counts = Many.Select(l => l.PlanetBodies.Count - 1).ToHashSet();
        Assert.Equal(Enumerable.Range(0, 6).ToHashSet(), counts);

        var kinds = Many.SelectMany(l => l.PlanetBodies.Skip(1)).Select(p => p.Kind).ToHashSet();
        Assert.Equal(Enum.GetValues<PlanetKind>().ToHashSet(), kinds);

        Assert.Contains(Many, l => l.PlanetBodies.Count > 1 && l.PlanetBodies.Skip(1).All(p => !p.Landable));
    }

    [Fact]
    public void RolledPlanets_SitInOrder_InTheirRange_WithTheirKindsSizes()
    {
        foreach (SystemLayout layout in Many)
        {
            double previous = 0;
            foreach (PlanetBody planet in layout.PlanetBodies.Skip(1))
            {
                double orbit = SpacePos.Distance(planet.Center, SystemGenerator.StarPosition);
                Assert.InRange(orbit, SystemGenerator.InnerOrbit, SystemGenerator.OuterOrbit);
                Assert.True(orbit > previous * 1.25, $"orbit {orbit:E2} too near {previous:E2}");
                previous = orbit;
                (float min, float max) = PlanetKinds.Radius(planet.Kind);
                Assert.InRange(planet.Radius, min, max);
                double tilt = Math.Asin(planet.Center.Y / orbit) * 180 / Math.PI;
                Assert.InRange(Math.Abs(tilt), 0, SystemGenerator.MaxTilt + 1e-6);
            }
            Assert.Equal(Enumerable.Range(2, layout.PlanetBodies.Count - 1).Select(Numeral), layout.PlanetBodies.Skip(1).Select(p => p.Name));
        }
    }

    [Fact]
    public void Fields_AreTwoToFour_AndNoArrivalSpheresOverlap_ExceptFieldAInsideHomes()
    {
        Assert.All(Many, l => Assert.InRange(l.Fields.Count, 2, 4));
        Assert.Contains(Many, l => l.Fields.Count == 4);
        foreach (SystemLayout layout in Many)
        {
            IReadOnlyList<PointOfInterest> points = layout.Points;
            for (int i = 0; i < points.Count; i++)
            {
                for (int j = i + 1; j < points.Count; j++)
                {
                    PointOfInterest a = points[i];
                    PointOfInterest b = points[j];
                    if (a.Planet is { Home: true } && b.Name == "Field A")
                    {
                        // Field A is 30 km ahead of the launch point, inside Home's arrival sphere, as it always was.
                        continue;
                    }
                    Assert.True(SpacePos.Distance(a.Center, b.Center) > a.ArrivalRadius + b.ArrivalRadius, $"{a.Name} and {b.Name} overlap");
                }
            }
        }
    }

    [Fact]
    public void OnlyHome_HasALandingZone_AndAltitudeIsFromTheNearestPlanet()
    {
        int seed = Enumerable.Range(1, 400).First(s => SystemGenerator.Layout(s).PlanetBodies.Count > 1);
        using var system = new StarSystem(seed);
        system.PlaceShipAtLaunch(ShipDef.Scout);
        PlanetBody other = system.PlanetBodies[1];

        system.MoveShip(other.Center + new Vector3(0f, other.Radius + 5_000f, 0f), Quaternion.Identity, Vector3.Zero);

        Assert.Equal(other, system.NearestPlanet);
        Assert.Equal(5_000, system.Altitude, 1.0);
        Assert.False(system.InLandingZone);

        system.MoveShip(system.Home.Center + new Vector3(0f, system.Home.Radius + 5_000f, 0f), Quaternion.Identity, Vector3.Zero);
        Assert.True(system.InLandingZone);
    }

    private static string Numeral(int n) => new[] { "I", "II", "III", "IV", "V", "VI" }[n - 1];
}
