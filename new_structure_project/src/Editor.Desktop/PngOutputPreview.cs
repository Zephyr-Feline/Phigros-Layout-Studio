using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Editor.Core;
using Editor.Rendering;

namespace Editor.Desktop;

/// <summary>Fit the actual output raster into a viewport without allocating a full-size output bitmap.</summary>
internal sealed class PngOutputPreview(EditorDocument snapshot, bool transparent) : Control
{
    private static readonly IBrush Matte = new ImmutableSolidColorBrush(Color.Parse("#121A24"));
    private readonly DecodedImageCache _images = new(32L * 1024 * 1024);
    private readonly BackgroundRenderCache _background = new();
    public bool Transparent { get; } = transparent;

    public PngExportSize? Output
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
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        context.FillRectangle(Matte, new Rect(Bounds.Size));
        if (Output is not { } output)
        {
            DrawLabel(context, "输入有效宽度后显示预览");
            return;
        }
        var fit = Math.Min(Bounds.Width / output.Width, Bounds.Height / output.Height);
        var w = output.Width * fit;
        var h = output.Height * fit;
        var area = new Rect((Bounds.Width - w) / 2, (Bounds.Height - h) / 2, w, h);
        using var clip = context.PushClip(area);
        StudioUi.DrawTransparency(context, area, 10);

        try
        {
            using var viewport = context.PushTransform(Matrix.CreateScale(fit, fit) *
                Matrix.CreateTranslation(area.X, area.Y));
            using var scene = context.PushTransform(PngExporter.OutputTransform(output));
            ScenePainter.Paint(context, snapshot, NativeImaging.Decoder, Transparent, _background, _images);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            context.FillRectangle(Matte, area);
            DrawLabel(context, "预览不可用，请检查工程素材");
        }
    }

    private void DrawLabel(DrawingContext context, string message)
    {
        using var text = new TextLayout(message, Typeface.Default, 13, Brushes.White);
        text.Draw(context, new Point((Bounds.Width - text.Width) / 2, (Bounds.Height - text.Height) / 2));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _images.Clear();
        _background.Clear();
        base.OnDetachedFromVisualTree(e);
    }
}
