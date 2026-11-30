using RossWright.MetalOculus.Avalonia;
using RossWright.Dodalu.App.Models;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Card document pane placement/size is per-machine chrome (card #00042 shell), so it
/// lives on <see cref="ProjectShellSession.CardDocument"/> (AppData) — never in the project tree.
/// Help pane geometry lives in app settings (available on Boards and board).
/// </summary>
public sealed class ProjectPaneLayoutService
{
    private const double CardDocumentMinimumDockWidth = 360;
    private const double CardDocumentFallbackDockWidth = 640;
    private const double CardDocumentFloatingWidth = 760;
    private const double CardDocumentFloatingHeight = 820;
    private const double HelpMinimumDockWidth = 320;
    private const double HelpFallbackDockWidth = 480;
    private const double HelpFloatingWidth = 520;
    private const double HelpFloatingHeight = 640;
    private const double MinimumFloatingSize = 320;

    public void RestoreCardDocument(ProjectShellSession session, DockablePaneState state, double defaultDockWidth)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(state);

        var settings = session.CardDocument ??= new CardDocumentShellLayout();
        var fallbackDockWidth = NormalizeCardDocumentDefaultWidth(defaultDockWidth);
        state.Placement = DockablePaneState.ParsePlacement(settings.Placement, DockablePanePlacement.Right);
        state.LeftWidth = settings.LeftWidth > 0 ? settings.LeftWidth : fallbackDockWidth;
        state.RightWidth = settings.RightWidth > 0 ? settings.RightWidth : fallbackDockWidth;
        state.FloatingX = settings.FloatingX;
        state.FloatingY = settings.FloatingY;
        state.FloatingWidth = settings.FloatingWidth;
        state.FloatingHeight = settings.FloatingHeight;
    }

    public void SaveCardDocument(ProjectShellSession session, DockablePaneState state)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(state);

        var settings = session.CardDocument ??= new CardDocumentShellLayout();
        settings.Placement = DockablePaneState.FormatPlacement(state.Placement);
        settings.LeftWidth = DockablePaneState.NormalizeSize(
            state.LeftWidth,
            CardDocumentMinimumDockWidth,
            CardDocumentFallbackDockWidth);
        settings.RightWidth = DockablePaneState.NormalizeSize(
            state.RightWidth,
            CardDocumentMinimumDockWidth,
            CardDocumentFallbackDockWidth);
        settings.FloatingX = state.FloatingX;
        settings.FloatingY = state.FloatingY;
        settings.FloatingWidth = DockablePaneState.NormalizeSize(
            state.FloatingWidth,
            MinimumFloatingSize,
            CardDocumentFloatingWidth);
        settings.FloatingHeight = DockablePaneState.NormalizeSize(
            state.FloatingHeight,
            MinimumFloatingSize,
            CardDocumentFloatingHeight);
    }

    public void RestoreHelp(HelpPaneLayout layout, DockablePaneState state)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(state);

        state.Placement = DockablePaneState.ParsePlacement(layout.Placement, DockablePanePlacement.Right);
        state.LeftWidth = layout.LeftWidth > 0 ? layout.LeftWidth : HelpFallbackDockWidth;
        state.RightWidth = layout.RightWidth > 0 ? layout.RightWidth : HelpFallbackDockWidth;
        state.FloatingX = layout.FloatingX;
        state.FloatingY = layout.FloatingY;
        state.FloatingWidth = layout.FloatingWidth > 0 ? layout.FloatingWidth : HelpFloatingWidth;
        state.FloatingHeight = layout.FloatingHeight > 0 ? layout.FloatingHeight : HelpFloatingHeight;
    }

    public void SaveHelp(HelpPaneLayout layout, DockablePaneState state)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(state);

        layout.Placement = DockablePaneState.FormatPlacement(state.Placement);
        layout.LeftWidth = DockablePaneState.NormalizeSize(
            state.LeftWidth,
            HelpMinimumDockWidth,
            HelpFallbackDockWidth);
        layout.RightWidth = DockablePaneState.NormalizeSize(
            state.RightWidth,
            HelpMinimumDockWidth,
            HelpFallbackDockWidth);
        layout.FloatingX = state.FloatingX;
        layout.FloatingY = state.FloatingY;
        layout.FloatingWidth = DockablePaneState.NormalizeSize(
            state.FloatingWidth,
            MinimumFloatingSize,
            HelpFloatingWidth);
        layout.FloatingHeight = DockablePaneState.NormalizeSize(
            state.FloatingHeight,
            MinimumFloatingSize,
            HelpFloatingHeight);
    }

    private static double NormalizeCardDocumentDefaultWidth(double value)
    {
        return DockablePaneState.NormalizeSize(
            value,
            CardDocumentMinimumDockWidth,
            CardDocumentFallbackDockWidth);
    }
}
