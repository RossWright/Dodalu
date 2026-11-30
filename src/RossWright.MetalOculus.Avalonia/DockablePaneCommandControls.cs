using Avalonia.Controls;

namespace RossWright.MetalOculus.Avalonia;

public sealed class DockablePaneCommandControls
{
    private readonly Button _dockLeftButton;
    private readonly Button _dockRightButton;
    private readonly Button _floatButton;
    private readonly Button _closeButton;
    private readonly Control _panel;

    public DockablePaneCommandControls(
        Button dockLeftButton,
        Button dockRightButton,
        Button floatButton,
        Button closeButton,
        Control panel)
    {
        _dockLeftButton = dockLeftButton ?? throw new ArgumentNullException(nameof(dockLeftButton));
        _dockRightButton = dockRightButton ?? throw new ArgumentNullException(nameof(dockRightButton));
        _floatButton = floatButton ?? throw new ArgumentNullException(nameof(floatButton));
        _closeButton = closeButton ?? throw new ArgumentNullException(nameof(closeButton));
        _panel = panel ?? throw new ArgumentNullException(nameof(panel));
    }

    public void Apply(DockablePaneCommandState state)
    {
        _dockLeftButton.IsVisible = state.DockLeftVisible;
        _dockRightButton.IsVisible = state.DockRightVisible;
        _floatButton.IsVisible = state.FloatVisible;
        _closeButton.IsVisible = state.CloseVisible;
        _panel.IsVisible = state.PanelVisible;
    }
}
