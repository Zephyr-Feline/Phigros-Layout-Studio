using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace Editor.Desktop;

/// <summary>Window chrome only. Document colors and exported artwork do not use this palette.</summary>
internal sealed record StudioPalette(
    IBrush Surface, IBrush Panel, IBrush Border, IBrush Text, IBrush Secondary,
    IBrush Accent, IBrush Tint, IBrush Error, IBrush Warning)
{
    private static IBrush Brush(string hex) => new ImmutableSolidColorBrush(Color.Parse(hex));

    private static readonly StudioPalette Light = new(
        Brush("#F2F5F8"), Brush("#FFFFFF"), Brush("#D7DFE7"), Brush("#182635"), Brush("#495F72"),
        Brush("#006C62"), Brush("#D9F4EF"), Brush("#AA2436"), Brush("#86410B"));

    private static readonly StudioPalette Dark = new(
        Brush("#151B24"), Brush("#1F2935"), Brush("#364454"), Brush("#EDF4FB"), Brush("#B4C5D5"),
        Brush("#64E5CD"), Brush("#173E3E"), Brush("#FFABAB"), Brush("#FFCA81"));

    public static StudioPalette For(StyledElement element) =>
        element.ActualThemeVariant == ThemeVariant.Dark ? Dark : Light;
}

internal static class StudioUi
{
    // The floating Fluent scrollbar has a 16 DIP hit target even when its thumb looks thin.
    public static readonly Thickness ScrollClearance = new(0, 0, 18, 0);

    // Constrain initial size before CenterOwner runs. Only use with dialogs that have
    // explicit finite dimensions, reachable footer buttons and a scrollable body.
    public static T FitOwner<T>(this T dialog, Window owner) where T : Window
    {
        if (owner.ClientSize.Width > 0 && owner.ClientSize.Height > 0)
        {
            dialog.Width = Math.Min(dialog.Width, Math.Max(dialog.MinWidth, owner.ClientSize.Width - 16));
            dialog.Height = Math.Min(dialog.Height, Math.Max(dialog.MinHeight, owner.ClientSize.Height - 16));
        }
        return dialog;
    }

    private static readonly IBrush CheckLight = new ImmutableSolidColorBrush(Color.Parse("#DAE1E9"));
    private static readonly IBrush CheckDark = new ImmutableSolidColorBrush(Color.Parse("#B3C0CE"));

    public static void DrawTransparency(DrawingContext context, Rect area, double tileSize)
    {
        using var clip = context.PushClip(area);
        context.FillRectangle(CheckLight, area);
        var side = Math.Max(tileSize, Math.Ceiling(Math.Max(area.Width, area.Height) / 80));
        for (var y = 0; y * side < area.Height; y++)
        for (var x = y % 2; x * side < area.Width; x += 2)
            context.FillRectangle(CheckDark, new Rect(area.X + x * side, area.Y + y * side, side, side));
    }

    // Subscribe to the element itself, not the application. Closed dialogs and recycled rows
    // must not be retained by a long-lived palette event.
    public static T Themed<T>(this T control, Action<T, StudioPalette> apply) where T : StyledElement
    {
        apply(control, StudioPalette.For(control));
        control.ActualThemeVariantChanged += (_, _) => apply(control, StudioPalette.For(control));
        return control;
    }

    public static TextBlock Note(string text, double size = 12) => new TextBlock
    {
        Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap
    }.Themed((block, colors) => block.Foreground = colors.Secondary);

    public static TextBlock Feedback(string name, bool warning = false)
    {
        var message = new TextBlock { Name = name, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        return message.Themed((block, colors) =>
            block.Foreground = warning ? colors.Warning : colors.Error);
    }

    public static TextBlock Heading(string text, double size = 18) => new TextBlock
    {
        Text = text, FontSize = size, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap
    }.Themed((block, colors) => block.Foreground = colors.Text);

    public static Border Panel(Control child, double padding = 14) => new Border
    {
        Child = child, Padding = new Thickness(padding),
        CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1)
    }.Themed((panel, colors) =>
    {
        panel.Background = colors.Panel;
        panel.BorderBrush = colors.Border;
    });

    public static Button Primary(string name, string label, bool isDefault = false)
    {
        var button = new Button
        {
            Name = name, Content = label, IsDefault = isDefault,
            CornerRadius = new CornerRadius(6), FontWeight = FontWeight.SemiBold,
            Padding = new Thickness(14, 6), HorizontalContentAlignment = HorizontalAlignment.Center
        };
        return button.Themed((item, colors) =>
        {
            item.Background = colors.Accent;
            item.Foreground = colors.Panel;
            item.BorderBrush = Brushes.Transparent;
        });
    }

    public static StackPanel Field(string caption, Control field)
    {
        AutomationProperties.SetName(field, caption);
        return new StackPanel { Spacing = 4, Children = { Note(caption), field } };
    }

    public static StackPanel Actions(params Control[] controls)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8
        };
        foreach (var item in controls) row.Children.Add(item);
        return row;
    }
}
