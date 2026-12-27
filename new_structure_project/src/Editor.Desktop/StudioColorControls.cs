using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Editor.Desktop;

/// <summary>Preview only. The adjacent text field remains the source of the panel's draft value.</summary>
internal sealed class ColorChip : Control
{
    public uint? Argb
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(Bounds.Size);
        StudioUi.DrawTransparency(context, rect, 5);
        if (Argb is uint value)
            context.FillRectangle(new SolidColorBrush(Color.FromUInt32(value)), rect);
        else context.DrawLine(new Pen(Brushes.SlateGray, 2), rect.BottomLeft, rect.TopRight);
        context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.Parse("#50738898"))),
            rect.Deflate(0.5));
    }

    public static Grid WithField(TextBox field, string label, Func<Task> choose)
    {
        var swatch = new ColorChip { Width = 28, Height = 20, IsHitTestVisible = false };
        var button = new Button
        {
            Name = "Pick" + field.Name, Padding = new Thickness(5, 4), Content = swatch,
            CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(button, "选择" + label);
        AutomationProperties.SetName(field, label + " AARRGGBB");
        void Update()
        {
            // Only the dialog expands six-digit RGB. The panel keeps its eight-digit input rule.
            swatch.Argb = field.Text is { Length: 8 } ? StudioColorDialog.Parse(field.Text) : null;
            var info = swatch.Argb is uint value ? $"  #{value:X8}" : "";
            ToolTip.SetTip(button, $"选择{label}{info}");
        }
        field.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Update(); };
        button.Click += async (_, _) => await choose();
        Update();
        Grid.SetColumn(button, 1);
        return new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 5,
            Children = { field, button }
        };
    }
}

/// <summary>Pointer and keyboard input are local to this dialog, never editor-space coordinates.</summary>
internal sealed class ColorPlane : Control
{
    private static readonly LinearGradientBrush Shade = new()
    {
        StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Colors.Black, 1) }
    };
    private IPointer? _drag;
    public double Hue { get; private set; }
    public double Saturation { get; private set; }
    public double Brightness { get; private set; }
    public event Action? Picked;

    public ColorPlane()
    {
        Name = "ColorPlane";
        Focusable = true;
        ClipToBounds = true;
        AutomationProperties.SetName(this, "饱和度与明度");
        AutomationProperties.SetHelpText(this, "左右调整饱和度，上下调整明度。按住 Shift 每次调整 10%。");
    }

    public void Set(double hue, double saturation, double brightness)
    {
        Hue = hue;
        Saturation = Math.Clamp(saturation, 0, 1);
        Brightness = Math.Clamp(brightness, 0, 1);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(Bounds.Size);
        var tint = new LinearGradientBrush
        {
            StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Colors.White, 0),
                new GradientStop(new HsvColor(1, Hue, 1, 1).ToRgb(), 1) }
        };
        context.FillRectangle(tint, rect);
        context.FillRectangle(Shade, rect);
        var p = new Point(Saturation * Bounds.Width, (1 - Brightness) * Bounds.Height);
        context.DrawEllipse(null, new Pen(Brushes.Black, 4), p, 6, 6);
        context.DrawEllipse(null, new Pen(Brushes.White, 2), p, 6, 6);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ControlAutomationPeer(this);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift)) return;
        var step = e.KeyModifiers == KeyModifiers.Shift ? 0.10 : 0.01;
        switch (e.Key)
        {
            case Key.Left: Set(Hue, Saturation - step, Brightness); break;
            case Key.Right: Set(Hue, Saturation + step, Brightness); break;
            case Key.Down: Set(Hue, Saturation, Brightness - step); break;
            case Key.Up: Set(Hue, Saturation, Brightness + step); break;
            default: return;
        }
        e.Handled = true;
        Picked?.Invoke();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_drag is not null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        _drag = e.Pointer;
        e.Pointer.Capture(this);
        Pick(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag == e.Pointer) Pick(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag != e.Pointer) return;
        Pick(e);
        _drag = null;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        _drag = null;
        base.OnPointerCaptureLost(e);
    }

    private void Pick(PointerEventArgs e)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var p = e.GetPosition(this);
        Set(Hue, p.X / Bounds.Width, 1 - p.Y / Bounds.Height);
        e.Handled = true;
        Picked?.Invoke();
    }
}
