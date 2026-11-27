using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NekoMixer.Views;

/// <summary>Type in exact pixel coordinates for the mixer window.</summary>
public partial class PositionDialog : Window
{
    private readonly Func<PixelRect> _getCurrent;
    private readonly Action<PixelRect> _apply;
    private readonly PixelRect _original;
    private bool _committed;

    // Parameterless constructor for the XAML previewer.
    public PositionDialog() : this(() => new PixelRect(0, 0, 630, 175), _ => { }) { }

    public PositionDialog(Func<PixelRect> getCurrent, Action<PixelRect> apply)
    {
        InitializeComponent();
        _getCurrent = getCurrent;
        _apply = apply;
        _original = getCurrent();
        Fill(_original);
        Closed += (_, _) =>
        {
            if (!_committed) _apply(_original); // Cancel / close undoes "Apply"
        };
    }

    private void Fill(PixelRect r)
    {
        XBox.Value = r.X;
        YBox.Value = r.Y;
        WidthBox.Value = r.Width;
        HeightBox.Value = r.Height;
    }

    private PixelRect Read() => new(
        (int)(XBox.Value ?? _original.X),
        (int)(YBox.Value ?? _original.Y),
        (int)(WidthBox.Value ?? _original.Width),
        (int)(HeightBox.Value ?? _original.Height));

    private void OnUseCurrent(object? sender, RoutedEventArgs e) => Fill(_getCurrent());
    private void OnApply(object? sender, RoutedEventArgs e) => _apply(Read());

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        _apply(Read());
        _committed = true;
        Close();
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
}
