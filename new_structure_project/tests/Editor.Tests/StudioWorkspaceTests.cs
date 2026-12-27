using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Editor.Application;
using Editor.Core;
using Editor.Desktop;
using Editor.Formats;
using Editor.Rendering;
using NUnit.Framework;

namespace Editor.Tests;

[NonParallelizable]
public sealed class StudioWorkspaceTests
{
    [TestCase(800, 500, false)]
    [TestCase(800, 500, true)]
    [TestCase(1280, 720, false)]
    [TestCase(1440, 900, true)]
    public void EmptyAndPopulatedWorkspaceKeepCommandsVisibleWithoutChangingTheScene(int width, int height, bool dark)
    {
        using var host = new Host(new EditorDocument(), width, height, dark);
        var window = host.Window;
        var start = Find<Control>(window, "QuickStart");
        var info = Find<TextBlock>(window, "DocumentMetrics");
        var hint = Find<Control>(window, "EmptyCanvasHint");
        var section = Find<Control>(window, "HeaderActions");
        Capture(window, $"start-{width}-{dark}");
        Assert.Multiple(() =>
        {
            Assert.That(start.IsEffectivelyVisible, Is.True);
            Assert.That(hint.IsHitTestVisible, Is.False);
            Assert.That(hint.IsEffectivelyVisible, Is.True);
            Assert.That(info.Text, Does.Contain("2740").And.Contain("1080").And.Contain("0"));
            Assert.That(info.TextLayout.TextLines.Any(line => line.HasCollapsed), Is.False);
            var header = section.TranslatePoint(default, window)!.Value;
            var menu = Find<Menu>(window, "MainMenu");
            Assert.That(header.X, Is.GreaterThanOrEqualTo(menu.TranslatePoint(default, window)!.Value.X +
                menu.Bounds.Width - 0.5));
            Assert.That(header.X + section.Bounds.Width, Is.LessThanOrEqualTo(width));
            Assert.That(host.Edit.UndoCount, Is.Zero);
        });
        UiTestActions.ClickNamed(window, "AddText");
        host.Settle();
        Assert.That(start.IsVisible, Is.False);
        Assert.That(hint.IsVisible, Is.False);
        Assert.That(info.Text, Does.Contain("1 层"));
        Assert.That(host.Edit.UndoCount, Is.EqualTo(1));
        UiTestActions.ClickNamed(window, "Undo");
        host.Settle();
        Assert.That(start.IsVisible, Is.True);
        Assert.That(host.Edit.IsDirty, Is.False);
    }

    [TestCase(800, 500, false)]
    [TestCase(1280, 720, true)]
    [TestCase(1440, 900, false)]
    public void ArtworkAndSelectionRemainUsableOnTheRedesignedWorkspace(int width, int height, bool dark)
    {
        var document = Songs();
        using var host = new Host(document, width, height, dark);
        UiTestActions.ClickNamed(host.Window, "SelectRoleTitle");
        host.Settle();
        var canvas = host.Canvas;
        Capture(host.Window, $"workspace-{width}-{dark}");
        Assert.That(host.Edit.SelectedLayerIds.Count, Is.EqualTo(3));
        Assert.That(canvas.Bounds.Width, Is.GreaterThan(width * 0.45));
        Assert.That(host.Edit.Document.StateEquals(document), Is.True);
        Assert.That(host.Edit.UndoCount, Is.Zero);
        var icon = Find<Control>(host.Window, "QuickExport");
        Assert.That(icon.IsEffectivelyVisible, Is.True);
        Assert.That(icon.TranslatePoint(default, host.Window)!.Value.X + icon.Bounds.Width, Is.LessThanOrEqualTo(width));
        if (width == 1440)
        {
            var dir = TestContext.CurrentContext.WorkDirectory;
            NativePackageStore.Save(Path.Combine(dir, "studio-example.ppgproj"), document, App.ProductVersion);
            File.WriteAllBytes(Path.Combine(dir, "studio-example.png"), PngExporter.Render(document));
        }
    }

    [Test]
    public void CommandSearchFiltersMenuPathsAndRoutesAChosenActionExactlyOnce()
    {
        using var host = new Host(new EditorDocument(), 1280, 720, false);
        host.Canvas.Focus();
        host.Window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.None, null);
        host.Settle();
        var dialog = host.Window.OwnedWindows.Single();
        var search = Find<TextBox>(dialog, "CommandQuery");
        var results = Find<ListBox>(dialog, "CommandResults");
        Assert.That(search.IsFocused, Is.True);
        search.Text = "不可能存在的命令";
        host.Settle();
        Assert.That(results.Items, Is.Empty);
        Assert.That(Find<Button>(dialog, "RunCommand").IsEnabled, Is.False);
        search.Text = "添加 文字";
        host.Settle();
        Assert.That(results.Items.Count, Is.EqualTo(1));
        Capture(dialog, "commands");
        dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        host.Settle();
        Assert.That(host.Window.OwnedWindows, Is.Empty);
        Assert.That(host.Edit.Document.Layers.Single().Kind, Is.EqualTo(LayerKind.Text));
        Assert.That(host.Edit.UndoCount, Is.EqualTo(1));
        UiTestActions.ClickNamed(host.Window, "SearchCommands");
        host.Settle();
        dialog = host.Window.OwnedWindows.Single();
        Find<TextBox>(dialog, "CommandQuery").Text = "排列 居中";
        host.Settle();
        Assert.That(Find<ListBox>(dialog, "CommandResults").Items.Count, Is.EqualTo(4));
        UiTestActions.ClickNamed(dialog, "CancelCommand");
        host.Settle();
        Assert.That(host.Edit.UndoCount, Is.EqualTo(1));
        Assert.That(host.Edit.Document.Layers.Count, Is.EqualTo(1));
    }

    [Test]
    public void EmptyCommandSearchDefaultsToFindAndAChainedDialogReleasesTheModalGuard()
    {
        using var host = new Host(Songs(), 800, 500, true);
        UiTestActions.ClickNamed(host.Window, "SelectRoleTitle");
        host.Settle();
        var before = host.Edit.Document.Copy();
        var selection = host.Edit.SelectedLayerIds.ToArray();
        var batch = Find<Expander>(host.Window, "BatchStyleSection");
        Assert.That(batch.TranslatePoint(default, host.Window)!.Value.Y, Is.LessThan(500));
        UiTestActions.ClickNamed(host.Window, "SearchCommands");
        host.Settle();
        var search = host.Window.OwnedWindows.Single();
        var results = Find<ListBox>(search, "CommandResults");
        Assert.That(results.SelectedItem?.ToString(), Does.Contain("查找图层"));
        Capture(search, "commands-common");
        search.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.None, null);
        Assert.That(results.SelectedIndex, Is.EqualTo(results.ItemCount - 1));
        search.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.None, null);
        Assert.That(results.SelectedIndex, Is.Zero);
        Find<TextBox>(search, "CommandQuery").Text = "网格 辅助线";
        host.Settle();
        Assert.That(results.Items.Count, Is.EqualTo(1));
        search.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        host.Settle();
        var grid = host.Window.OwnedWindows.Single();
        Find<TextBox>(grid, "GridGuideInset").Text = "48";
        Find<TextBox>(grid, "GridGuideGap").Text = "32";
        Capture(grid, "guide-grid");
        UiTestActions.ClickNamed(grid, "ApplyGridGuides");
        host.Settle();
        Assert.That(host.Canvas.ManualGuides.Count, Is.EqualTo(12));
        UiTestActions.ClickNamed(host.Window, "SearchCommands");
        host.Settle();
        search = host.Window.OwnedWindows.Single();
        Find<TextBox>(search, "CommandQuery").Text = "表格";
        host.Settle();
        Assert.That(Find<ListBox>(search, "CommandResults").SelectedItem?.ToString(), Does.Contain("歌曲信息工作台"));
        Find<TextBox>(search, "CommandQuery").Text = "按曲名匹配";
        host.Settle();
        Assert.That(Find<ListBox>(search, "CommandResults").SelectedItem?.ToString(), Does.Contain("歌曲信息工作台"));
        search.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        host.Settle();
        var workbench = host.Window.OwnedWindows.OfType<SongInfoWorkbenchDialog>().Single();
        Assert.That(workbench.Bounds.Height, Is.LessThanOrEqualTo(host.Window.Bounds.Height));
        Assert.That(workbench.Bounds.Width, Is.LessThanOrEqualTo(host.Window.Bounds.Width));
        UiTestActions.ClickNamed(workbench, "OpenSongTable");
        host.Settle();
        var paste = workbench.OwnedWindows.Single();
        Assert.That(paste.Bounds.Height, Is.LessThanOrEqualTo(workbench.Bounds.Height));
        UiTestActions.ClickNamed(paste, "CancelSongTable");
        host.Settle();
        UiTestActions.ClickNamed(workbench, "PickSongInfoCommonColor");
        host.Settle();
        var color = workbench.OwnedWindows.Single();
        Assert.That(color.Bounds.Height, Is.LessThanOrEqualTo(workbench.Bounds.Height));
        Capture(color, "color-compact");
        UiTestActions.ClickNamed(color, "BadgeColorIN");
        UiTestActions.ClickNamed(color, "ConfirmColor");
        host.Settle();
        Assert.That(Find<TextBox>(workbench, "SongInfoCommonColor").Text, Is.EqualTo("FFCF1313"));
        Assert.That(Find<CheckBox>(workbench, "SongInfoApplyColor").IsChecked, Is.False);
        UiTestActions.ClickNamed(workbench, "CancelSongInfo");
        host.Settle();
        Assert.That(host.Edit.SelectedLayerIds, Is.EqualTo(selection));
        Assert.That(host.Edit.Document.StateEquals(before), Is.True);
        Assert.That(host.Edit.UndoCount, Is.Zero);
        Assert.That(host.Window.OwnedWindows, Is.Empty);
    }

    [Test]
    public void QuickSearchNeverInterceptsTextEditingOrCanvasGestures()
    {
        using var host = new Host(new EditorDocument(), 800, 500, false);
        var search = Find<TextBox>(host.Window, "LayerSearch");
        search.Focus();
        host.Window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.None, null);
        Assert.That(host.Window.OwnedWindows, Is.Empty);
        var p = host.Canvas.TranslatePoint(new Point(130, 140), host.Window)!.Value;
        host.Window.MouseDown(p, MouseButton.Left);
        Assert.That(host.Canvas.IsInteracting, Is.True);
        host.Window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.None, null);
        Assert.That(host.Window.OwnedWindows, Is.Empty);
        host.Window.MouseUp(p, MouseButton.Left);
        Assert.That(host.Edit.IsDirty, Is.False);
    }

    internal static EditorDocument Songs()
    {
        var names = new[] { "潮汐线", "余晖回廊", "零点航行" };
        var doc = SongBatch.Create(1920, 1080,
            names.Select((name, i) => new SongArtwork(name, new AssetBlob(Artwork(i)))).ToArray());
        doc.BackgroundBlend = new(Enabled: true, BlurRadius: 14, Darkness: 0.55);
        var index = 0;
        foreach (var layer in doc.Layers)
        {
            if (layer.SongRole == SongRole.Artist) layer.Text = $"音乐人 {index + 1:00}";
            if (layer.SongRole == SongRole.Charter) layer.Text = $"谱面设计 {index + 1:00}";
            if (layer.SongRole == SongRole.Badge)
            {
                layer.Difficulty = new[] { "EZ", "HD", "IN" }[index];
                layer.Level = 6 + index++ * 4;
            }
        }
        return doc;
    }

    // Synthetic scenery for visual regression. No local or third-party assets.
    private static byte[] Artwork(int index)
    {
        const int w = 1040, h = 500;
        var rgb = new (Color Sky, Color Horizon, Color Land)[]
        {
            (Color.Parse("#0A5474"), Color.Parse("#68EADB"), Color.Parse("#0A314A")),
            (Color.Parse("#B94758"), Color.Parse("#FFCE8F"), Color.Parse("#491C46")),
            (Color.Parse("#292660"), Color.Parse("#A59BF2"), Color.Parse("#151345"))
        }[index];
        var sun = Color.Parse("#FFF9E5");
        var pixels = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var t = y / (double)h;
            var u = x / (double)w;
            var color = Mix(rgb.Sky, rgb.Horizon, Math.Min(1, 1.5 * t));
            if (Math.Pow(x - w * (0.38 + index * 0.105), 2) + Math.Pow(y - h * 0.39, 2) < 104 * 104)
                color = sun;
            if ((x * 173 + y * 109 + x * y) % 7919 == 0 && t < 0.42)
                color = Colors.White;
            for (var r = 0; r < 4; r++)
            {
                var s = u * 11 + r * 1.7 + index * 2.5;
                if (t > 0.51 + r * 0.118 + Math.Sin(s) * 0.091 + Math.Cos(s * 2.01) * 0.037 +
                    0.015 * Math.Sin(s * 4.2))
                    color = Mix(rgb.Horizon, rgb.Land, 0.46 + r * 0.18);
            }
            var p = (y * w + x) * 4;
            pixels[p] = color.B;
            pixels[p + 1] = color.G;
            pixels[p + 2] = color.R;
            pixels[p + 3] = 255;
        }
        return TestImages.EncodePng(w, h, pixels);

        static Color Mix(Color a, Color b, double t) =>
            Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
    }

    internal static void Capture(Window window, string label)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        using var frame = new RenderTargetBitmap(new((int)window.Bounds.Width, (int)window.Bounds.Height), new(96, 96));
        frame.Render(window);
        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"studio-{label}.png");
        frame.Save(path, new PngBitmapEncoderOptions());
        TestContext.AddTestAttachment(path, "Synthetic test scene, headless UI.");
    }

    internal static T Find<T>(Control parent, string name) where T : Control =>
        parent.GetLogicalDescendants().OfType<T>().Single(item => item.Name == name);

    private sealed class Host : IDisposable
    {
        private readonly FluentTheme _theme = new();
        public EditSession Edit { get; }
        public MainWindow Window { get; }
        public SceneCanvas Canvas => Window.GetVisualDescendants().OfType<SceneCanvas>().Single();
        public Host(EditorDocument document, int width, int height, bool dark)
        {
            AvaloniaTestHost.EnsureStarted();
            Avalonia.Application.Current!.Styles.Add(_theme);
            Edit = new(document);
            Window = new MainWindow(Edit)
            {
                Width = width, Height = height, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
            };
            Window.Show();
            Settle();
        }
        public void Settle() { Dispatcher.UIThread.RunJobs(); Window.UpdateLayout(); }
        public void Dispose()
        {
            Edit.MarkSaved();
            foreach (var dialog in Window.OwnedWindows.ToArray()) dialog.Close();
            Window.Close();
            Avalonia.Application.Current!.Styles.Remove(_theme);
        }
    }
}
