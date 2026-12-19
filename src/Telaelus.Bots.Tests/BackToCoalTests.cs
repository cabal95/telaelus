using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Planning;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Tests;

/// <summary>A fallback from Coal to Charcoal is undone once a Coal field is in reach, and the Charcoal Kilns are switched off.</summary>
public class BackToCoalTests
{
    [Fact]
    public void Without_drops_one_preference_and_keeps_the_rest()
    {
        var preferences = new InputPreferences(new[] { ResourceType.Charcoal, ResourceType.Wood }, new[] { ResourceType.Sand });

        InputPreferences without = preferences.Without(ResourceType.Charcoal);

        Assert.Equal(new[] { ResourceType.Wood }, without.Preferred);
        Assert.Equal(new[] { ResourceType.Sand }, without.Made);
    }

    [Fact]
    public void A_Coal_field_coming_into_reach_undoes_the_Charcoal_fallback()
    {
        // The empty map with no Coal: the bot falls back to Charcoal for its fires.
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.PlaceField(ResourceType.Wood, 2, 4, 5000f);
        sim.Debug.PlaceField(ResourceType.Wood, 2, 8, 5000f);
        sim.Debug.PlaceField(ResourceType.Stone, 2, 12, 5000f);
        sim.Debug.PlaceField(ResourceType.IronOre, 12, 4, 5000f);
        var recorder = new RunRecorder()
        {
            Log = new List<string>()
        };
        var context = new BotContext(sim, recorder, new BotSettings(), new BotRandom(1));
        var bot = new PlannerBot(Goal.Parse("item:Iron:400"), context);
        double time = 0;
        bool Play(double minutes, System.Func<bool> until)
        {
            for (double end = time + minutes * 60; time < end; time += 5)
            {
                context.Time = time;
                recorder.Now = time;
                context.Elapsed = 5;
                context.ActionsLeft = 5;
                bot.Think(context);
                for (int step = 0; step < 150; step++)
                {
                    sim.Step(BotRun.StepSeconds);
                }
                if (until())
                {
                    return true;
                }
            }
            return false;
        }
        IEnumerable<Building> Kilns() => sim.Buildings.Where(b => b.Type == BuildingType.Kiln && b.Level == 1 && b.Built);

        Assert.True(Play(60, () => Kilns().Any(b => b.Enabled)), "a Charcoal Kiln works after the fallback");
        Assert.Contains(recorder.Milestones, m => m.Name == "Coal to Charcoal");

        sim.Debug.PlaceField(ResourceType.Coal, 12, 10, 5000f);
        // Saving Wood may switch a kiln off too, so the switch-off this rule makes is matched by its log line.
        Assert.True(Play(40, () => recorder.Log!.Any(line => line.Contains("(Charcoal no longer made)"))), "a Charcoal Kiln is switched off");

        Assert.Contains(recorder.Milestones, m => m.Name == "Charcoal back to Coal" && m.Detail == "a field is in reach");
        Assert.DoesNotContain(ResourceType.Charcoal, bot.Preferences.Preferred);
    }
}
