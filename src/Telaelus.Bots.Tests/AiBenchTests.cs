using System.IO;
using System.Linq;
using Telaelus.Bots.Space;

namespace Telaelus.Bots.Tests;

public class AiBenchTests
{
    [Fact]
    public void AShortBenchTimesEveryLayerAndRoundTripsItsJson()
    {
        AiBenchResult run = AiBench.Run(new AiBenchOptions
        {
            Ships = 6,
            Seconds = 3f
        });
        Assert.Equal(new[] { "senses", "tree", "pilot", "gunner", "rays", "total" }, run.Layers.Select(l => l.Layer).ToArray());
        Assert.True(run.Total.AverageMicros > 0);
        Assert.True(run.TreeTicks > 0);
        Assert.InRange(run.NodesPerTreeTick, 1, run.MaxNodes);

        string path = Path.Combine(Path.GetTempPath(), $"ai-bench-{System.Guid.NewGuid():N}.json");
        try
        {
            AiBench.Write(run, path);
            AiBenchResult read = AiBench.Read(path);
            Assert.Equal(run.Total.AverageMicros, read.Total.AverageMicros);
            Assert.Equal(run.MaxNodes, read.MaxNodes);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SlowerFlagsALayerOverTheShareAndTheFloor()
    {
        AiBenchResult baseline = Result(tree: 4.0, pilot: 10.0, rays: 0.2);
        // Tree 4 -> 6 µs: 50% and 2 µs worse. Pilot 10 -> 11.5: 15%, under the share. Rays 0.2 -> 0.9:
        // over the share, under the floor. The total, 14.2 -> 18.4, is 30% worse.
        AiBenchResult run = Result(tree: 6.0, pilot: 11.5, rays: 0.9);
        Assert.Equal(new[] { "tree", "total" }, AiBench.Slower(run, baseline));
        Assert.Empty(AiBench.Slower(baseline, baseline));
    }

    private static AiBenchResult Result(double tree, double pilot, double rays)
    {
        return new AiBenchResult
        {
            Ships = 30,
            Seconds = 120f,
            Seed = 1,
            Armed = false,
            SimTicks = 3600,
            Layers =
            [
                new LayerResult("tree", tree, tree * 3, tree * 5),
                new LayerResult("pilot", pilot, pilot * 3, pilot * 5),
                new LayerResult("rays", rays, rays * 3, rays * 5),
                new LayerResult("total", tree + pilot + rays, 0, 0)
            ],
            TreeTicks = 36000,
            NodesPerTreeTick = 6,
            MaxNodes = 9
        };
    }
}
