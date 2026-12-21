using System;
using Godot;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// The game menu's Options (options.md): the <see cref="OptionsScreen"/> in a modal titled "Options"
/// that stands the game still, as the save and load dialogs do. Back or Escape returns to the game menu.
/// </summary>
public partial class OptionsDialog : Dialog
{
    /// <summary>The screen's size in the modal (UI units): its rows scroll inside.</summary>
    private static readonly Vector2 ScreenSize = new(540f, 430f);

    public override DialogKind Kind => DialogKind.Modal;

    public override string Id => OptionsScreen.IdPrefix;

    public override bool PausesGame => true;

    public OptionsScreen Screen { get; private set; } = null!;

    /// <summary>Where Back and Escape go (the game menu).</summary>
    public Action? Back { get; set; }

    public override Action? OnEscape => Back;

    protected override void Build()
    {
        // Back does what Close would, and goes back to the game menu.
        CloseButton.Visible = false;
        Screen = new OptionsScreen(Host)
        {
            CustomMinimumSize = ScreenSize
        };
        Screen.BackRequested += () => Back?.Invoke();
        Body.AddChild(Screen);
    }

    public override void OnOpened()
    {
        base.OnOpened();
        Screen.Open();
    }
}
