using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Editor.Core;
using Editor.Rendering;
using HorizontalAlignment = Avalonia.Layout.HorizontalAlignment;
using VerticalAlignment = Avalonia.Layout.VerticalAlignment;

namespace Editor.Desktop;

/// <summary>Edits a local ARGB draft. The owning inspector decides when to commit it.</summary>
internal sealed class StudioColorDialog : Window
{
    private readonly ColorPlane _plane = new() { Height = 166 };
    private readonly Slider _hue = new() { Name = "ColorHue", Maximum = 360, SmallChange = 1, LargeChange = 15 };
    private readonly Slider _alpha = new()
    {
        Name = "ColorAlpha", Maximum = 255, SmallChange = 1, LargeChange = 16,
        IsSnapToTickEnabled = true, TickFrequency = 1
    };
    private readonly TextBox _value = new() { Name = "ColorValue", PlaceholderText = "AARRGGBB" };
    private readonly ColorChip _sample = new() { Height = 48 };
    private readonly TextBlock _summary = StudioUi.Note("");
    private readonly TextBlock _hueText = StudioUi.Note("");
    private readonly TextBlock _alphaText = StudioUi.Note("");
    private readonly Button _apply = StudioUi.Primary("ConfirmColor", "填入颜色", isDefault: true);
    private readonly TextBlock _error = StudioUi.Feedback("ColorError");
    private bool _syncing;
    private Color _color = Colors.White;

    public StudioColorDialog(EditorDocument document, string label, string? input)
    {
        var initial = Parse(input);
        Title = "选择" + label;
        Width = MinWidth = 590;
        Height = 544;
        MinHeight = 420;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Themed((window, palette) => window.Background = palette.Surface);
        var spectrum = new LinearGradientBrush
        {
            StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative)
        };
        for (var i = 0; i <= 6; i++)
            spectrum.GradientStops.Add(new GradientStop(new HsvColor(1, i * 60, 1, 1).ToRgb(), i / 6.0));
        var surface = new StackPanel
        {
            Spacing = 6, Children =
            {
                _plane, new Border { Background = spectrum, Height = 6, CornerRadius = new CornerRadius(3) },
                Channel("色相", _hue, _hueText), Channel("不透明度", _alpha, _alphaText)
            }
        };
        var samples = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8 };
        var old = StudioUi.Field("原色", new ColorChip { Argb = initial, Height = 48 });
        var current = StudioUi.Field("新颜色", _sample);
        Grid.SetColumn(current, 1);
        samples.Children.Add(old);
        samples.Children.Add(current);
        var reset = new Button { Name = "ResetColor", Content = "恢复原色", IsEnabled = initial.HasValue };
        reset.Click += (_, _) => { if (initial is uint argb) Select(argb); };
        var entry = new StackPanel
        {
            Spacing = 10, Children =
            {
                samples, StudioUi.Field("色值  ·  RRGGBB 或 AARRGGBB", _value),
                _summary, reset, StudioUi.Note("色板可用方向键微调，按住 Shift 加大步长。")
            }
        };
        var main = new Grid { ColumnDefinitions = new ColumnDefinitions("*,196"), ColumnSpacing = 18 };
        Grid.SetColumn(entry, 1);
        main.Children.Add(surface);
        main.Children.Add(entry);

        var project = new List<uint> { document.BackgroundArgb };
        project.AddRange(document.Layers.AsEnumerable().Reverse()
            .Where(layer => layer.Kind is LayerKind.Shape or LayerKind.Text)
            .Select(layer => layer.ColorArgb));
        var presets = new[] { 0xFFFFFFFFu, 0xFF000000u, 0xFF92E7D3u, 0xFF71ACFFu,
            0xFFC4A6FFu, 0xFFFFA9CFu, 0xFFFFC780u, 0xFFFFED93u };
        var common = Palette("常用颜色", "PresetColor", presets);
        foreach (var difficulty in new[] { "EZ", "HD", "IN", "AT" })
            common.Children.Add(Swatch("BadgeColor" + difficulty, ScenePainter.BadgeColor(difficulty), difficulty));

        var cancel = new Button { Name = "CancelColor", Content = "取消", IsCancel = true };
        cancel.Click += (_, _) => Close();
        _apply.Click += (_, _) => { if (Parse(_value.Text) is uint value) Close((uint?)value); };
        var actions = StudioUi.Actions(cancel, _apply);
        DockPanel.SetDock(actions, Dock.Right);
        _error.FontSize = 12;
        _error.VerticalAlignment = VerticalAlignment.Center;
        var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0), Children = { actions, _error } };
        DockPanel.SetDock(footer, Dock.Bottom);
        var body = new StackPanel
        {
            Spacing = 10, Margin = StudioUi.ScrollClearance, Children =
            {
                StudioUi.Heading(Title),
                StudioUi.Note("只回填当前色值，回到面板后应用修改。六位色值使用完全不透明的颜色。"),
                StudioUi.Panel(main, 12), Palette("工程颜色", "ProjectColor", project.Distinct().Take(12)),
                common
            }
        };
        Content = new DockPanel
        {
            Margin = new Thickness(18), Children = { footer, new ScrollViewer { Content = body } }
        };
        _value.PropertyChanged += (_, e) =>
        {
            if (_syncing || e.Property != TextBox.TextProperty) return;
            if (Parse(_value.Text) is uint color) Select(color, keepText: true);
            else
            {
                _apply.IsEnabled = false;
                _error.Text = "请输入 6 位或 8 位十六进制色值。";
            }
        };
        _hue.ValueChanged += (_, _) =>
        {
            if (_syncing) return;
            _plane.Set(_hue.Value, _plane.Saturation, _plane.Brightness);
            FromSpectrum();
        };
        _alpha.ValueChanged += (_, _) =>
        {
            if (_syncing) return;
            Update(Color.FromArgb((byte)Math.Round(_alpha.Value), _color.R, _color.G, _color.B));
        };
        _plane.Picked += FromSpectrum;
        Select(initial ?? 0xFFFFFFFF);
        if (initial is null)
        {
            _value.Text = input ?? "";
            if (string.IsNullOrWhiteSpace(input)) _error.Text = "请选择颜色或输入色值。";
        }
        Opened += (_, _) => { _value.Focus(); _value.SelectAll(); };
    }

    internal static uint? Parse(string? text)
    {
        var value = text.AsSpan().Trim();
        if (value.Length > 0 && value[0] == '#') value = value[1..];
        if (value.Length is not (6 or 8) ||
            !uint.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var color))
            return null;
        return value.Length == 6 ? color | 0xFF000000 : color;
    }

    private static Grid Channel(string label, Slider slider, TextBlock text)
    {
        AutomationProperties.SetName(slider, label);
        var caption = StudioUi.Note(label);
        caption.VerticalAlignment = text.VerticalAlignment = VerticalAlignment.Center;
        text.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(text, 2);
        return new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("50,*,38"), ColumnSpacing = 4,
            Children = { caption, slider, text }
        };
    }

    private StackPanel Palette(string label, string prefix, IEnumerable<uint> colors)
    {
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 5 };
        var title = StudioUi.Note(label);
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Width = 62;
        row.Children.Add(title);
        var index = 0;
        foreach (var value in colors) row.Children.Add(Swatch(prefix + index++, value, label));
        return row;
    }

    private Button Swatch(string name, uint argb, string caption)
    {
        var button = new Button
        {
            Name = name, Padding = new Thickness(3), MinWidth = 0, Width = 34,
            Content = new ColorChip { Width = 26, Height = 22, Argb = argb, IsHitTestVisible = false },
            CornerRadius = new CornerRadius(5)
        };
        var tip = $"{caption}  #{argb:X8}";
        AutomationProperties.SetName(button, tip);
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => Select(argb);
        return button;
    }

    private void Select(uint argb, bool keepText = false)
    {
        var color = Color.FromUInt32(argb);
        var hsv = color.ToHsv();
        // Achromatic colors carry no hue. Keep the user's last choice for the next drag.
        _plane.Set(hsv.S > 0 ? hsv.H : _plane.Hue, hsv.S, hsv.V);
        Update(color, keepText);
    }

    private void FromSpectrum() =>
        Update(new HsvColor(_color.A / 255.0, _plane.Hue, _plane.Saturation, _plane.Brightness).ToRgb());

    private void Update(Color color, bool keepText = false)
    {
        _syncing = true;
        try
        {
            _color = color;
            _hue.Value = _plane.Hue;
            _alpha.Value = color.A;
            if (!keepText) _value.Text = color.ToUInt32().ToString("X8", CultureInfo.InvariantCulture);
            _sample.Argb = color.ToUInt32();
            _summary.Text = $"R {color.R}    G {color.G}    B {color.B}    A {color.A}";
            _alphaText.Text = $"{color.A * 100 / 255.0:0}%";
            _hueText.Text = $"{_plane.Hue:0}°";
            _error.Text = "";
            _apply.IsEnabled = true;
        }
        finally { _syncing = false; }
    }
}
