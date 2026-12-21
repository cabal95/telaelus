using System.Collections.Generic;
using Godot;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// Where UI controls are registered by id (as "options/mouseMode") for scenarios' <c>clickUi</c> and
/// <c>selectUi</c>, and where hover tips show: the game's <see cref="DialogHost"/>, or the main
/// menu's <see cref="MenuControls"/>.
/// </summary>
public interface IUiControls
{
    void Register(string id, Control control);

    void Unregister(string id);

    /// <summary>The registered control with an id, if it is visible on screen.</summary>
    Control? Find(string id);

    /// <summary>The screen (viewport pixel) center of a control.</summary>
    Vector2 ScreenCenter(Control control);

    void ShowHover(Control anchor, IReadOnlyList<TipLine> lines, bool below = false);

    void HideHover(Control? anchor);
}

/// <summary>The main menu's control registry: ids for scenarios, on the menu's layer; no hover tips.</summary>
public sealed class MenuControls : IUiControls
{
    private readonly Dictionary<string, Control> _controls = new();
    private readonly UiLayer _layer;

    public MenuControls(UiLayer layer)
    {
        _layer = layer;
    }

    public void Register(string id, Control control)
    {
        _controls[id] = control;
    }

    public void Unregister(string id)
    {
        _controls.Remove(id);
    }

    public Control? Find(string id)
    {
        return _controls.TryGetValue(id, out Control? control) && control.IsVisibleInTree() ? control : null;
    }

    public Vector2 ScreenCenter(Control control)
    {
        return _layer.ToScreen(control.GetGlobalRect().GetCenter());
    }

    public void ShowHover(Control anchor, IReadOnlyList<TipLine> lines, bool below = false)
    {
    }

    public void HideHover(Control? anchor)
    {
    }
}
