using RossWright.Dodalu.App.Models;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Per-machine, per-board session chrome. Never written into the project tree.
/// </summary>
public sealed class ProjectShellSession
{
    public int SchemaVersion { get; set; } = 1;

    /// <summary>Stable board id used as the AppData key.</summary>
    public string ProjectId { get; set; } = "";

    /// <summary>
    /// Leftover from when selection was session chrome. Ignored on load and
    /// cleared on save — selection is in-memory only.
    /// </summary>
    public List<string> SelectedCardIds { get; set; } = [];

    /// <inheritdoc cref="SelectedCardIds"/>
    public string? LastSelectedCardId { get; set; }

    public bool DocsPaneOpen { get; set; }

    public ProjectShellDocumentRef? CurrentDocument { get; set; }

    /// <summary>
    /// Docs-pane back stack, oldest first (index 0 was visited first; last entry is
    /// immediately under <see cref="CurrentDocument"/>).
    /// </summary>
    public List<ProjectShellDocumentRef> DocumentBackStack { get; set; } = [];

    /// <summary>Stage ids that should render collapsed outside board-edit mode.</summary>
    public List<string> CollapsedStageIds { get; set; } = [];

    /// <summary>
    /// When true (default), Archived docks as a right-edge strip. Null means default collapsed
    /// for sessions that never set the field.
    /// </summary>
    public bool? ArchivedColumnCollapsed { get; set; }

    /// <summary>Card document pane placement/size — per-machine chrome, not shared board content.</summary>
    public CardDocumentShellLayout CardDocument { get; set; } = new();

    /// <summary>Which AI clients have project guidance enabled for this board (machine-local).</summary>
    public AgentClientSettings AgentClients { get; set; } = new();
}

/// <summary>Card document pane geometry — see <see cref="ProjectShellSession.CardDocument"/>.</summary>
public sealed class CardDocumentShellLayout
{
    public string Placement { get; set; } = "right";
    public double LeftWidth { get; set; }
    public double RightWidth { get; set; }
    public double? FloatingX { get; set; }
    public double? FloatingY { get; set; }
    public double FloatingWidth { get; set; } = 760;
    public double FloatingHeight { get; set; } = 820;
}

public sealed class ProjectShellDocumentRef
{
    public string? CardId { get; set; }
    public string RelativePath { get; set; } = "";
    public string? Anchor { get; set; }
}
