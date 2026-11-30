# RossWright.MetalOculus.Avalonia

`RossWright.MetalOculus.Avalonia` provides reusable Avalonia workspace panes that can dock left, dock right, resize with splitters, and float in separate windows.

The main API is component-first:

```xml
<metaloculus:MetalOculusPaneContainer>
  <AppDocControl />
  <metaloculus:MetalOculusPane Title="Inspector">
    <InspectorView />
  </metaloculus:MetalOculusPane>
</metaloculus:MetalOculusPaneContainer>
```

The container creates the workspace grid, generated splitters, pane title bars, dock buttons, float buttons, optional close buttons, pointer-drag wiring, floating windows, and command visibility. `MetalOculusPane` owns its live layout state and exposes simple actions such as `Show`, `Hide`, `Close`, `DockLeft`, `DockRight`, and `Float`.

## Reference The Library

```xml
<ItemGroup>
  <ProjectReference Include="..\RossWright.MetalOculus.Avalonia\RossWright.MetalOculus.Avalonia.csproj" />
</ItemGroup>
```

```xml
xmlns:metaloculus="clr-namespace:RossWright.MetalOculus.Avalonia;assembly=RossWright.MetalOculus.Avalonia"
```

```csharp
using RossWright.MetalOculus.Avalonia;
```

## Basic XAML

Declare one center control and one or more panes. Defaults live on the pane component.

```xml
<metaloculus:MetalOculusPaneContainer x:Name="WorkspacePanes">
  <AppDocumentView />

  <metaloculus:MetalOculusPane x:Name="InspectorPane"
                     PaneId="inspector"
                     Title="Inspector"
                     Order="0"
                     IsOpen="{Binding IsInspectorOpen}"
                     DefaultPlacement="Right"
                     DefaultLeftDockWidth="360"
                     DefaultRightDockWidth="420"
                     DefaultFloatingWidth="620"
                     DefaultFloatingHeight="760"
                     MinimumDockWidth="320"
                     MinimumFloatingSize="320"
                     FloatingMinWidth="360"
                     FloatingMinHeight="520"
                     ShowCloseButton="True">
    <InspectorView />
  </metaloculus:MetalOculusPane>
</metaloculus:MetalOculusPaneContainer>
```

`Order` is deterministic:

- left-docked panes render in ascending order;
- the center control fills the remaining space;
- right-docked panes render in descending order.

Configure the container after XAML has loaded:

```csharp
public MainWindow()
{
    InitializeComponent();

    InspectorPane.SaveLayoutAsync = SavePaneLayoutAsync;

    WorkspacePanes.ConfigurePanes();
}
```

`IsOpen` is an Avalonia property with two-way binding behavior. A view model can open and close the pane by changing `IsInspectorOpen`, and the built-in close button updates `IsOpen` back to `false`.

Set `ShowCloseButton="False"` when the app should own close affordances. Programmatic close still works through `IsOpen = false`, `Hide`, or `Close`.

The pane creates and owns its `DockablePaneState`. Use `CaptureLayout` and `RestoreLayout` when you need to persist or restore layout.

## Show A Pane

For static XAML content, bind `IsOpen` or call `Show`.

```xml
<metaloculus:MetalOculusPane x:Name="InspectorPane"
                   Title="Inspector"
                   IsOpen="{Binding IsInspectorOpen}">
  <InspectorView />
</metaloculus:MetalOculusPane>
```

```csharp
InspectorPane.Show();
```

For dynamic content, use any Avalonia host you like. `ContentControl` is common because it can swap views:

```xml
<metaloculus:MetalOculusPane x:Name="InspectorPane"
                   Title="{Binding InspectorTitle}">
  <ContentControl x:Name="InspectorHost" />
</metaloculus:MetalOculusPane>
```

```csharp
private void OpenInspector(Control inspectorView)
{
    InspectorHost.Content = inspectorView;
    InspectorPane.Show();
}
```

For native-hosted content, including web views, set `HasNativeHostedContent="True"`. MetalOculus will prepare the floating host as part of `Show`, `ShowAsync`, or an `IsOpen` binding change.

Static native-hosted content:

```xml
<metaloculus:MetalOculusPane x:Name="PreviewPane"
                   Title="Preview"
                   HasNativeHostedContent="True"
                   IsOpen="{Binding IsPreviewOpen}">
  <WebPreviewView />
</metaloculus:MetalOculusPane>
```

Dynamic native-hosted content:

```csharp
private async Task OpenInspectorAsync(Control webView)
{
    await InspectorPane.ShowAsync(webView);
}
```

`Show` handles the placement branch:

- if the pane is docked, it appears in the workspace;
- if the pane is floating and already has a window, that window activates;
- if the pane is floating without a window, MetalOculus creates the floating window.

## Markdown Document Host

Use `MetalOculusMarkdownDocumentHost` for preview-by-default MarkView rendering plus
optional in-app source edit (AvaloniaEdit). The host owns the edit toggle, split
layout, preview refresh, caret scroll sync, and project-document link clicks.
Dodalu wires save/reload around it via `CardDocumentPaneController`.

```csharp
var host = new MetalOculusMarkdownDocumentHost(markdown, initialAnchor: "acceptance");
host.NavigationRequested += async (_, args) =>
{
    var resolved = MarkdownDocumentLinkResolver.Resolve(currentRelativePath, args.Href);
    if (resolved is not null)
    {
        await OpenDocumentAsync(resolved.Value.RelativePath, resolved.Value.Anchor);
    }
};
```

Local Markdown links resolve relative to the current document directory first
(for example `architecture/model.md` from `docs/overview.md` becomes
`docs/architecture/model.md`), then fall back to project-root if needed.

## Close A Pane

For static content, closing is just:

```csharp
InspectorPane.Close();
```

or, in MVVM:

```csharp
IsInspectorOpen = false;
```

For dynamic content, use `CloseRequested` when your app needs to clear content or update domain state after the user clicks the built-in close button or closes a floating window.

```csharp
public MainWindow()
{
    InitializeComponent();
    InspectorPane.CloseRequested += (_, _) => InspectorHost.Content = null;
}

private void CloseInspector()
{
    InspectorPane.Close();
    InspectorHost.Content = null;
}
```

`Close` captures current layout, closes or detaches the floating window as needed, marks the pane closed, and reapplies the workspace layout.

## Dock And Float

Most apps do not need custom dock/float buttons because MetalOculus supplies them. If your app has a command palette or menu item, call the pane directly:

```csharp
InspectorPane.DockLeft();
InspectorPane.DockRight();
InspectorPane.Float();
```

## App-Specific Title Content

MetalOculus owns the dock, float, and close controls. Put app-specific title controls in `TitleLeadingContent`.

```xml
<metaloculus:MetalOculusPane x:Name="DocumentPane"
                   PaneId="document"
                   Title="Document"
                   Order="1">
  <metaloculus:MetalOculusPane.TitleLeadingContent>
    <Button x:Name="DocumentBackButton"
            Width="26"
            MinWidth="26"
            Height="26"
            Padding="0" />
  </metaloculus:MetalOculusPane.TitleLeadingContent>

  <ContentControl x:Name="DocumentPreviewHost" />
</metaloculus:MetalOculusPane>
```

You can also react to title clicks:

```csharp
DocumentPane.TitleToolTip = "Open document externally";
DocumentPane.TitleClicked += async (_, _) => await OpenCurrentDocumentExternallyAsync();
```

## Theming

The controls are intentionally light on styling. Apply your app brushes after theme changes.

```csharp
InspectorPane.SetPaneBrushes(
    paneBackground: AppBackgroundBrush(),
    titleBarBackground: SurfaceBrush(),
    dividerBrush: DividerBrush());

InspectorPane.FloatingBackground = AppBackgroundBrush();
```

MetalOculus provides the command icons and button sizing. Your app can still style Avalonia `Button`, `PathIcon`, `Border`, and `TextBlock` globally.

## Persist Window Placement

Use `LoadPlacement` and `SavePlacement` for main windows or tool windows that should reopen where the user left them. The helper stores normal/maximized placement, deliberately ignores minimized state, and resets to default size/placement when saved bounds are no longer visible on the current screens.

```csharp
public sealed class AppSettings
{
    public MetalOculusWindowPlacementState? MainWindowPlacement { get; set; }
}
```

Apply after loading settings:

```csharp
mainWindow.LoadPlacement(
    settings.MainWindowPlacement,
    defaultWidth: 1760,
    defaultHeight: 960);
```

Capture before saving settings:

```csharp
settings.MainWindowPlacement = mainWindow.SavePlacement()
    ?? settings.MainWindowPlacement;
```

If the window is minimized when captured, the previous placement is preserved so the next launch never opens minimized. If the stored bounds are off-screen, `LoadPlacement` uses the provided default size and `CenterScreen` placement.

## Persist Pane Layout

MetalOculus does not write settings files. Ask the pane for a captured layout state, then serialize whatever shape your app uses.

```csharp
public sealed class SavedPaneLayout
{
    public bool IsOpen { get; set; }
    public string Placement { get; set; } = "right";
    public double LeftWidth { get; set; } = 380;
    public double RightWidth { get; set; } = 380;
    public double? FloatingX { get; set; }
    public double? FloatingY { get; set; }
    public double FloatingWidth { get; set; } = 520;
    public double FloatingHeight { get; set; } = 760;
}

private Task SavePaneLayoutAsync()
{
    var state = InspectorPane.CaptureLayout();

    var layout = new SavedPaneLayout
    {
        IsOpen = state.IsOpen,
        Placement = DockablePaneState.FormatPlacement(state.Placement),
        LeftWidth = state.LeftWidth,
        RightWidth = state.RightWidth,
        FloatingX = state.FloatingX,
        FloatingY = state.FloatingY,
        FloatingWidth = state.FloatingWidth,
        FloatingHeight = state.FloatingHeight
    };

    return SaveLayoutToDiskAsync(layout);
}
```

Restore by creating a `DockablePaneState` and passing it back to the pane:

```csharp
private void RestorePaneLayout(SavedPaneLayout layout)
{
    InspectorPane.RestoreLayout(new DockablePaneState
    {
        IsOpen = layout.IsOpen,
        Placement = DockablePaneState.ParsePlacement(layout.Placement, InspectorPane.DefaultPlacement),
        LeftWidth = layout.LeftWidth,
        RightWidth = layout.RightWidth,
        FloatingX = layout.FloatingX,
        FloatingY = layout.FloatingY,
        FloatingWidth = layout.FloatingWidth,
        FloatingHeight = layout.FloatingHeight
    });
}
```

`RestoreLayout` normalizes restored sizes and floating coordinates against the pane's `Minimum...` and `Default...` properties.

Capture before saving if the save is not initiated by a pane action:

```csharp
var state = InspectorPane.CaptureLayout();
```

## Lower-Level Primitives

The component API is built on these lower-level types:

- `DockablePaneState`
- `DockableWorkspacePane`
- `DockableWorkspaceLayout`
- `DockableWorkspacePaneController`
- `DockableFloatingPaneHost`
- `DockablePaneSplitterController`
- `DockablePaneCommandControls`

Most apps should start with `MetalOculusPaneContainer` and `MetalOculusPane`. Use the lower-level types only when you need custom chrome or a specialized workspace arrangement.
