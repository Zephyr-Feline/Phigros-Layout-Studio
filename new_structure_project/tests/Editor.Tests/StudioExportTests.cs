using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Editor.Application;
using Editor.Core;
using Editor.Desktop;
using Editor.Rendering;
using NUnit.Framework;
using static Editor.Tests.StudioWorkspaceTests;

namespace Editor.Tests;

[NonParallelizable]
public sealed class StudioExportTests
{
    [TestCase(ImageFitMode.Stretch, 0)]
    [TestCase(ImageFitMode.Cover, 37)]
    [TestCase(ImageFitMode.Contain, -45)]
    public void SizeAdviceFindsLastWidthAcceptedByExistingPreflightAndProbesOnlyOnce(ImageFitMode fit, double rotation)
    {
        var doc = ImageDocument();
        var layer = doc.Layers.Single();
        layer.RotationDegrees = rotation;
        layer.ImageCrop = new(0.121, 0.2, 0.645, 0.79);
        layer.ImageFit = fit;
        var before = doc.Copy();
        var probes = 0;
        var advisor = new PngResolutionAdvisor(doc, _ => { probes++; return (417, 241); }, false);
        var high = advisor.Assess(2048);
        Assert.That(high.Warnings.Count, Is.EqualTo(1));
        Assert.That(high.SuggestedWidth, Is.Not.Null);
        var width = high.SuggestedWidth!.Value;
        Assert.That(HasUpscale(width), Is.False);
        Assert.That(HasUpscale(width + 1), Is.True);
        Assert.That(advisor.Assess(1920).SuggestedWidth, Is.EqualTo(width));
        Assert.That(advisor.Assess(width).Warnings, Is.Empty);
        Assert.That(advisor.Assess(width).SuggestedWidth, Is.Null);
        Assert.That(probes, Is.EqualTo(1));
        Assert.That(doc.StateEquals(before), Is.True);

        bool HasUpscale(int value) =>
            ExportPreflight.Inspect(doc, _ => false, value, _ => (417, 241))
                .Any(warning => warning.Kind == ExportWarningKind.LowResolutionArtwork);
    }

    [TestCase(false, 200)]
    [TestCase(true, 500)]
    public void TransparentAdviceIgnoresFixedBackgroundAndBothIgnoreHiddenArtwork(bool transparent, int expected)
    {
        var doc = ImageDocument();
        var background = Guid.NewGuid();
        var bg = doc.AddAsset(background, [4, 5, 6]);
        doc.FixedBackgroundAssetId = background;
        var hidden = doc.Layers[0].Copy();
        hidden.Id = Guid.NewGuid();
        hidden.Visible = false;
        hidden.AssetId = Guid.NewGuid();
        doc.AddAsset(hidden.AssetId.Value, [7]);
        doc.Layers.Add(hidden);
        var calls = 0;
        var review = new PngResolutionAdvisor(doc, asset =>
        {
            calls++;
            return asset == bg ? (200, 120) : (400, 240);
        }, transparent).Assess(1000);
        Assert.That(review.SuggestedWidth, Is.EqualTo(expected));
        Assert.That(calls, Is.EqualTo(transparent ? 1 : 2));
    }

    [Test]
    public void NoInvalidOrUnverifiedWidthIsSuggestedEvenWhenAnImageProbeFails()
    {
        var doc = ImageDocument();
        doc.CanvasWidth = 7680;
        doc.CanvasHeight = 180;
        doc.Layers[0].Bounds = new(0, 0, 7680, 180);
        var impossible = new PngResolutionAdvisor(doc, _ => (1, 1), false).Assess(7680);
        Assert.That(impossible.Warnings, Is.Not.Empty);
        Assert.That(impossible.SuggestedWidth, Is.Null, "width 1 would round down to zero height");
        var minimum = new PngResolutionAdvisor(doc, _ => (22, 1), false).Assess(7680);
        Assert.That(minimum.SuggestedWidth, Is.EqualTo(22));
        var id = Guid.NewGuid();
        var bad = doc.AddAsset(id, [9, 9]);
        doc.FixedBackgroundAssetId = id;
        var missing = new PngResolutionAdvisor(doc, asset => asset == bad
            ? throw new InvalidDataException("bad media") : (150, 150), false).Assess(7680);
        Assert.That(missing.Warnings, Is.Not.Empty);
        Assert.That(missing.SuggestedWidth, Is.Null);
        Assert.That(missing.Unknown, Is.True);
    }

    [TestCase(640, 480, 343)]
    [TestCase(2740, 1080, 523)]
    [TestCase(320, 640, 147)]
    public void OutputPreviewMatchesTheOpaquePngAtOneToOneAndKeepsItFreeOfOverlays(int w, int h, int width)
    {
        AvaloniaTestHost.EnsureStarted();
        var doc = new EditorDocument { CanvasWidth = w, CanvasHeight = h, BackgroundArgb = 0xFF242951 };
        doc.Layers.Add(new Layer { Kind = LayerKind.Shape, Name = "rotation", ColorArgb = 0xFF77FFAA,
            Bounds = new(w / 4.0, h / 4.0, w / 2.0, h / 2.0), RotationDegrees = 35 });
        doc.Layers.Add(new Layer { Kind = LayerKind.Shape, Name = "edge", ColorArgb = 0xFFE42233,
            Bounds = new(w * 0.9, h * 0.75, w * 0.2, h * 0.1) });
        var before = doc.Copy();
        var size = PngExportSize.Create(doc, width);
        var actual = DrawPreview(doc, size, false);
        var reference = TestImages.RenderPng(doc, outputWidth: width);
        var pixels = TestImages.DecodePng(actual).Bgra;
        var png = TestImages.DecodePng(reference).Bgra;
        // Only the rounded top/bottom antialiased boundary can reveal the checkerboard.
        for (var y = 1; y < size.Height - 1; y++)
            Assert.That(pixels.AsSpan(y * width * 4, width * 4).SequenceEqual(png.AsSpan(y * width * 4, width * 4)),
                Is.True, $"output row {y}");
        Assert.That(doc.StateEquals(before), Is.True);
    }

    [Test]
    public void CheckerboardOnlyAppearsInTransparentPreviewAndNeverInThePng()
    {
        AvaloniaTestHost.EnsureStarted();
        var doc = new EditorDocument { CanvasWidth = 400, CanvasHeight = 240, BackgroundArgb = 0xFFA02020 };
        var size = PngExportSize.Create(doc);
        var pixels = TestImages.DecodePng(DrawPreview(doc, size, true)).Bgra;
        Assert.That(pixels.Chunk(4).Select(bytes => BitConverter.ToUInt32(bytes)).Distinct().Count(), Is.EqualTo(2));
        Assert.That(TestImages.DecodePng(TestImages.RenderPng(doc, true)).Bgra.All(value => value == 0), Is.True);
        var plain = TestImages.DecodePng(DrawPreview(doc, size, false)).Bgra;
        Assert.That(plain, Is.EqualTo(TestImages.DecodePng(TestImages.RenderPng(doc)).Bgra));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SizeShortcutsAndFitAreOptInAndRespectQualityPolicy(bool transparent)
    {
        AvaloniaTestHost.EnsureStarted();
        var theme = new FluentTheme();
        Avalonia.Application.Current!.Styles.Add(theme);
        var doc = Songs();
        doc.Layers.First(layer => layer.Kind == LayerKind.Image).ImageCrop = new(0.12, 0.10, 0.75, 0.80);
        var before = doc.Copy();
        var dialog = new PngExportDialog(doc, transparent: transparent,
            defaultPolicy: ExportQualityPolicy.BlockLowResolution)
        {
            RequestedThemeVariant = transparent ? ThemeVariant.Dark : ThemeVariant.Light
        };
        try
        {
            dialog.Show();
            var width = Find<TextBox>(dialog, "PngOutputWidth");
            Assert.That(width.Text, Is.EqualTo("1920"));
            UiTestActions.ClickNamed(dialog, "PngWidth3840");
            Assert.That(width.Text, Is.EqualTo("3840"));
            var confirm = Find<Button>(dialog, "ConfirmPngSize");
            var fit = Find<Button>(dialog, "PngMatchArtwork");
            Assert.That(confirm.IsEnabled, Is.False);
            Assert.That(fit.IsVisible, Is.True);
            Capture(dialog, $"export-{transparent}");
            UiTestActions.ClickNamed(dialog, "PngMatchArtwork");
            Assert.That(int.Parse(width.Text!), Is.LessThan(3840));
            Assert.That(confirm.IsEnabled, Is.True);
            Assert.That(fit.IsVisible, Is.False);
            Assert.That(Find<CheckBox>(dialog, "PngBlockLowResolution").IsChecked, Is.True);
            Assert.That(Find<TextBlock>(dialog, "PngOutputQuality").Text, Does.Contain("未发现源图放大"));
            dialog.Width = dialog.MinWidth;
            dialog.Height = dialog.MinHeight;
            Capture(dialog, $"export-compact-{transparent}");
            Assert.That(confirm.TranslatePoint(default, dialog)!.Value.Y + confirm.Bounds.Height,
                Is.LessThanOrEqualTo(dialog.Bounds.Height));
            width.Text = "0";
            Assert.That(confirm.IsEnabled, Is.False);
            Assert.That(Find<PngOutputPreview>(dialog, "PngPreview").Output, Is.Null);
            Assert.That(fit.IsVisible, Is.False);
            UiTestActions.ClickNamed(dialog, "CancelPngSize");
            Assert.That(doc.StateEquals(before), Is.True);
        }
        finally { dialog.Close(); Avalonia.Application.Current!.Styles.Remove(theme); }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void OnlyWidthIndependentIssuesRequireASeparateReview(bool clipped)
    {
        AvaloniaTestHost.EnsureStarted();
        var theme = new FluentTheme();
        Avalonia.Application.Current!.Styles.Add(theme);
        var doc = ImageDocument();
        var layer = doc.Layers[0];
        if (clipped) layer.Bounds = layer.Bounds with { X = -50 };
        doc.Assets[layer.AssetId!.Value] = new AssetBlob(
            TestImages.EncodePng(400, 240, TestImages.SyntheticBgra(400, 240)));
        var edit = new EditSession(doc);
        var window = new MainWindow(edit) { Width = 800, Height = 500 };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            UiTestActions.ClickNamed(window, "QuickExport");
            Dispatcher.UIThread.RunJobs();
            if (clipped)
            {
                var check = window.OwnedWindows.Single();
                Assert.That(check.Title, Is.EqualTo("PNG 导出检查"));
                var messages = string.Join(" ", check.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
                Assert.That(messages, Does.Contain("部分超出画布").And.Not.Contain("源图分辨率不足"));
                UiTestActions.Click(check, "Export anyway");
                Dispatcher.UIThread.RunJobs();
            }
            var dialog = window.OwnedWindows.OfType<PngExportDialog>().Single();
            Assert.That(dialog.Bounds.Height, Is.LessThanOrEqualTo(window.Bounds.Height));
            Assert.That(Find<TextBlock>(dialog, "PngOutputQuality").Text, Does.Contain("源图分辨率不足"));
            UiTestActions.ClickNamed(dialog, "PngMatchArtwork");
            Assert.That(Find<TextBox>(dialog, "PngOutputWidth").Text, Is.EqualTo("500"));
            Assert.That(Find<TextBlock>(dialog, "PngOutputQuality").Text, Does.Contain("未发现源图放大"));
            UiTestActions.ClickNamed(dialog, "CancelPngSize");
            Dispatcher.UIThread.RunJobs();
            Assert.That(edit.Document.StateEquals(doc), Is.True);
            Assert.That(edit.IsDirty, Is.False);
        }
        finally
        {
            foreach (var child in window.OwnedWindows.ToArray()) child.Close();
            window.Close();
            Avalonia.Application.Current!.Styles.Remove(theme);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ExportShortcutsOpenTheRightReviewAndCanCancelWithoutTouchingTheProject(bool transparent)
    {
        AvaloniaTestHost.EnsureStarted();
        var theme = new FluentTheme();
        Avalonia.Application.Current!.Styles.Add(theme);
        var edit = new EditSession(new EditorDocument());
        var window = new MainWindow(edit);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.GetLogicalDescendants().OfType<SceneCanvas>().Single().Focus();
            window.KeyPress(Key.E, RawInputModifiers.Control | (transparent ? RawInputModifiers.Shift : 0),
                PhysicalKey.None, null);
            Dispatcher.UIThread.RunJobs();
            var dialog = window.OwnedWindows.OfType<PngExportDialog>().Single();
            Assert.That(Find<PngOutputPreview>(dialog, "PngPreview").Transparent, Is.EqualTo(transparent));
            UiTestActions.ClickNamed(dialog, "CancelPngSize");
            Dispatcher.UIThread.RunJobs();
            Assert.That(UiTestActions.Status(window), Does.Contain("取消"));
            Assert.That(edit.IsDirty, Is.False);
            Assert.That(edit.UndoCount, Is.Zero);
        }
        finally
        {
            foreach (var child in window.OwnedWindows.ToArray()) child.Close();
            window.Close();
            Avalonia.Application.Current!.Styles.Remove(theme);
        }
    }

    private static EditorDocument ImageDocument()
    {
        var doc = new EditorDocument { CanvasWidth = 1000, CanvasHeight = 600 };
        var asset = Guid.NewGuid();
        doc.AddAsset(asset, [1, 2, 3]);
        doc.Layers.Add(new Layer { Kind = LayerKind.Image, AssetId = asset, Name = "artwork",
            Bounds = new(0, 0, 800, 480), ImageFit = ImageFitMode.Stretch });
        return doc;
    }

    private static byte[] DrawPreview(EditorDocument doc, PngExportSize output, bool transparent)
    {
        var preview = new PngOutputPreview(doc, transparent) { Output = output };
        var size = new Size(output.Width, output.Height);
        preview.Measure(size);
        preview.Arrange(new Rect(size));
        using var frame = new RenderTargetBitmap(new(output.Width, output.Height), new(96, 96));
        frame.Render(preview);
        using var stream = new MemoryStream();
        frame.Save(stream, new PngBitmapEncoderOptions());
        return stream.ToArray();
    }
}
