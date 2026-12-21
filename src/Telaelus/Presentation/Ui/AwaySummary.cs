using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Sessions;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// "While you were away": after a landing's catch-up, what changed on the planet. The stock that
/// rose and fell (rises first, each group largest first, at most <see cref="MaxStockRows"/> rows),
/// then what happened, as the notifications would have said it. It never says how long the player
/// was away. A modal that stands the game still; Close, Enter, or Escape closes it.
/// </summary>
public partial class AwaySummary : Dialog
{
    /// <summary>The most stock rows shown; the rest are counted in an "and N more" row.</summary>
    public const int MaxStockRows = 10;

    private const float IconSize = 24f;

    private VBoxContainer _rows = null!;
    private readonly List<string> _lines = new();

    public override DialogKind Kind => DialogKind.Modal;

    public override string Id => "awaySummary";

    public override bool PausesGame => true;

    /// <summary>Each row's text in order, for the snapshot.</summary>
    public IReadOnlyList<string> Lines => _lines;

    protected override void Build()
    {
        _rows = new VBoxContainer();
        _rows.AddThemeConstantOverride("separation", UiTheme.Gap);
        Body.AddChild(_rows);
    }

    /// <summary>Fills the rows from a catch-up's report and opens.</summary>
    public void Show(AwayReport report, Simulation sim, ResourceIcons icons, BuildingPictures pictures)
    {
        foreach (Node child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }
        _lines.Clear();

        IReadOnlyList<(ResourceType Type, float Change)> changes = report.StockChanges;
        List<Toastable> happened = NotificationText.For(report.Events, sim, icons, pictures);
        if (changes.Count == 0 && happened.Count == 0)
        {
            AddRow(null, "Nothing changed while you were away.", UiTheme.TextDim);
        }
        if (changes.Count > 0)
        {
            AddHeading("Stock");
            foreach ((ResourceType type, float change) in changes.Take(MaxStockRows))
            {
                string amount = change > 0f ? $"+{Mathf.Floor(change):0}" : $"-{Mathf.Floor(-change):0}";
                AddRow(icons.For(type), $"{ResourceDefs.For(type).Name}  {amount}", change > 0f ? UiTheme.Good : UiTheme.Short);
            }
            if (changes.Count > MaxStockRows)
            {
                AddRow(null, $"and {changes.Count - MaxStockRows} more", UiTheme.TextDim);
            }
        }
        if (happened.Count > 0)
        {
            AddHeading("What happened");
            foreach (Toastable line in happened)
            {
                AddRow(line.Icon, line.Title, UiTheme.Text);
            }
        }
        Host.Open(this);
    }

    public override void OnKey(InputEventKey key)
    {
        if (InputActions.Pressed(key, InputActions.Confirm))
        {
            Host.Close(this);
        }
    }

    private void AddHeading(string text)
    {
        _rows.AddChild(UiTheme.MakeLabel(text.ToUpperInvariant(), UiTheme.SmallSize, UiTheme.TextDim));
    }

    private void AddRow(Texture2D? icon, string text, Color color)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.Gap);
        if (icon is not null)
        {
            row.AddChild(new TextureRect
            {
                Texture = icon,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(IconSize, IconSize)
            });
        }
        Label label = UiTheme.MakeLabel(text, UiTheme.BodySize, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(label);
        _rows.AddChild(row);
        _lines.Add(text);
    }
}
