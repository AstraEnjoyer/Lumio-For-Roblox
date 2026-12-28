using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Media;
using Lumio.Core;

namespace Lumio.Desktop.Views;

public partial class CursorColour : UserControl
{
    public static readonly StyledProperty<string> HexProperty =
        AvaloniaProperty.Register<CursorColour, string>(nameof(Hex), "#FFFFFF", defaultBindingMode: BindingMode.TwoWay);
    public string Hex { get => GetValue(HexProperty); set => SetValue(HexProperty, value); }
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<CursorColour, string>(nameof(Label), "");
    public string Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    private bool _mixing;

    public CursorColour()
    {
        InitializeComponent();
        UpdateChip();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == HexProperty) UpdateChip();
        if (change.Property == LabelProperty) Avalonia.Automation.AutomationProperties.SetName(Swatch, "Pick " + Label.ToLowerInvariant());
    }

    private void UpdateChip()
    {
        if (!Toolkit.IsColour(Hex)) return;
        var colour = Color.Parse(Hex);
        Chip.Background = Sample.Background = new SolidColorBrush(colour);
        Code.Text = Hex;
        Code.Foreground = MainWindow.Contrast(colour);
    }

    private void OpenPicker(object? sender, EventArgs e)
    {
        _mixing = false;
        Caption.Text = Label;
        var colour = ((ISolidColorBrush)Chip.Background!).Color;
        Red.Value = colour.R;
        Green.Value = colour.G;
        Blue.Value = colour.B;
        _mixing = true;
        Mix(null, null);
    }

    private void Mix(object? sender, RangeBaseValueChangedEventArgs? e)
    {
        if (_mixing) SetCurrentValue(HexProperty, $"#{(byte)Red.Value:X2}{(byte)Green.Value:X2}{(byte)Blue.Value:X2}");
    }

    private void Done(object? sender, RoutedEventArgs e) => Swatch.Flyout?.Hide();
}
