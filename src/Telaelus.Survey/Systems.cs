using System;
using System.Globalization;
using System.Linq;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;

namespace Telaelus.Survey;

/// <summary>Prints a server's solar systems: a line each, or one in full.</summary>
public static class Systems
{
    /// <summary>A line per system: its id, name, planets by kind in orbit order (* marks the default start planet), and field count.</summary>
    public static int PrintList(int serverSeed, int first, int last)
    {
        if (first < 0 || last < first || last >= SystemKey.Count)
        {
            Console.Error.WriteLine($"--ids takes a range within 0-{SystemKey.Count - 1}.");
            return 2;
        }
        for (int id = first; id <= last; id++)
        {
            var key = new SystemKey(serverSeed, (ushort)id);
            SystemLayout layout = SystemGenerator.Layout(key);
            string planets = string.Join(", ", layout.PlanetBodies.Select(p => PlanetKinds.Name(p.Kind) + (p == layout.DefaultStartPlanet ? "*" : "")));
            Console.WriteLine($"{id,5}  {key.Name,-21} {layout.Fields.Count} fields  {planets}");
        }
        return 0;
    }

    /// <summary>One system in full, by its id or name.</summary>
    public static int PrintOne(int serverSeed, string idOrName)
    {
        SystemKey key;
        if (ushort.TryParse(idOrName, NumberStyles.None, CultureInfo.InvariantCulture, out ushort id))
        {
            key = new SystemKey(serverSeed, id);
        }
        else if (!SystemKey.TryFind(serverSeed, idOrName, out key))
        {
            Console.Error.WriteLine($"No system \"{idOrName}\" on server seed {serverSeed}.");
            return 1;
        }
        SystemLayout layout = SystemGenerator.Layout(key);
        Console.WriteLine($"System: {key}");
        foreach (PlanetBody planet in layout.PlanetBodies)
        {
            string line = $"  {planet.Name,-4} {PlanetKinds.Name(planet.Kind),-10} orbit {Km(SpacePos.Distance(SystemGenerator.StarPosition, planet.Center))}, radius {Km(planet.Radius)}";
            if (PlanetKinds.Landable(planet.Kind))
            {
                line += $", world seed {Session.PlanetSeed(key, planet.Index)}, day {Session.DaySeconds(planet.Radius):0} s";
            }
            Console.WriteLine(line + (planet == layout.DefaultStartPlanet ? "  (default start)" : ""));
        }
        foreach (AsteroidField field in layout.Fields)
        {
            int ships = SystemGenerator.Patrol(key, field).Ships;
            Console.WriteLine($"  {field.Name} {Km(SpacePos.Distance(SystemGenerator.StarPosition, field.Center))} from the star, patrol of {ships}" + (field.Near ? $", near {layout.DefaultStartPlanet!.Name}" : ""));
        }
        return 0;
    }

    private static string Km(double meters) => (meters / 1000.0).ToString("N0", CultureInfo.InvariantCulture) + " km";
}
