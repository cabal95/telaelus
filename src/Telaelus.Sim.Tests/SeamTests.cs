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
/// And shared sim code (the root folder and every top-level folder but Planets, Saves, and
/// Sessions) never names the planet namespace, planet code never names space or sessions, and space
/// code never names sessions: a planet sim and a space sim cannot come to depend on each other, and
/// only the session layer owns both.
/// </summary>
public class SeamTests
{
    private static readonly HashSet<string> AllowedGodotTypes = new()
    {
        "Godot.Vector2",
        "Godot.Vector3",
        "Godot.Quaternion",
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

    /// <summary>Top-level sim folders allowed to use planet code: the planets themselves, the save file that holds them, and the session that owns them.</summary>
    private static readonly HashSet<string> PlanetUsers = new()
    {
        "Planets",
        "Saves",
        "Sessions"
    };

    [Fact]
    public void SharedCode_NeverNamesPlanets()
    {
        string[] offenders = FilesNaming(top => !PlanetUsers.Contains(top), @"\bPlanets\b");
        Assert.True(offenders.Length == 0, $"Shared sim code names Telaelus.Sim.Planets: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void PlanetCode_NeverNamesSpaceOrSessions()
    {
        string[] offenders = FilesNaming(top => top == "Planets", @"\bSim\.Space\b|\bSessions\b");
        Assert.True(offenders.Length == 0, $"Planet code names Telaelus.Sim.Space or Sessions: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void SpaceCode_NeverNamesSessions()
    {
        string[] offenders = FilesNaming(top => top == "Space", @"\bSessions\b");
        Assert.True(offenders.Length == 0, $"Space code names Telaelus.Sim.Sessions: {string.Join(", ", offenders)}");
    }

    /// <summary>The sim's files, under the top-level folders picked, whose code (not comments or strings) matches a pattern.</summary>
    private static string[] FilesNaming(Func<string, bool> inFolder, string pattern)
    {
        string sim = Path.Combine(RepoRoot(), "src", "Telaelus.Sim");
        var offenders = new List<string>();
        foreach (string file in Directory.EnumerateFiles(sim, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(sim, file).Replace('\\', '/');
            int slash = relative.IndexOf('/');
            string top = slash < 0 ? "" : relative[..slash];
            if (!inFolder(top) || top is "obj" or "bin")
            {
                continue;
            }
            string code = Regex.Replace(File.ReadAllText(file), CommentOrString, " ", RegexOptions.Singleline);
            if (Regex.IsMatch(code, pattern))
            {
                offenders.Add(relative);
            }
        }
        return offenders.ToArray();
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
