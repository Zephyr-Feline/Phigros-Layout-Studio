using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace Editor.Desktop;

/// <summary>Small, self-contained vector glyphs. Labels remain text for keyboard and UI Automation.</summary>
internal static class StudioIcons
{
    public const string Open = "M2 16 L2 4 L8 4 L10 6 L17 6 L17 8 M2 16 L5 9 L19 9 L16 16 Z";
    public const string Save = "M3 3 L14 3 L17 6 L17 17 L3 17 Z M7 3 L7 8 L13 8 L13 3 M6 17 L6 12 L14 12 L14 17";
    public const string Image = "M2 3 L18 3 L18 17 L2 17 Z M2 14 L7 9 L11 13 L14 10 L18 14 M13 6 L13 7 L14 7 L14 6 Z";
    public const string Text = "M4 7 L4 4 L16 4 L16 7 M10 4 L10 16 M7 16 L13 16";
    public const string Undo = "M8 4 L3 9 L8 14 M3 9 L11 9 Q17 9 17 16";
    public const string Fit = "M3 8 L3 3 L8 3 M12 3 L17 3 L17 8 M17 12 L17 17 L12 17 M8 17 L3 17 L3 12 M7 8 L13 8 L13 12 L7 12 Z";
    public const string Find = "M14 8.5 A5.5 5.5 0 1 1 3 8.5 A5.5 5.5 0 1 1 14 8.5 M12.5 12.5 L17 17";
    public const string Export = "M10 2 L10 13 M6 9 L10 13 L14 9 M3 13 L3 17 L17 17 L17 13";
    public const string Grid = "M3 3 L17 3 L17 17 L3 17 Z M10 3 L10 17 M3 10 L17 10";
    public const string Cards = "M2 5 L6 5 L6 15 L2 15 Z M8 3 L12 3 L12 17 L8 17 Z M14 5 L18 5 L18 15 L14 15 Z";
    public const string Layers = "M2 7 L10 3 L18 7 L10 11 Z M2 11 L10 15 L18 11 M2 15 L10 19 L18 15";
    public const string Eye = "M1 10 Q10 -2 19 10 Q10 22 1 10 Z M12.5 10 A2.5 2.5 0 1 1 7.5 10 A2.5 2.5 0 1 1 12.5 10";
    public const string Hidden = "M2 2 L18 18 M2 10 Q3 8 5.5 6.5 M9 4.5 Q15 4 19 10 L16 13 M13 15 Q6 18 1.5 10";
    public const string Locked = "M4 9 L16 9 L16 17 L4 17 Z M6 9 L6 6 A4 4 0 0 1 14 6 L14 9 M10 12 L10 14";
    public const string Unlocked = "M4 9 L16 9 L16 17 L4 17 Z M6 9 L6 6 A4 4 0 0 1 14 6 M10 12 L10 14";

    public static void Decorate(Button button, string path, bool iconOnly = false, bool primary = false)
    {
        var geometry = StreamGeometry.Parse(path);
        button.ContentTemplate = new FuncDataTemplate<string>((label, _) =>
        {
            var icon = new Glyph(geometry, primary);
            if (iconOnly) return icon;
            return new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6,
                Children = { icon, new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center } }
            };
        });
    }

    public static Control Icon(string path) => new Glyph(StreamGeometry.Parse(path), false);

    private sealed class Glyph : Control
    {
        private readonly StreamGeometry _geometry;
        private readonly bool _primary;

        internal Glyph(StreamGeometry geometry, bool primary)
        {
            _geometry = geometry;
            _primary = primary;
            Width = Height = 18;
            VerticalAlignment = VerticalAlignment.Center;
            IsHitTestVisible = false;
            ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            var colors = StudioPalette.For(this);
            var ink = _primary ? colors.Panel : colors.Accent;
            using (context.PushTransform(Matrix.CreateScale(Bounds.Width / 20, Bounds.Height / 20)))
                context.DrawGeometry(null, new Pen(ink, 1.7, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), _geometry);
        }
    }

    public static Control Wordmark()
    {
        var emblem = new Avalonia.Controls.Shapes.Path
        {
            Data = StreamGeometry.Parse("M0 20 L6 0 L13 0 L7 20 Z M11 20 L17 0 L24 0 L21.5 8 L18 8 L14.5 20 Z"),
            Width = 24, Height = 20, VerticalAlignment = VerticalAlignment.Center
        }.Themed((shape, palette) => shape.Fill = palette.Accent);
        var name = new TextBlock
        {
            Text = "PLS", FontWeight = FontWeight.Bold, FontSize = 16, LetterSpacing = 1,
            VerticalAlignment = VerticalAlignment.Center
        }.Themed((label, palette) => label.Foreground = palette.Text);
        var mark = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 14, 0),
            Children = { emblem, name }
        };
        ToolTip.SetTip(mark, App.ProductDisplayName + " · Phigros 曲目排版工作室");
        return mark;
    }
}
