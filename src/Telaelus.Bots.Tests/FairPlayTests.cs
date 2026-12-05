using System.Collections.Generic;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Telaelus.Bots.Bot;

namespace Telaelus.Bots.Tests;

/// <summary>
/// The bots play fair: Telaelus.Bots.dll never touches the sim's debug tools. Read from the
/// assembly's metadata, so any use fails here by name.
/// </summary>
public class FairPlayTests
{
    [Fact]
    public void BotsNeverUseTheDebugTools()
    {
        using FileStream stream = File.OpenRead(typeof(PlannerBot).Assembly.Location);
        using var pe = new PEReader(stream);
        MetadataReader reader = pe.GetMetadataReader();

        var used = new List<string>();
        foreach (TypeReferenceHandle handle in reader.TypeReferences)
        {
            TypeReference type = reader.GetTypeReference(handle);
            if (reader.GetString(type.Name) == "DebugTools")
            {
                used.Add("Simulation.DebugTools");
            }
        }
        foreach (MemberReferenceHandle handle in reader.MemberReferences)
        {
            MemberReference member = reader.GetMemberReference(handle);
            if (member.Parent.Kind != HandleKind.TypeReference)
            {
                continue;
            }
            TypeReference parent = reader.GetTypeReference((TypeReferenceHandle)member.Parent);
            string parentName = reader.GetString(parent.Name);
            string name = reader.GetString(member.Name);
            if ((parentName == "Simulation" && name is "get_Debug" or "Debug") || parentName == "DebugTools")
            {
                used.Add($"{parentName}.{name}");
            }
        }

        Assert.True(used.Count == 0, $"Telaelus.Bots uses the sim's debug tools: {string.Join(", ", used)}");
    }
}
