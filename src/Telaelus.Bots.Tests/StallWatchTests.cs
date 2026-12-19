using System;
using System.Collections.Generic;
using Telaelus.Bots.Run;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Tests;

/// <summary>When <see cref="StallWatch"/> calls a run stalled, with an hour's stall time and a look every minute.</summary>
public class StallWatchTests
{
    private const double Hour = 3600;

    /// <summary>The first minute at which the watch calls the run stalled, or null within five hours.</summary>
    private static double? StalledAt(Func<double, RunSignals> signals)
    {
        var watch = new StallWatch(Hour);
        for (double time = 0; time <= 5 * Hour; time += 60)
        {
            if (watch.Stalled(time, signals(time)))
            {
                return time;
            }
        }
        return null;
    }

    private static RunSignals Flat(params (ResourceType Type, float Amount)[] gathered)
    {
        return new RunSignals(Progress: 3, Explored: 100, Research: 0f, Builds: 5, gathered, LastMilestone: 0);
    }

    /// <summary>Wood burned as it comes in: 0 to 55 and back every 20 minutes.</summary>
    private static float SwingingWood(double time)
    {
        double phase = time % 1200 / 1200;
        return (float)(55 * (1 - Math.Abs(2 * phase - 1)));
    }

    [Fact]
    public void A_run_where_nothing_moves_stalls_after_the_stall_time()
    {
        Assert.Equal(Hour, StalledAt(_ => Flat((ResourceType.SteelBeam, 8f))));
    }

    [Fact]
    public void Wood_swinging_below_its_first_peak_is_not_progress()
    {
        // Its peak of 55 is first reached at 10 minutes; after that it never beats it.
        Assert.Equal(600 + Hour, StalledAt(time => Flat((ResourceType.Wood, SwingingWood(time)))));
    }

    [Fact]
    public void One_input_rising_slowly_is_progress_while_wood_swings()
    {
        // Wood starts at 100 and then burns as it comes in; Steel Beam rises as on world 2 bot seed
        // 2 (8 to 29 over two hours), all five hours. Their sum does not beat its first high (108)
        // for over four hours.
        Assert.Null(StalledAt(time => Flat(
            (ResourceType.Wood, time == 0 ? 100f : SwingingWood(time)),
            (ResourceType.SteelBeam, (float)(8 + Math.Floor(time / 600) * 1.75)))));
    }

    [Fact]
    public void A_plan_step_clears_the_highs()
    {
        // Steel Beam sits at 20 throughout; the step at 30 minutes makes 20 a new high again.
        Assert.Equal(1800 + Hour, StalledAt(time => Flat((ResourceType.SteelBeam, 20f)) with
        {
            Progress = time < 1800 ? 3 : 4
        }));
    }

    [Fact]
    public void A_milestone_restarts_the_stall_time()
    {
        Assert.Equal(3000 + Hour, StalledAt(time => Flat() with
        {
            LastMilestone = time < 3000 ? 0 : 3000
        }));
    }

    [Fact]
    public void Exploring_research_and_building_each_count_as_moving()
    {
        Assert.Null(StalledAt(time => Flat() with
        {
            Explored = 100 + (int)(time / 1800)
        }));
        Assert.Null(StalledAt(time => Flat() with
        {
            Research = (float)(time / (10 * Hour))
        }));
        Assert.Null(StalledAt(time => Flat() with
        {
            Builds = 5 + (int)(time / 1800)
        }));
    }
}
