using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Telaelus.Integration.Tests;

/// <summary>
/// Imports the Godot project headless once, before the first scenario, so assets added or
/// changed since this machine last imported are converted before a scenario loads them.
/// Launching the game from the command line does not import; only the editor does.
/// </summary>
public sealed class ProjectImport
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    public ProjectImport()
    {
        string log = Path.Combine(Path.GetTempPath(), $"telaelus-import-{Environment.ProcessId}.log");
        var start = new ProcessStartInfo(Paths.GodotEditor())
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        // The Windows editor prints nothing when its output is redirected, so Godot's own log file
        // is what a failure shows.
        foreach (string arg in new[]
        {
            "--headless",
            "--log-file",
            log,
            "--path",
            Path.Combine(Paths.RepoRoot, "src", "Telaelus"),
            "--import"
        })
        {
            start.ArgumentList.Add(arg);
        }

        try
        {
            using Process process = Process.Start(start)!;
            // Drained so a full pipe cannot stall Godot; the log file holds what matters.
            _ = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(Timeout))
            {
                process.Kill(entireProcessTree: true);
                throw new InvalidOperationException(
                    $"Importing the project timed out after {Timeout.TotalMinutes:0} minutes.\n{LogTail(log)}");
            }
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    $"Importing the project failed: Godot exited {process.ExitCode}.\n{LogTail(log)}");
            }
        }
        finally
        {
            if (File.Exists(log))
            {
                File.Delete(log);
            }
        }
    }

    private static string LogTail(string log)
    {
        if (!File.Exists(log))
        {
            return "(Godot wrote no log)";
        }
        string[] lines = File.ReadAllLines(log);
        return string.Join('\n', lines.TakeLast(20));
    }
}
