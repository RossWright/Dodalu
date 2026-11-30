using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace RossWright.Dodalu.App.Views;

public sealed partial class ColorSwatchPicker : UserControl
{
    public static readonly StyledProperty<string> SelectedColorProperty =
        AvaloniaProperty.Register<ColorSwatchPicker, string>(
            nameof(SelectedColor),
            defaultValue: BoardColorPalette.DarkSwatches[0]);

    public static readonly StyledProperty<IReadOnlyList<string>> PaletteProperty =
        AvaloniaProperty.Register<ColorSwatchPicker, IReadOnlyList<string>>(
            nameof(Palette),
            defaultValue: BoardColorPalette.DarkSwatches);

    private readonly UniformGrid _swatchGrid;
    private Button? _customButton;
    private Func<string>? _themeDefault;
    private bool _usesThemeDefault;
    private LightDismissPopupSession<bool>? _customColorSession;
    private long _customToggleClosedAt = long.MinValue;
    private string? _baselineColor;
    private bool _baselineCaptured;
    private const int CustomToggleQuietMs = 450;

    public ColorSwatchPicker()
    {
        AvaloniaXamlLoader.Load(this);
        _swatchGrid = this.FindControl<UniformGrid>("SwatchGrid")!;
        ActualThemeVariantChanged += (_, _) => RebuildSwatches();
        AttachedToVisualTree += (_, _) =>
        {
            CaptureBaselineIfNeeded();
            RebuildSwatches();
        };
        RebuildSwatches();
    }

    public string SelectedColor
    {
        get => GetValue(SelectedColorProperty);
        set => SetValue(SelectedColorProperty, Normalize(value));
    }

    public IReadOnlyList<string> Palette
    {
        get => GetValue(PaletteProperty);
        set => SetValue(PaletteProperty, value is { Count: > 0 } ? value : BoardColorPalette.DarkSwatches);
    }

    public event EventHandler<string>? SelectedColorChanged;

    /// <summary>
    /// When set, the palette includes a Theme swatch that restores this color
    /// (typically the current light/dark default) without storing a custom hex.
    /// </summary>
    public Func<string>? ThemeDefault
    {
        get => _themeDefault;
        set
        {
            _themeDefault = value;
            RebuildSwatches();
        }
    }

    /// <summary>True when the Theme swatch is the active selection.</summary>
    public bool UsesThemeDefault => _usesThemeDefault;

    public void ShowThemeDefault()
    {
        if (ThemeDefault is null)
        {
            return;
        }

        _usesThemeDefault = true;
        var hex = Normalize(ThemeDefault());
        if (string.Equals(SelectedColor, hex, StringComparison.OrdinalIgnoreCase))
        {
            RebuildSwatches();
            return;
        }

        SelectedColor = hex;
    }

    /// <summary>
    /// Optional live preview while the custom color dialog is open.
    /// Invoked with the temporary color, and again with the prior color if cancelled.
    /// </summary>
    public Action<string>? LiveColorPreview { get; set; }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PaletteProperty)
        {
            RebuildSwatches();
            return;
        }

        if (change.Property != SelectedColorProperty)
        {
            return;
        }

        var raw = change.GetNewValue<string>();
        var next = Normalize(raw);
        if (!string.Equals(next, raw, StringComparison.Ordinal))
        {
            SetCurrentValue(SelectedColorProperty, next);
            return;
        }

        // First real assignment (e.g. dialog seeding) becomes the revert target.
        CaptureBaselineIfNeeded(next);
        RebuildSwatches();
        SelectedColorChanged?.Invoke(this, next);
    }

    private void CaptureBaselineIfNeeded(string? candidate = null)
    {
        if (_baselineCaptured)
        {
            return;
        }

        _baselineColor = Normalize(candidate ?? SelectedColor);
        _baselineCaptured = true;
    }

    private bool IsInPalette(string hex) =>
        EffectivePalette.Any(item => string.Equals(item, hex, StringComparison.OrdinalIgnoreCase));

    private IReadOnlyList<string> EffectivePalette
    {
        get
        {
            var palette = Palette;
            return IsThemeBoardPalette(palette)
                ? BoardColorPalette.ForTheme(IsDark)
                : palette;
        }
    }

    private static bool IsThemeBoardPalette(IReadOnlyList<string> palette) =>
        ReferenceEquals(palette, BoardColorPalette.DarkSwatches)
        || ReferenceEquals(palette, BoardColorPalette.LightSwatches)
        || ReferenceEquals(palette, BoardColorPalette.Swatches);

    private void RebuildSwatches()
    {
        if (_swatchGrid is null)
        {
            return;
        }

        var selected = SelectedColor;
        _swatchGrid.Children.Clear();
        if (ThemeDefault is not null)
        {
            var theme = CreateThemeDefaultButton();
            theme.Click += (_, _) => SelectThemeDefault();
            _swatchGrid.Children.Add(theme);
        }
        foreach (var hex in EffectivePalette)
        {
            var color = hex;
            var button = CreateSwatchButton(color, isCustom: false, selected);
            button.Click += (_, _) => SelectSwatch(color);
            _swatchGrid.Children.Add(button);
        }

        var custom = CreateSwatchButton(selected, isCustom: true, selected);
        _customButton = custom;
        custom.Click += (_, args) =>
        {
            args.Handled = true;

            // Still open → toggle closed.
            if (_customColorSession is not null)
            {
                NoteCustomToggleClosed();
                _customColorSession.Complete(true);
                return;
            }

            // Same press that just closed the popup (PointerPressed / light-dismiss).
            if (WasCustomToggleClosedRecently())
            {
                return;
            }

            _ = OpenCustomColorAsync();
        };
        _swatchGrid.Children.Add(custom);

        // Keep the color from when this picker was opened so the user can revert.
        if (_baselineCaptured
            && !string.IsNullOrWhiteSpace(_baselineColor)
            && !IsInPalette(_baselineColor))
        {
            var baseline = _baselineColor;
            var baselineSwatch = CreateSwatchButton(baseline, isCustom: false, selected);
            ToolTip.SetTip(baselineSwatch, "Original color");
            baselineSwatch.Click += (_, _) => SelectSwatch(baseline);
            _swatchGrid.Children.Add(baselineSwatch);
        }

        // If the working selection is a different custom color, show it too.
        if (!_usesThemeDefault
            && !IsInPalette(selected)
            && (_baselineColor is null
                || !string.Equals(selected, _baselineColor, StringComparison.OrdinalIgnoreCase)))
        {
            var working = selected;
            var workingSwatch = CreateSwatchButton(working, isCustom: false, selected);
            ToolTip.SetTip(workingSwatch, "Current color");
            workingSwatch.Click += (_, _) => SelectSwatch(working);
            _swatchGrid.Children.Add(workingSwatch);
        }
    }

    private void SelectThemeDefault()
    {
        if (ThemeDefault is null)
        {
            return;
        }

        _usesThemeDefault = true;
        var next = Normalize(ThemeDefault());
        if (string.Equals(SelectedColor, next, StringComparison.OrdinalIgnoreCase))
        {
            LiveColorPreview?.Invoke(next);
            SelectedColorChanged?.Invoke(this, next);
            RebuildSwatches();
            return;
        }

        SelectedColor = next;
    }

    /// <summary>
    /// Applies a swatch color. If it matches <see cref="SelectedColor"/> (common after a
    /// custom-matrix live preview that never committed), still re-publish so preview/persist
    /// restore that color and the custom popup can dismiss cleanly.
    /// </summary>
    private void SelectSwatch(string hex)
    {
        _usesThemeDefault = false;
        var next = Normalize(hex);
        if (string.Equals(SelectedColor, next, StringComparison.OrdinalIgnoreCase))
        {
            LiveColorPreview?.Invoke(next);
            SelectedColorChanged?.Invoke(this, next);
            RebuildSwatches();
            return;
        }

        SelectedColor = next;
    }

    private async Task OpenCustomColorAsync()
    {
        if (_customColorSession is not null)
        {
            return;
        }

        var owner = ResolveOwnerWindow(this);
        if (owner is null)
        {
            return;
        }

        var initial = SelectedColor;
        var preview = LiveColorPreview;
        var current = initial;
        // When the user picks a preset swatch (or otherwise edits this picker), that
        // selection wins over the custom-color preview.
        var commitCustomPreview = true;

        try
        {
            var picker = new CustomColorPickerDialog(
                initial,
                hex =>
                {
                    current = hex;
                    preview?.Invoke(hex);
                });

            // Nested soft-modal: LightDismissPopupHelper closes this when the user
            // presses a parent popup (or outside), without dismissing the parent.
            var session = LightDismissPopupHelper.ShowNearAsync(
                owner,
                launcher: this,
                content: picker,
                dismissResult: true,
                minWidth: 360,
                minHeight: 360);
            _customColorSession = session;

            void OnSelectedColorChanged(object? sender, string hex)
            {
                commitCustomPreview = false;
                current = hex;
                session.Complete(true);
            }

            SelectedColorChanged += OnSelectedColorChanged;
            try
            {
                await session.Task;
            }
            finally
            {
                SelectedColorChanged -= OnSelectedColorChanged;
            }

            if (commitCustomPreview)
            {
                _usesThemeDefault = false;
                if (!string.IsNullOrWhiteSpace(current))
                {
                    SelectedColor = current;
                }
                else
                {
                    preview?.Invoke(initial);
                }
            }
        }
        finally
        {
            _customColorSession = null;
        }
    }

    /// <summary>
    /// Opens this palette as a nested soft-modal near <paramref name="launcher"/>.
    /// Returns the selected color when the user picks a swatch; null when dismissed.
    /// </summary>
    public static async Task<string?> PickAsync(
        Window owner,
        Control launcher,
        string selectedColor,
        IReadOnlyList<string>? palette = null,
        Action<string>? livePreview = null,
        Action<LightDismissPopupSession<bool>>? onSessionOpened = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(launcher);

        var picker = new ColorSwatchPicker
        {
            Palette = palette is { Count: > 0 } ? palette : BoardColorPalette.TagSwatches,
            SelectedColor = selectedColor,
            Width = 320,
            LiveColorPreview = livePreview
        };
        var isDark = owner.ActualThemeVariant == ThemeVariant.Dark
            || (owner.ActualThemeVariant is null
                && Application.Current?.ActualThemeVariant == ThemeVariant.Dark);
        var host = new Border
        {
            Padding = new Thickness(10),
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.Parse(isDark ? "#222832" : "#ffffff")),
            BorderBrush = new SolidColorBrush(Color.Parse(isDark ? "#566173" : "#cfd6e1")),
            BorderThickness = new Thickness(1),
            Child = picker
        };

        string? picked = null;
        var session = LightDismissPopupHelper.ShowNearAsync(
            owner,
            launcher,
            host,
            dismissResult: false,
            minWidth: 320,
            minHeight: 80);
        onSessionOpened?.Invoke(session);

        void OnPicked(object? sender, string color)
        {
            picked = color;
            session.Complete(true);
        }

        picker.SelectedColorChanged += OnPicked;
        try
        {
            var committed = await session.Task;
            return committed ? picked ?? picker.SelectedColor : null;
        }
        finally
        {
            picker.SelectedColorChanged -= OnPicked;
        }
    }

    private void NoteCustomToggleClosed() => _customToggleClosedAt = Environment.TickCount64;

    private bool WasCustomToggleClosedRecently()
    {
        if (_customToggleClosedAt == long.MinValue)
        {
            return false;
        }

        var delta = Environment.TickCount64 - _customToggleClosedAt;
        return delta >= 0 && delta < CustomToggleQuietMs;
    }

    private static Window? ResolveOwnerWindow(Control control)
    {
        var topLevel = TopLevel.GetTopLevel(control);
        if (topLevel is Window window)
        {
            return window;
        }

        // Flyout/popup content lives under PopupRoot, which is not a Window and is not a
        // visual child of Popup — walk ParentTopLevel / Popup.Parent instead.
        for (var current = topLevel; current is not null;)
        {
            if (current is PopupRoot popupRoot)
            {
                if (popupRoot.ParentTopLevel is Window parentWindow)
                {
                    return parentWindow;
                }

                if (popupRoot.Parent is Popup { PlacementTarget: Control placementTarget })
                {
                    return TopLevel.GetTopLevel(placementTarget) as Window
                           ?? placementTarget.FindAncestorOfType<Window>();
                }

                current = popupRoot.ParentTopLevel;
                continue;
            }

            break;
        }

        if (topLevel is WindowBase { Owner: Window ownedBy })
        {
            return ownedBy;
        }

        return control.FindAncestorOfType<Window>()
               ?? (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                   ?.Windows.OfType<Window>().LastOrDefault(candidate => candidate.IsActive)
               ?? (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                   ?.MainWindow;
    }

    private Button CreateThemeDefaultButton()
    {
        var hex = Normalize(ThemeDefault?.Invoke());
        var selected = _usesThemeDefault;
        var fill = BoardColorPalette.BrushOrFallback(hex, "#2b3340");
        var content = new Grid
        {
            Children =
            {
                new Border
                {
                    Background = fill,
                    CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(4)
                },
                new TextBlock
                {
                    Text = "Theme",
                    FontSize = 11,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = BoardColorPalette.ContrastingInk(hex),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false
                }
            }
        };

        var button = new Button
        {
            Width = 72,
            Height = 40,
            Margin = new Thickness(4),
            Padding = new Thickness(0),
            BorderThickness = new Thickness(selected ? 2 : 1),
            BorderBrush = selected
                ? new SolidColorBrush(Color.Parse("#4c8bf5"))
                : new SolidColorBrush(Color.Parse(IsDark ? "#566173" : "#cfd6e1")),
            Content = content,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch
        };
        ToolTip.SetTip(button, "Reset to theme default");
        AutomationProperties.SetName(button, "Theme default");
        return button;
    }

    private Button CreateSwatchButton(string hex, bool isCustom, string selectedColor)
    {
        var selected = !isCustom
            && !_usesThemeDefault
            && string.Equals(selectedColor, hex, StringComparison.OrdinalIgnoreCase);
        var content = isCustom
            ? new TextBlock
            {
                Text = "Custom…",
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
            : (Control)new Border
            {
                Background = BoardColorPalette.BrushOrFallback(hex, "#2b3340"),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(4)
            };

        return new Button
        {
            Width = 72,
            Height = 40,
            Margin = new Thickness(4),
            Padding = isCustom ? new Thickness(4) : new Thickness(0),
            BorderThickness = new Thickness(selected || isCustom ? 2 : 1),
            BorderBrush = selected
                ? new SolidColorBrush(Color.Parse("#4c8bf5"))
                : new SolidColorBrush(Color.Parse(IsDark ? "#566173" : "#cfd6e1")),
            Content = content,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch
        };
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    private string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return EffectivePalette.FirstOrDefault() ?? BoardColorPalette.ForTheme(IsDark)[0];
        }

        return value.Trim();
    }
}
