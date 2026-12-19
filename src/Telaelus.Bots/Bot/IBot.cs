using System;
using System.Collections.Generic;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Bot;

/// <summary>A bot: called every think with the run's context, it plays through the sim's public commands.</summary>
public interface IBot
{
    void Think(BotContext context);

    /// <summary>What the bot is stuck on, or null.</summary>
    string? Blocker { get; }

    /// <summary>The plan's progress: steps done. A run that sees no progress and no milestone for a while has stalled.</summary>
    int Progress { get; }

    /// <summary>
    /// How much of each resource the bot wants is in storage, counted up to the amount wanted. A
    /// new high of any one counts as progress too: a slow hand-harvested chain is not a stall, even
    /// while another want (Wood burned as it comes in) falls from its own high.
    /// </summary>
    IEnumerable<(ResourceType Type, float Amount)> Gathered { get; }
}

/// <summary>
/// What a bot sees on a think: the sim, the clock, and the action budget. Every command that
/// changes the world goes through <see cref="Act"/>, which spends the budget and records it.
/// </summary>
public sealed class BotContext
{
    public BotContext(Simulation sim, RunRecorder recorder, BotSettings settings, BotRandom random)
    {
        Sim = sim;
        Recorder = recorder;
        Settings = settings;
        Random = random;
    }

    public Simulation Sim { get; }

    public RunRecorder Recorder { get; }

    public BotSettings Settings { get; }

    public BotRandom Random { get; }

    /// <summary>Game seconds since the run began.</summary>
    public double Time { get; set; }

    /// <summary>
    /// Game seconds since the previous think (one full think interval before the first): what a
    /// think charges to time-weighted counts, such as seconds waited or exploring.
    /// </summary>
    public double Elapsed { get; set; }

    public int ActionsLeft { get; set; }

    public bool CanAct => ActionsLeft > 0;

    /// <summary>Issues a command if the budget allows; it spends one action whether or not the sim accepts it.</summary>
    /// <param name="building">The building type the command acts on, counted per type in snapshots.</param>
    /// <param name="reason">Why a building is demolished, counted per reason in snapshots.</param>
    public bool Act(string kind, string detail, Func<bool> command, string? building = null, string? reason = null)
    {
        if (ActionsLeft <= 0)
        {
            return false;
        }
        ActionsLeft--;
        bool ok = command();
        Recorder.Command(kind, detail, ok, building, reason);
        return ok;
    }
}
