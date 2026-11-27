using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;

namespace NekoMixer.Controls;

/// <summary>
/// A compact volume slider with a level meter inside it.
///
/// Template parts (all optional, style them from a theme file):
///   PART_Track - the full-width groove
///   PART_Fill  - covers the groove up to the current volume
///   PART_Peak  - covers the groove up to the current audio level
///   PART_Thumb - the handle
/// Pseudo-class :dragging is set while the user is dragging.
/// </summary>
[TemplatePart("PART_Track", typeof(Control))]
[TemplatePart("PART_Fill", typeof(Control))]
[TemplatePart("PART_Peak", typeof(Control))]
[TemplatePart("PART_Thumb", typeof(Control))]
[PseudoClasses(":dragging")]
public class VolumeBar : TemplatedControl
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<VolumeBar, double>(nameof(Value),
            defaultBindingMode: BindingMode.TwoWay, coerce: (_, v) => Math.Clamp(v, 0, 1));

    public static readonly StyledProperty<double> PeakProperty =
        AvaloniaProperty.Register<VolumeBar, double>(nameof(Peak), coerce: (_, v) => Math.Clamp(v, 0, 1));

    /// <summary>How much one mouse-wheel notch changes the volume.</summary>
    public static readonly StyledProperty<double> WheelStepProperty =
        AvaloniaProperty.Register<VolumeBar, double>(nameof(WheelStep), 0.02);

    private readonly Avalonia.Media.TranslateTransform _thumbOffset = new();
    private Control? _track, _fill, _peak, _thumb;
    private bool _dragging;

    static VolumeBar()
    {
        AffectsArrange<VolumeBar>(ValueProperty, PeakProperty);
    }

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Peak { get => GetValue(PeakProperty); set => SetValue(PeakProperty, value); }
    public double WheelStep { get => GetValue(WheelStepProperty); set => SetValue(WheelStepProperty, value); }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _track = e.NameScope.Find<Control>("PART_Track");
        _fill = e.NameScope.Find<Control>("PART_Fill");
        _peak = e.NameScope.Find<Control>("PART_Peak");
        _thumb = e.NameScope.Find<Control>("PART_Thumb");
        foreach (var c in new[] { _fill, _peak, _thumb })
            if (c is not null) c.HorizontalAlignment = HorizontalAlignment.Left;
        _thumb?.RenderTransform = _thumbOffset;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        UpdateParts();
        return size;
    }

    /// <summary>Sizes fill/peak/thumb from Value and Peak. Done in code so themes only deal with looks.</summary>
    private void UpdateParts()
    {
        if (_track is null) return;
        double w = _track.Bounds.Width;
        double tw = _thumb?.Bounds.Width ?? 0;
        double usable = Math.Max(0, w - tw);
        double thumbLeft = usable * Value;

        _thumbOffset.X = thumbLeft;
        _fill?.Width = Math.Clamp(thumbLeft + tw / 2, 0, w);
        _peak?.Width = Math.Clamp(w * Peak, 0, w);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragging = true;
        PseudoClasses.Set(":dragging", true);
        e.Pointer.Capture(this);
        SetFromPointer(e);
        e.Handled = true; // don't start a window drag
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging) SetFromPointer(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging) e.Pointer.Capture(null);
        EndDrag();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Value += Math.Sign(e.Delta.Y) * WheelStep;
        e.Handled = true;
    }

    private void EndDrag()
    {
        _dragging = false;
        PseudoClasses.Set(":dragging", false);
    }

    private void SetFromPointer(PointerEventArgs e)
    {
        var reference = (Control?)_track ?? this;
        double w = reference.Bounds.Width;
        double tw = _thumb?.Bounds.Width ?? 0;
        double usable = w - tw;
        if (usable <= 0) return;
        Value = (e.GetPosition(reference).X - tw / 2) / usable;
    }
}
