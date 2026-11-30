using RossWright.MetalOculus.Avalonia;

namespace RossWright.Dodalu.App.Models;

public sealed class AppSettings
{
    /// <summary>
    /// Catalog of known board project roots (manual order when auto-sort is off).
    /// </summary>
    public List<string> KnownBoards { get; set; } = [];

    /// <summary>
    /// Last time each known board was opened in this app (path → UTC).
    /// Used for Last access auto-sort; does not reorder <see cref="KnownBoards"/>.
    /// </summary>
    public Dictionary<string, DateTimeOffset> BoardLastAccessUtc { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// When true, Boards page tiles are ordered by <see cref="BoardSortBy"/>.
    /// False means As Arranged (manual catalog order).
    /// </summary>
    public bool BoardAutoSort { get; set; }

    /// <summary>
    /// Sort key when auto-sort is on (<c>lastAccess</c>, <c>lastUpdate</c>,
    /// <c>created</c>, <c>name</c>). <c>asArranged</c> means manual order.
    /// </summary>
    public string BoardSortBy { get; set; } = "asArranged";

    /// <summary>When true (default for most keys), sort descending (Z→A, newest first).</summary>
    public bool BoardSortDescending { get; set; } = true;

    /// <summary>
    /// App chrome theme on the Boards page and default for newly created boards:
    /// <c>system</c>, <c>light</c>, or <c>dark</c>.
    /// </summary>
    public string ThemeMode { get; set; } = ProjectThemeModes.System;

    /// <summary>
    /// Per-user UI zoom factor. Browser-like Ctrl+wheel / Ctrl+/- / Ctrl+0.
    /// Clamped to <see cref="UiZoomMin"/>..<see cref="UiZoomMax"/>.
    /// </summary>
    public double UiZoom { get; set; } = UiZoomLevels.Default;

    /// <summary>
    /// Minimum UI zoom (not exposed in Settings UI; edit settings.json).
    /// Default 0.5 (50%). Hard floor 0.25.
    /// </summary>
    public double UiZoomMin { get; set; } = UiZoomLevels.DefaultMin;

    /// <summary>
    /// Maximum UI zoom (not exposed in Settings UI; edit settings.json).
    /// Default 1.5 (150%). Hard ceiling 2.0.
    /// </summary>
    public double UiZoomMax { get; set; } = UiZoomLevels.DefaultMax;

    public string ExternalMarkdownEditorCommand { get; set; } = "code";

    public MetalOculusWindowPlacementState? MainWindowPlacement { get; set; }

    /// <summary>
    /// MCP setup prompt dismissal. Values include version strings, missing-exe token,
    /// or a permanent don't-ask-again token.
    /// </summary>
    public string? LastMcpSetupDismissedVersion { get; set; }

    /// <summary>
    /// Where modal dialogs open: near the launching control, or centered on the owner window.
    /// </summary>
    public DialogPlacementMode DialogPlacement { get; set; } = DialogPlacementMode.NearLauncher;

    /// <summary>
    /// Optional Velopack channel override (e.g. <c>linux-beta</c>, <c>win-stable</c>).
    /// When null/empty, or when <see cref="UpdateChannelUserSet"/> is false, the app
    /// follows the channel it was packed with.
    /// </summary>
    public string? UpdateChannel { get; set; }

    /// <summary>
    /// True when the user chose a channel in Settings (or set one intentionally in
    /// settings.json). False leaves packaged-channel behavior even if
    /// <see cref="UpdateChannel"/> still holds a legacy default.
    /// </summary>
    public bool UpdateChannelUserSet { get; set; }

    /// <summary>
    /// Releases feed (HTTP URL or local directory of <c>vpk pack</c> output).
    /// When null/empty, the app uses the public GitHub Pages feed.
    /// </summary>
    public string? UpdateFeedUrl { get; set; }

    /// <summary>
    /// What to do when the feed has a newer build:
    /// <c>dontBother</c>, <c>tellMe</c>, <c>installNow</c>, <c>installOnQuit</c>.
    /// Null means migrate from <see cref="AutoCheckUpdatesOnStart"/>.
    /// </summary>
    public string? WhenUpdateAvailable { get; set; }

    /// <summary>
    /// Legacy checkbox. Kept so older builds still read this file; Normalize
    /// syncs it from <see cref="WhenUpdateAvailable"/> (anything but don't-bother).
    /// </summary>
    public bool AutoCheckUpdatesOnStart { get; set; } = true;

    /// <summary>UTC of the last in-app update check (success or failure).</summary>
    public DateTimeOffset? LastUpdateCheckUtc { get; set; }

    /// <summary>
    /// User chose to apply a downloaded update when the last instance exits.
    /// </summary>
    public bool DeferUpdateUntilExit { get; set; }

    /// <summary>
    /// Consecutive external board reloads (MCP / other Dodalu instance) within
    /// this many seconds share one undo stack entry. 0 disables coalescing.
    /// </summary>
    public double ExternalUndoCoalesceSeconds { get; set; } = 5;

    /// <summary>Help pane placement/size — app-level chrome (available on Boards and board).</summary>
    public HelpPaneLayout HelpPane { get; set; } = new();

    /// <summary>Board-edit pane placement/size — app-level chrome (inner dock beside the board).</summary>
    public HelpPaneLayout BoardEditPane { get; set; } = new();

    /// <summary>
    /// Preferred parent folder for new project boards (wizard). When null/empty,
    /// the app uses an OS-smart default (Documents on Windows/macOS, home on Linux).
    /// </summary>
    public string? DefaultProjectPath { get; set; }
}

/// <summary>Geometry for the dedicated Help pane.</summary>
public sealed class HelpPaneLayout
{
    public string Placement { get; set; } = "right";
    public double LeftWidth { get; set; }
    public double RightWidth { get; set; }
    public double? FloatingX { get; set; }
    public double? FloatingY { get; set; }
    public double FloatingWidth { get; set; } = 520;
    public double FloatingHeight { get; set; } = 640;
}

public enum DialogPlacementMode
{
    NearLauncher,
    CenterOwner
}
