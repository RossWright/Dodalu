using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using RossWright.MetalOculus.Avalonia;

namespace RossWright.Dodalu.App.Views;

public sealed partial class CustomColorPickerDialog : UserControl
{
    private readonly Border _dialogRoot;
    private readonly MetalOculusColorPicker _picker;

    public CustomColorPickerDialog()
        : this(initialHex: null, livePreview: null)
    {
    }

    public CustomColorPickerDialog(string? initialHex, Action<string>? livePreview)
    {
        InitializeComponent();
        _dialogRoot = this.FindControl<Border>("DialogRoot")!;
        _picker = this.FindControl<MetalOculusColorPicker>("ColorPicker")!;

        if (MetalOculusColorPicker.TryParseHex(initialHex, out var color))
        {
            _picker.Color = color;
        }

        _picker.ColorChanged += (_, c) => livePreview?.Invoke(MetalOculusColorPicker.ToHex(c));

        ActualThemeVariantChanged += (_, _) => ApplyTheme();
        ApplyTheme();
        livePreview?.Invoke(CurrentHex);
    }

    public string CurrentHex => _picker.Hex;

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void ApplyTheme()
    {
        _dialogRoot.Background = new SolidColorBrush(Color.Parse(IsDark ? "#222832" : "#ffffff"));
        _dialogRoot.BorderBrush = new SolidColorBrush(Color.Parse(IsDark ? "#566173" : "#cfd6e1"));
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;
}
