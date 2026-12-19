using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using Telaelus.Sim.Planets;

namespace Telaelus.Sim.Tests;

/// <summary>
/// Checks the sim's seam rules. Telaelus.Sim.dll's metadata may name only the plain Godot math
/// types: any engine object (anything derived from GodotObject) needs the native engine, and
/// without this test using one would crash the whole test run instead of failing a named test.
/// And shared sim code (the root folder and every top-level folder but Planets and Saves) never
/// names the planet namespace, so a planet sim and a space sim cannot come to depend on each other.
/// </summary>
public class SeamTests
{
    private static readonly HashSet<string> AllowedGodotTypes = new()
    {
        "Godot.Vector2",
        "Godot.Vector3",
        "Godot.Mathf"
    };

    [Fact]
    public void Sim_ReferencesOnlyGodotMathTypes()
    {
        string path = typeof(Simulation).Assembly.Location;
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        MetadataReader reader = pe.GetMetadataReader();

        var godotTypes = new SortedSet<string>();
        foreach (TypeReferenceHandle handle in reader.TypeReferences)
        {
            TypeReference type = reader.GetTypeReference(handle);
            if (type.ResolutionScope.Kind != HandleKind.AssemblyReference)
            {
                continue;
            }

            var scope = (AssemblyReferenceHandle)type.ResolutionScope;
            string assembly = reader.GetString(reader.GetAssemblyReference(scope).Name);
            if (assembly == "GodotSharp")
            {
                godotTypes.Add($"{reader.GetString(type.Namespace)}.{reader.GetString(type.Name)}");
            }
        }

        string[] disallowed = godotTypes.Where(name => !AllowedGodotTypes.Contains(name)).ToArray();
        Assert.True(
            disallowed.Length == 0,
            $"Telaelus.Sim references Godot types outside the math allow-list: {string.Join(", ", disallowed)}");
    }

    /// <summary>Top-level sim folders allowed to use planet code: the planets themselves and the save file that holds them.</summary>
    private static readonly HashSet<string> PlanetUsers = new()
    {
        "Planets",
        "Saves"
    };

    [Fact]
    public void SharedCode_NeverNamesPlanets()
    {
        string sim = Path.Combine(RepoRoot(), "src", "Telaelus.Sim");
        var offenders = new List<string>();
        foreach (string file in Directory.EnumerateFiles(sim, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(sim, file).Replace('\\', '/');
            int slash = relative.IndexOf('/');
            string top = slash < 0 ? "" : relative[..slash];
            if (PlanetUsers.Contains(top) || top is "obj" or "bin")
            {
                continue;
            }
            // Comments and strings may mention planets; code may not.
            string code = Regex.Replace(File.ReadAllText(file), CommentOrString, " ", RegexOptions.Singleline);
            if (Regex.IsMatch(code, @"\bPlanets\b"))
            {
                offenders.Add(relative);
            }
        }
        Assert.True(offenders.Count == 0, $"Shared sim code names Telaelus.Sim.Planets: {string.Join(", ", offenders)}");
    }

    private const string CommentOrString = @"//[^\n]*|/\*.*?\*/|""(?:\\.|[^""\\\n])*""";

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Telaelus.slnx")))
        {
            dir = dir.Parent;
        }
        Assert.NotNull(dir);
        return dir.FullName;
    }
}
