using System;
using System.Collections.Generic;

namespace Telaelus.Sim.Sessions.Chat;

/// <summary>Time's commands: <c>/speed</c> (how fast the game runs) and <c>/away</c> (time passed away from the planets).</summary>
internal static class TimeCommands
{
    private const string SpeedUsage = "/speed [0.25 to 8]";
    private const string AwayUsage = "/away <duration: 90s, 10m, 2h>";

    public const float SlowestSpeed = 0.25f;
    public const float FastestSpeed = 8f;

    public static IEnumerable<ChatCommand> All()
    {
        yield return new ChatCommand("speed", SpeedUsage, "Runs the game this many times as fast, planet and space alike; /speed alone sets 1.",
            (_, _, at) => at == 0 ? new[] { "0.25", "0.5", "1", "2", "4", "8" } : Array.Empty<string>(),
            (context, args) =>
            {
                float speed = ChatArgs.At(args, 0) is string word ? ChatArgs.Number(word, SpeedUsage) : 1f;
                if (speed < SlowestSpeed || speed > FastestSpeed)
                {
                    throw new ChatError($"The speed is {SlowestSpeed} to {FastestSpeed}. Usage: {SpeedUsage}");
                }
                context.View.Speed = speed;
                return speed == 1f ? "Normal speed." : $"Speed x{ChatArgs.Amount(speed)}.";
            });
        yield return new ChatCommand("away", AwayUsage, "Counts game time as passed away from the planets, in space, without stepping anything.",
            (_, _, at) => at == 0 ? new[] { "10m", "1h", "6h" } : Array.Empty<string>(),
            (context, args) =>
            {
                ShipCommands.InSpace(context);
                double seconds = ChatArgs.Duration(ChatArgs.Required(args, 0, AwayUsage), AwayUsage);
                context.Session.AdvanceClock(seconds);
                return $"{ChatArgs.Amount(seconds)} s counted as passed.";
            });
    }
}
