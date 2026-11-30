using Avalonia.Controls;

namespace RossWright.MetalOculus.Avalonia;

public sealed class DockableWorkspacePane
{
    public DockableWorkspacePane(
        string id,
        int order,
        Control panel,
        GridSplitter leftSplitter,
        GridSplitter rightSplitter,
        DockablePaneState state)
    {
        Id = string.IsNullOrWhiteSpace(id) ? throw new ArgumentException("Pane id is required.", nameof(id)) : id;
        Order = order;
        Panel = panel;
        LeftSplitter = leftSplitter;
        RightSplitter = rightSplitter;
        State = state;
    }

    public string Id { get; }
    public int Order { get; }
    public Control Panel { get; }
    public GridSplitter LeftSplitter { get; }
    public GridSplitter RightSplitter { get; }
    public DockablePaneState State { get; }
}
