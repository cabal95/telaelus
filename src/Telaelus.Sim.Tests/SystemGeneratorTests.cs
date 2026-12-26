using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Tests;

/// <summary>The system generator: the same system for a key, always, and what it rolls.</summary>
public class SystemGeneratorTests
{
    private static readonly IReadOnlyList<SystemLayout> Many = Enumerable.Range(0, 1_000)
        .Select(id => SystemGenerator.Layout(new SystemKey(1, (ushort)id))).ToList();

    /// <summary>How far a position may be from its recorded one (m), and any other number from its own.</summary>
    private const double PositionTolerance = 0.01;
    private const double NumberTolerance = 1e-4;

    /// <summary>
    /// What 50 systems hold, against a recorded sample: names, kinds, and counts exactly, and numbers
    /// nearly, since the last digits of sines and powers differ between processors and operating
    /// systems. If it breaks by mistake, every player's systems have moved; if on purpose, raise
    /// SaveFormat.Version with the new sample, since saves name planets, fields, and rocks by index.
    /// </summary>
    [Fact]
    public void TheSameKey_MakesTheSameSystem_Always()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        string[] recorded = File.ReadAllLines(Path.Combine(folder, "systems.txt"));
        List<string> made = Describe();
        int lines = Math.Max(recorded.Length, made.Count);
        for (int i = 0; i < lines; i++)
        {
            string expected = i < recorded.Length ? recorded[i] : "(no line)";
            string actual = i < made.Count ? made[i] : "(no line)";
            if (!Matches(expected, actual))
            {
                string path = Path.Combine(folder, "systems.actual.txt");
                File.WriteAllText(path, string.Join('\n', made) + '\n');
                Assert.Fail($"Line {i + 1} of systems.txt differs.\nRecorded: {expected}\nMade:     {actual}\nIf the systems were meant to change, copy {path} over Fixtures/systems.txt and raise SaveFormat.Version.");
            }
        }
    }

    [Theory]
    [InlineData("rock 0 True | 100.5 2 | 0.5", "rock 0 True | 100.509 2 | 0.50009", true)]
    [InlineData("rock 0 True | 100.5 2 | 0.5", "rock 0 True | 100.52 2 | 0.5", false)]
    [InlineData("rock 0 True | 100.5 2 | 0.5", "rock 0 True | 100.5 2 | 0.5002", false)]
    [InlineData("rock 0 True | 100.5 2 | 0.5", "rock 0 False | 100.5 2 | 0.5", false)]
    [InlineData("rock 0 True | 100.5 2 | 0.5", "rock 0 True | 100.5 | 0.5", false)]
    [InlineData("rock 0 True | 100.5 2 | 0.5", "rock 0 True | 100.5 2 | NaN", false)]
    [InlineData("rock 0 True | 100.5 2 | 0.5", "(no line)", false)]
    public void ASampleLine_MatchesNearNumbers_AndExactWords(string expected, string actual, bool matches)
    {
        Assert.Equal(matches, Matches(expected, actual));
    }

    /// <summary>Whether two sample lines ("words | positions | other numbers") are the same within the tolerances.</summary>
    private static bool Matches(string expected, string actual)
    {
        string[] a = expected.Split(" | ");
        string[] b = actual.Split(" | ");
        return a.Length == 3 && b.Length == 3 && a[0] == b[0] && Near(a[1], b[1], PositionTolerance) && Near(a[2], b[2], NumberTolerance);
    }

    private static bool Near(string expected, string actual, double tolerance)
    {
        double[] a = Numbers(expected);
        double[] b = Numbers(actual);
        return a.Length == b.Length && a.Zip(b).All(pair => Math.Abs(pair.First - pair.Second) <= tolerance);
    }

    private static double[] Numbers(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(n => double.Parse(n, CultureInfo.InvariantCulture)).ToArray();

    /// <summary>
    /// 50 systems as sample lines. Of a field's rocks only the first, middle, and last are listed:
    /// they come from one random stream, so a draw added or lost moves the last.
    /// </summary>
    private static List<string> Describe()
    {
        var lines = new List<string>();
        void Add(FormattableString words, double[] positions, double[] numbers) =>
            lines.Add($"{words.ToString(CultureInfo.InvariantCulture)} | {Join(positions)} | {Join(numbers)}");
        string Join(double[] numbers) => string.Join(' ', numbers.Select(n => n.ToString("R", CultureInfo.InvariantCulture)));
        double[] Place(SpacePos p) => [p.X, p.Y, p.Z];
        double[] Turn(Quaternion q) => [q.X, q.Y, q.Z, q.W];
        double[] Way(Vector3 v) => [v.X, v.Y, v.Z];

        for (int id = 0; id < 50; id++)
        {
            var key = new SystemKey(id % 5, (ushort)(id * 1_301));
            SystemLayout layout = SystemGenerator.Layout(key);
            Add($"system {id} start {layout.DefaultStartPlanet?.Index ?? -1} points {layout.Points.Count}", [], []);
            foreach (PlanetBody planet in layout.PlanetBodies)
            {
                PlanetLook look = planet.Look;
                Add($"planet {planet.Index} {planet.Name} {planet.Kind} map {look.Variant} palette {look.Palette} clouds {look.Clouds} bands {look.Bands} rings {look.Rings}",
                    [.. Place(planet.Center), planet.Radius],
                    [look.Turn, look.Tilt, look.TiltToward, look.Hue, look.Lightness, look.Level, look.CloudCover, look.CloudTurn, look.RingInner, look.RingOuter]);
            }
            foreach (AsteroidField field in layout.Fields)
            {
                PatrolSpec patrol = SystemGenerator.Patrol(key, field);
                List<RockSpec> rocks = SystemGenerator.Rocks(key, field);
                Add($"field {field.Index} {field.Name} near {field.Near} rocks {rocks.Count} dynamic {rocks.Count(r => r.Dynamic)}", Place(field.Center), Turn(field.Rotation));
                Add($"patrol ships {patrol.Ships}", [.. patrol.Waypoints.SelectMany(Place)], [patrol.Phase, .. Way(patrol.Up)]);
                foreach (int i in new[] { 0, rocks.Count / 2, rocks.Count - 1 })
                {
                    RockSpec rock = rocks[i];
                    Add($"rock {i} points {rock.Points.Length} dynamic {rock.Dynamic}",
                        [.. Place(rock.Position), .. Way(rock.Points[0])],
                        [.. Turn(rock.Rotation), .. Way(rock.Velocity), .. Way(rock.Spin)]);
                }
            }
        }
        return lines;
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
