using RossWright.MetalOculus.Avalonia;

namespace RossWright.Dodalu.App.Models;

/// <summary>
/// The slice of app settings that undo tracks. Null fields are not part of the gesture.
/// </summary>
public sealed class AppChromeSnapshot
{
    public double? UiZoom { get; set; }

    public bool HasWindowPlacement { get; set; }

    public MetalOculusWindowPlacementState? MainWindowPlacement { get; set; }

    public HelpPaneLayout? HelpPane { get; set; }

    public HelpPaneLayout? BoardEditPane { get; set; }

    public bool IsEmpty =>
        UiZoom is null
        && !HasWindowPlacement
        && HelpPane is null
        && BoardEditPane is null;
}
