using Avalonia;
using Avalonia.Controls;

namespace RossWright.MetalOculus.Avalonia;

public static class DockableWorkspaceLayout
{
    private const double SplitterWidth = 8;
    private const double MinimumCenterWidth = 320;
    private const int CenterZIndex = 0;
    private const int PaneZIndex = 10;
    private const int SplitterZIndex = 20;

    public static void Apply(Grid workspace, Control center, IReadOnlyList<DockableWorkspacePane> panes)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(center);
        ArgumentNullException.ThrowIfNull(panes);

        EnsureChild(workspace, center);
        workspace.ClipToBounds = true;
        center.MinWidth = 0;
        center.ClipToBounds = true;
        center.ZIndex = CenterZIndex;

        foreach (var pane in panes)
        {
            EnsureChild(workspace, pane.LeftSplitter);
            EnsureChild(workspace, pane.RightSplitter);

            if (pane.Panel.Parent == workspace)
            {
                pane.Panel.IsVisible = false;
            }

            pane.LeftSplitter.IsVisible = false;
            pane.RightSplitter.IsVisible = false;
            Grid.SetColumn(pane.Panel, 0);
            Grid.SetColumn(pane.LeftSplitter, 0);
            Grid.SetColumn(pane.RightSplitter, 0);
            pane.Panel.ClipToBounds = true;
            pane.Panel.ZIndex = PaneZIndex;
            pane.LeftSplitter.ZIndex = SplitterZIndex;
            pane.RightSplitter.ZIndex = SplitterZIndex;
        }

        var leftPanes = panes
            .Where(pane => pane.State.IsOpen && pane.State.Placement == DockablePanePlacement.Left)
            .OrderBy(pane => pane.Order)
            .ToList();
        var rightPanes = panes
            .Where(pane => pane.State.IsOpen && pane.State.Placement == DockablePanePlacement.Right)
            .OrderByDescending(pane => pane.Order)
            .ToList();
        var dockedWidths = ResolveDockedWidths(workspace, leftPanes.Concat(rightPanes).ToList());

        workspace.ColumnDefinitions.Clear();
        var column = 0;

        foreach (var pane in leftPanes)
        {
            EnsureChild(workspace, pane.Panel);
            workspace.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(dockedWidths[pane])));
            workspace.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(SplitterWidth)));

            Grid.SetColumn(pane.Panel, column);
            Grid.SetColumn(pane.LeftSplitter, column + 1);
            pane.Panel.IsVisible = true;
            pane.LeftSplitter.IsVisible = true;
            SetBorderThickness(pane.Panel, new Thickness(0, 0, 1, 0));
            column += 2;
        }

        workspace.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        Grid.SetColumn(center, column);
        center.IsVisible = true;
        column++;

        foreach (var pane in rightPanes)
        {
            EnsureChild(workspace, pane.Panel);
            workspace.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(SplitterWidth)));
            workspace.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(dockedWidths[pane])));

            Grid.SetColumn(pane.RightSplitter, column);
            Grid.SetColumn(pane.Panel, column + 1);
            pane.RightSplitter.IsVisible = true;
            pane.Panel.IsVisible = true;
            SetBorderThickness(pane.Panel, new Thickness(1, 0, 0, 0));
            column += 2;
        }

        foreach (var pane in panes.Where(pane => pane.State.Placement == DockablePanePlacement.Floating && pane.State.IsOpen))
        {
            pane.Panel.IsVisible = true;
            SetBorderThickness(pane.Panel, new Thickness(0));
        }
    }

    public static void CaptureDockedWidths(Grid workspace, IReadOnlyList<DockableWorkspacePane> panes)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(panes);

        foreach (var pane in panes)
        {
            if (!pane.State.IsOpen || pane.State.Placement == DockablePanePlacement.Floating || !pane.Panel.IsVisible)
            {
                continue;
            }

            var column = Grid.GetColumn(pane.Panel);
            if (column < 0 || column >= workspace.ColumnDefinitions.Count)
            {
                continue;
            }

            pane.State.CaptureDockedWidth(workspace.ColumnDefinitions[column].Width.Value);
        }
    }

    public static void ResizeDockedPaneFromSplitterDrag(
        Grid workspace,
        DockableWorkspacePane pane,
        double horizontalDelta)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(pane);

        if (!pane.State.IsOpen || pane.State.Placement == DockablePanePlacement.Floating || !pane.Panel.IsVisible)
        {
            return;
        }

        var column = Grid.GetColumn(pane.Panel);
        if (column < 0 || column >= workspace.ColumnDefinitions.Count)
        {
            return;
        }

        var currentWidth = workspace.ColumnDefinitions[column].Width.Value;
        var widthDelta = pane.State.Placement == DockablePanePlacement.Left
            ? horizontalDelta
            : -horizontalDelta;
        var resizedWidth = Math.Max(pane.State.MinimumDockWidth, currentWidth + widthDelta);
        workspace.ColumnDefinitions[column].Width = new GridLength(resizedWidth);
        pane.State.CaptureDockedWidth(resizedWidth);
    }

    private static void EnsureChild(Grid workspace, Control control)
    {
        if (!workspace.Children.Contains(control))
        {
            workspace.Children.Add(control);
        }
    }

    private static void SetBorderThickness(Control control, Thickness thickness)
    {
        if (control is Border border)
        {
            border.BorderThickness = thickness;
        }
        else if (control is MetalOculusPane pane)
        {
            pane.SetDockBorderThickness(thickness);
        }
    }

    private static Dictionary<DockableWorkspacePane, double> ResolveDockedWidths(
        Grid workspace,
        IReadOnlyList<DockableWorkspacePane> panes)
    {
        var widths = panes.ToDictionary(pane => pane, pane => pane.State.WidthForPlacement());
        if (panes.Count == 0)
        {
            return widths;
        }

        var availableWidth = AvailableWidth(workspace);
        if (availableWidth is null)
        {
            return widths;
        }

        var splitterWidth = panes.Count * SplitterWidth;
        var desiredTotal = widths.Values.Sum();
        var paneBudget = Math.Max(0, availableWidth.Value - splitterWidth - MinimumCenterWidth);
        if (desiredTotal <= paneBudget)
        {
            return widths;
        }

        if (paneBudget <= 0)
        {
            paneBudget = Math.Max(0, availableWidth.Value - splitterWidth);
        }

        var minimumTotal = panes.Sum(pane => pane.State.MinimumDockWidth);
        if (minimumTotal <= paneBudget)
        {
            var extraBudget = paneBudget - minimumTotal;
            var desiredExtraTotal = panes.Sum(pane => Math.Max(0, widths[pane] - pane.State.MinimumDockWidth));

            foreach (var pane in panes)
            {
                var desiredExtra = Math.Max(0, widths[pane] - pane.State.MinimumDockWidth);
                var extra = desiredExtraTotal > 0
                    ? extraBudget * desiredExtra / desiredExtraTotal
                    : extraBudget / panes.Count;
                widths[pane] = pane.State.MinimumDockWidth + extra;
            }

            return widths;
        }

        foreach (var pane in panes)
        {
            widths[pane] = minimumTotal > 0
                ? paneBudget * pane.State.MinimumDockWidth / minimumTotal
                : paneBudget / panes.Count;
        }

        return widths;
    }

    private static double? AvailableWidth(Grid workspace)
    {
        if (double.IsFinite(workspace.Bounds.Width) && workspace.Bounds.Width > 0)
        {
            return workspace.Bounds.Width;
        }

        if (double.IsFinite(workspace.Width) && workspace.Width > 0)
        {
            return workspace.Width;
        }

        return null;
    }
}
