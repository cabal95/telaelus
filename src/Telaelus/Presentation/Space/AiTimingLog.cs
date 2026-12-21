using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;
using Telaelus.Sim.Space.Ai;
using Telaelus.Testing;

namespace Telaelus.Presentation.Space;

/// <summary>
/// <c>--ai-timing</c> (after <c>--</c>): turns the space AI's timing on for the whole run and writes
/// a JSON line a second: the session tick, the ships awake, each tree's ticks and node visits, and
/// each layer's average and largest microseconds per sim tick. The file is
/// <c>test-output/ai-timing/&lt;timestamp&gt;.jsonl</c>, or <c>ai-timing.jsonl</c> in a scenario
/// run's output folder.
/// </summary>
public static class AiTimingLog
{
    private static StreamWriter? _writer;
    private static AiWindow? _last;

    /// <summary>Whether the run was started with <c>--ai-timing</c>.</summary>
    public static bool Enabled { get; } = OS.GetCmdlineUserArgs().Contains("--ai-timing");

    /// <summary>A scenario run's output folder, set by the runner; the log goes there when set.</summary>
    public static string? Folder { get; set; }

    /// <summary>Where the log is written, once the first line is.</summary>
    public static string? Path { get; private set; }

    /// <summary>Writes a window, once, when the log is on.</summary>
    public static void Record(AiWindow? window)
    {
        if (!Enabled || window is null || ReferenceEquals(window, _last))
        {
            return;
        }
        _last = window;
        if (_writer is null)
        {
            Path = Folder is string folder
                ? System.IO.Path.Combine(folder, "ai-timing.jsonl")
                : System.IO.Path.Combine(TestPaths.RepoRoot, "test-output", "ai-timing", $"{DateTime.Now:yyyyMMdd-HHmmss}.jsonl");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            _writer = new StreamWriter(Path, append: false)
            {
                AutoFlush = true
            };
        }
        _writer.WriteLine(Line(window).ToJsonString());
    }

    /// <summary>One window as JSON.</summary>
    public static JsonObject Line(AiWindow window)
    {
        var trees = new JsonArray();
        foreach (TreeWindow tree in window.Trees)
        {
            trees.Add(new JsonObject
            {
                ["name"] = tree.Name,
                ["ticks"] = tree.Ticks,
                ["nodes"] = tree.NodeVisits,
                ["nodesPerTick"] = Math.Round(tree.NodesPerTick, 2),
                ["maxNodes"] = tree.MaxNodes
            });
        }
        var layers = new JsonObject();
        foreach (AiLayer layer in Enum.GetValues<AiLayer>())
        {
            layers[layer.ToString().ToLowerInvariant()] = new JsonObject
            {
                ["avgUs"] = Math.Round(window.AverageMicros[(int)layer], 2),
                ["maxUs"] = Math.Round(window.MaxMicros[(int)layer], 2)
            };
        }
        return new JsonObject
        {
            ["tick"] = window.SessionTick,
            ["awake"] = window.Awake,
            ["ships"] = window.Ships,
            ["trees"] = trees,
            ["layers"] = layers,
            ["totalUs"] = Math.Round(window.TotalMicros, 2),
            ["maxTickUs"] = Math.Round(window.MaxTickMicros, 2)
        };
    }
}
