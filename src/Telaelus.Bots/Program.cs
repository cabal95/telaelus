using System;
using System.Collections.Generic;
using Telaelus.Bots.Planning;
using Telaelus.Sim;

namespace Telaelus.Bots;

/// <summary>
/// Engine-free tools that plan and (later) play the game to test balance. Commands:
/// <c>bom</c> prints what a goal costs, worked out from the definitions alone.
/// </summary>
public static class Program
{
    private const string Usage =
        "Usage: dotnet run --project src/Telaelus.Bots -- <command> [options]\n"
        + "Commands:\n"
        + "  bom [--goal <goal>] [--prefer <resource>]... [--json]\n"
        + "      What a goal costs: buildings, research, items, and raw resources.\n"
        + "      --goal    launch (default), tier:<n>, item:<resource>:<count>, building:<type>[:<level>]\n"
        + "      --prefer  a resource to pick wherever it is an option (\"Charcoal\"); repeatable\n"
        + "      --json    print JSON instead of Markdown";

    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }
        switch (args[0])
        {
            case "bom":
                return Bom(args[1..]);
            default:
                Console.Error.WriteLine(Usage);
                return 2;
        }
    }

    private static int Bom(string[] args)
    {
        Goal goal = new LaunchGoal();
        var preferred = new List<ResourceType>();
        bool json = false;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                string value = i + 1 < args.Length ? args[i + 1] : "";
                switch (args[i])
                {
                    case "--goal":
                        goal = Goal.Parse(value);
                        i++;
                        break;
                    case "--prefer":
                        preferred.Add(ParsePreference(value));
                        i++;
                        break;
                    case "--json":
                        json = true;
                        break;
                    default:
                        Console.Error.WriteLine(Usage);
                        return 2;
                }
            }
        }
        catch (FormatException error)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }

        BillOfMaterials bom = BillOfMaterials.For(goal, new InputPreferences(preferred));
        Console.WriteLine(json ? BomReport.Json(bom) : BomReport.Markdown(bom));
        return 0;
    }

    /// <summary>A resource that is an option somewhere: an alternative recipe input or a fuel.</summary>
    private static ResourceType ParsePreference(string text)
    {
        if (Names.FindResource(text) is not ResourceType resource)
        {
            throw new FormatException($"Unknown resource \"{text}\". Resources: {Names.AllResources()}");
        }
        if (!InputOptions.IsOption(resource))
        {
            throw new FormatException(
                $"{Names.Of(resource)} is never an option. Options: {string.Join(", ", InputOptions.All())}");
        }
        return resource;
    }
}
