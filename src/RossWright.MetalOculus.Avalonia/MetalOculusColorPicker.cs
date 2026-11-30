using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace RossWright.MetalOculus.Avalonia;

/// <summary>
/// Compact HSV color editor: hue×value spectrum, fat saturation slider with
/// live gradient (Avalonia <see cref="ColorSlider"/>), preview swatch, and hex.
/// </summary>
public sealed class MetalOculusColorPicker : UserControl
{
    public static readonly StyledProperty<Color> ColorProperty =
        AvaloniaProperty.Register<MetalOculusColorPicker, Color>(
            nameof(Color),
            Colors.Gray,
            defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<string> HexProperty =
        AvaloniaProperty.Register<MetalOculusColorPicker, string>(
            nameof(Hex),
            "#808080",
            defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<bool> ShowHeaderProperty =
        AvaloniaProperty.Register<MetalOculusColorPicker, bool>(nameof(ShowHeader), defaultValue: true);

    public static readonly StyledProperty<string> HeaderProperty =
        AvaloniaProperty.Register<MetalOculusColorPicker, string>(nameof(Header), defaultValue: "Custom color");

    private readonly TextBlock _header;
    private readonly ColorSpectrum _spectrum;
    private readonly ColorSlider _saturationSlider;
    private readonly Border _previewSwatch;
    private readonly TextBox _hexBox;
    private bool _syncing;

    public MetalOculusColorPicker()
    {
        _header = new TextBlock
        {
            Text = Header,
            FontWeight = FontWeight.SemiBold,
            FontSize = 15
        };

        _spectrum = new ColorSpectrum
        {
            Components = ColorSpectrumComponents.HueValue,
            Height = 180,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(4)
        };

        _saturationSlider = new ColorSlider
        {
            Orientation = Orientation.Horizontal,
            ColorModel = ColorModel.Hsva,
            ColorComponent = ColorComponent.Component2,
            Height = 28,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        _previewSwatch = new Border
        {
            Width = 40,
            Height = 28,
            CornerRadius = new CornerRadius(3),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center
        };

        _hexBox = new TextBox
        {
            MaxLength = 9,
            PlaceholderText = "#RRGGBB",
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 120
        };

        var satLabel = new TextBlock
        {
            Text = "Sat",
            FontSize = 11,
            Opacity = 0.75,
            VerticalAlignment = VerticalAlignment.Center
        };
        var satRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
        satRow.Children.Add(satLabel);
        Grid.SetColumn(_saturationSlider, 1);
        satRow.Children.Add(_saturationSlider);

        var hexRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
        hexRow.Children.Add(_previewSwatch);
        Grid.SetColumn(_hexBox, 1);
        hexRow.Children.Add(_hexBox);

        Content = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                _header,
                _spectrum,
                satRow,
                hexRow
            }
        };

        _spectrum.ColorChanged += (_, args) => ApplyColor(args.NewColor, raise: true);
        _saturationSlider.ColorChanged += (_, args) => ApplyColor(args.NewColor, raise: true);
        _hexBox.TextChanged += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }

            if (TryParseHex(_hexBox.Text, out var parsed))
            {
                ApplyColor(parsed, raise: true);
            }
        };

        ActualThemeVariantChanged += (_, _) => ApplyChrome();
        ApplyChrome();
        ApplyColor(Color, raise: false);
    }

    public Color Color
    {
        get => GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    public string Hex
    {
        get => GetValue(HexProperty);
        set => SetValue(HexProperty, value);
    }

    public bool ShowHeader
    {
        get => GetValue(ShowHeaderProperty);
        set => SetValue(ShowHeaderProperty, value);
    }

    public string Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    /// <summary>Raised whenever the working color changes (spectrum, sat, or hex).</summary>
    public event EventHandler<Color>? ColorChanged;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ColorProperty && !_syncing)
        {
            ApplyColor(change.GetNewValue<Color>(), raise: false);
            return;
        }

        if (change.Property == HexProperty && !_syncing)
        {
            if (TryParseHex(change.GetNewValue<string>(), out var parsed))
            {
                ApplyColor(parsed, raise: false);
            }

            return;
        }

        if (change.Property == ShowHeaderProperty)
        {
            _header.IsVisible = ShowHeader;
            return;
        }

        if (change.Property == HeaderProperty)
        {
            _header.Text = Header;
        }
    }

    private void ApplyColor(Color color, bool raise)
    {
        if (_syncing)
        {
            return;
        }

        _syncing = true;
        try
        {
            var opaque = Color.FromRgb(color.R, color.G, color.B);
            var hex = ToHex(opaque);

            SetCurrentValue(ColorProperty, opaque);
            SetCurrentValue(HexProperty, hex);

            if (_spectrum.Color != opaque)
            {
                _spectrum.Color = opaque;
            }

            if (_saturationSlider.Color != opaque)
            {
                _saturationSlider.Color = opaque;
            }

            _previewSwatch.Background = new SolidColorBrush(opaque);
            if (!string.Equals(_hexBox.Text, hex, StringComparison.OrdinalIgnoreCase))
            {
                _hexBox.Text = hex;
            }
        }
        finally
        {
            _syncing = false;
        }

        if (raise)
        {
            ColorChanged?.Invoke(this, Color);
        }
    }

    private void ApplyChrome()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        _previewSwatch.BorderBrush = new SolidColorBrush(Color.Parse(dark ? "#566173" : "#cfd6e1"));
    }

    public static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    public static bool TryParseHex(string? text, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var value = text.Trim();
        if (!value.StartsWith('#'))
        {
            value = "#" + value;
        }

        return Color.TryParse(value, out color) && (value.Length == 7 || value.Length == 9);
    }
}
