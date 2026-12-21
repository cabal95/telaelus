using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Telaelus.Integration.Tests;

/// <summary>
/// The game reads keys only through its input actions (docs/blueprints/input.md), so remapping and
/// controllers change one table. No presentation file but the table names a key or asks for one
/// directly; the chat line's text editing keys are the one exception.
/// </summary>
public partial class InputSourceTests
{
    private static readonly string[] Allowed =
    {
        "InputActions.cs",
        Path.Combine("Ui", "ChatView.cs")
    };

    [GeneratedRegex(@"(?<![\w.])Key\.[A-Z]|PhysicalKeycode|IsPhysicalKeyPressed|IsKeyPressed|IsKeyLabelPressed")]
    private static partial Regex DirectKeyRead();

    [Fact]
    public void Presentation_ReadsKeysOnlyThroughInputActions()
    {
        string root = Path.Combine(Paths.RepoRoot, "src", "Telaelus", "Presentation");
        string[] offenders = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(file => !Allowed.Contains(Path.GetRelativePath(root, file)))
            .SelectMany(file => File.ReadLines(file)
                .Select((line, index) => (line, index))
                .Where(l => DirectKeyRead().IsMatch(l.line))
                .Select(l => $"{Path.GetRelativePath(root, file)}:{l.index + 1}: {l.line.Trim()}"))
            .ToArray();
        Assert.True(offenders.Length == 0, "Read keys through InputActions, not directly:\n" + string.Join("\n", offenders));
    }
}
