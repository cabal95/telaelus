using System;
using System.IO;
using System.Linq;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Saves;

namespace Telaelus.Bots.Tests;

/// <summary>
/// Seed 2's launch run as it ended at 30 hours: Crude Oil found in a desert pocket northwest past the
/// central lake, four Outposts there offline, and mud on the straight line from the network toward them.
/// </summary>
public class RelayRouteTests
{
    private const string Stranded = "no spot for a Relay toward an Outpost";

    private static readonly int[] FarOutposts = { 70, 74, 77, 86 };

    private static Simulation Loaded()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "seed2-oil-stranded.save");
        return Simulation.FromSave(SaveFormat.Read(File.ReadAllBytes(path)).Sim);
    }

    [Fact]
    public void TheFixture_HasTheFarOutpostsOffline()
    {
        Simulation sim = Loaded();

        Assert.All(FarOutposts, id => Assert.False(sim.Buildings.Single(b => b.Id == id).Online));
    }

    [Fact]
    public void World2_RelaysFollowTheLandRoundTheLake_AndBringAFarOutpostOnline()
    {
        RunReport report = BotRun.Play(new RunSpec(Goal.Parse("launch"), 2, 1, MaxHours: 2), Loaded);

        Assert.NotNull(report.Save);
        Simulation ended = Simulation.FromSave(report.Save.Sim);
        int online = FarOutposts.Count(id => ended.Buildings.Single(b => b.Id == id).Online);
        Assert.True(online >= 1, $"no far Outpost online; blocker {report.Blocker}");
        Assert.DoesNotContain(report.Snapshots, snapshot => snapshot.Blocker == Stranded);
    }
}
