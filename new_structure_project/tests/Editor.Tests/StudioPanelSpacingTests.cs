using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Editor.Application;
using Editor.Core;
using Editor.Desktop;
using NUnit.Framework;
using static Editor.Tests.StudioWorkspaceTests;

namespace Editor.Tests;

[NonParallelizable]
public sealed class StudioPanelSpacingTests
{
    private FluentTheme _theme = null!;

    [SetUp]
    public void Start()
    {
        AvaloniaTestHost.EnsureStarted();
        _theme = new FluentTheme();
        Avalonia.Application.Current!.Styles.Add(_theme);
    }

    [TearDown]
    public void Stop() => Avalonia.Application.Current!.Styles.Remove(_theme);

    [TestCase(680, 420, false)]
    [TestCase(898, 508, true)]
    public void WidthControlsAndLongWarningsStayClearOfTheFloatingBar(int width, int height, bool dark)
    {
        var document = Songs();
        foreach (var layer in document.Layers.Where(layer => layer.Kind == LayerKind.Image).ToArray())
        {
            var copy = layer.Copy();
            copy.Id = Guid.NewGuid();
            copy.Name = "超出推荐尺寸的素材 · 需要在导出前核对";
            copy.GroupId = null;
            copy.SongRole = SongRole.None;
            document.Layers.Add(copy);
        }
        var before = document.Copy();
        var dialog = new PngExportDialog(document, transparent: true,
            defaultPolicy: ExportQualityPolicy.BlockLowResolution)
        {
            Width = width, Height = height, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        try
        {
            dialog.Show();
            Find<TextBox>(dialog, "PngOutputWidth").Text = "5760";
            Capture(dialog, $"long-warnings-{width}");
            var text = Find<TextBlock>(dialog, "PngOutputQuality");
            Assert.That(text.Text, Does.Contain("源图分辨率不足"));
            var scroll = text.FindAncestorOfType<ScrollViewer>()!;
            CheckScrollbar(scroll, text, Find<Button>(dialog, "ResetPngSize"), Find<Button>(dialog, "PngWidth3840"));
            Assert.That(Find<Button>(dialog, "ConfirmPngSize").IsEnabled, Is.False);
            Assert.That(document.StateEquals(before), Is.True);
        }
        finally { dialog.Close(); }
    }

    [Test]
    public void TableHeaderAndDataShareColumnsEvenWithVerticalOverflow()
    {
        var targets = Enumerable.Range(0, 12).Select(i => $"歌名 {i}").ToArray();
        var dialog = new SongTableDialog(targets) { Width = 580, Height = 440 };
        try
        {
            dialog.Show();
            Find<TextBox>(dialog, "SongTableInput").Text =
                string.Join("\n", targets.Select(name => $"{name},曲师,谱师,HD,9"));
            Settle(dialog);
            var rows = Find<StackPanel>(dialog, "SongTablePreview");
            var scroll = rows.FindAncestorOfType<ScrollViewer>()!;
            var first = (Border)rows.Children[0];
            CheckScrollbar(scroll, rows, first);
            var firstHeader = dialog.GetLogicalDescendants().OfType<TextBlock>()
                .Single(block => block.Text == "工作台当前曲名");
            var header = firstHeader.FindAncestorOfType<Grid>()!;
            var values = (Grid)first.Child!;
            for (var i = 0; i < 5; i++)
                Assert.That(RectOf(values.Children[i]).Left, Is.EqualTo(RectOf(header.Children[i]).Left).Within(0.5));
        }
        finally { dialog.Close(); }
    }

    [Test]
    public void CompactColorAndGridDialogsKeepTheRightColumnOutsideScrollbarHitAreas()
    {
        var color = new StudioColorDialog(Songs(), "图层颜色", "FF112233") { Height = 420 };
        try
        {
            color.Show();
            Settle(color);
            var swatch = Find<Button>(color, "BadgeColorAT");
            CheckScrollbar(swatch.FindAncestorOfType<ScrollViewer>()!, swatch, Find<TextBox>(color, "ColorValue"));
        }
        finally { color.Close(); }

        var grid = new GuideGridDialog(1440, 1080) { Width = 540, Height = 360 };
        try
        {
            grid.Show();
            var gap = Find<TextBox>(grid, "GridGuideGap");
            gap.Text = "12000";
            Settle(grid);
            var scroll = gap.FindAncestorOfType<ScrollViewer>()!;
            var error = Find<TextBlock>(grid, "GridGuideError");
            Assert.That(error.IsVisible, Is.True);
            Assert.That(Find<Button>(grid, "ApplyGridGuides").IsEnabled, Is.False);
            CheckScrollbar(scroll, gap, error, (Control)scroll.Content!);
        }
        finally { grid.Close(); }
    }

    [TestCase(800, 500)]
    [TestCase(1280, 720)]
    public void ExpandedGroupKeepsMemberActionsAndTwoEqualColumnsAccessible(int width, int height)
    {
        var doc = Songs();
        foreach (var layer in doc.Layers.Where(x => x.SongRole == SongRole.Title))
            layer.Text = "很长的曲名和需要换行的说明\n第二行不应把分组按钮挤出可见区域";
        var session = new EditSession(doc);
        var window = new MainWindow(session) { Width = width, Height = height, RequestedThemeVariant = ThemeVariant.Dark };
        try
        {
            window.Show();
            Find<Expander>(window, "GroupOverview").IsExpanded = true;
            Settle(window);
            var cards = Find<StackPanel>(window, "GroupOverviewCards");
            var first = (Expander)cards.Children[0];
            first.IsExpanded = true;
            Settle(window);
            var scroller = cards.FindAncestorOfType<ScrollViewer>()!;
            var actions = first.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Name is "GroupMemberVisibility" or "GroupMemberLock").ToArray();
            Assert.That(actions.Length, Is.EqualTo(12));
            CheckScrollbar(scroller, first, (Button)first.Header!);
            foreach (var button in actions)
            {
                Assert.That(button.Bounds.Width, Is.GreaterThanOrEqualTo(28));
                Assert.That(button.Bounds.Height, Is.GreaterThanOrEqualTo(24));
                Assert.That(ToolTip.GetTip(button), Is.Not.Null);
                Assert.That(RectOf(button).Right, Is.LessThanOrEqualTo(RectOf(first).Right));
            }
            var select = RectOf(Find<Button>(window, "SelectGroupOverview"));
            var visible = RectOf(Find<Button>(window, "ToggleGroupOverviewVisibility"));
            var locked = RectOf(Find<Button>(window, "ToggleGroupOverviewLock"));
            var ungroup = RectOf(Find<Button>(window, "UngroupGroupOverview"));
            Assert.That(select.Width, Is.EqualTo(visible.Width).Within(1));
            Assert.That(visible.Left, Is.EqualTo(ungroup.Left).Within(0.5));
            Assert.That(select.Left, Is.EqualTo(locked.Left).Within(0.5));
            Assert.That(ungroup.Top, Is.GreaterThanOrEqualTo(visible.Bottom));
            Assert.That(locked.Top, Is.EqualTo(ungroup.Top).Within(0.5));
            Capture(window, $"group-controls-{width}");
            Assert.That(session.Document.StateEquals(doc), Is.True);
            Assert.That(session.UndoCount, Is.Zero);
        }
        finally { session.MarkSaved(); window.Close(); }
    }

    private static void CheckScrollbar(ScrollViewer scroll, params Control[] controls)
    {
        var bar = scroll.GetVisualDescendants().OfType<ScrollBar>().Single(b =>
            b.Orientation == Orientation.Vertical && b.FindAncestorOfType<ScrollViewer>() == scroll);
        Assert.That(scroll.Extent.Height, Is.GreaterThan(scroll.Viewport.Height));
        Assert.That(scroll.AllowAutoHide && bar.IsVisible, Is.True);
        foreach (var control in controls)
            Assert.That(RectOf(control).Right, Is.LessThanOrEqualTo(RectOf(bar).Left), control.Name);
    }

    private static Rect RectOf(Control control) =>
        new(control.TranslatePoint(default, TopLevel.GetTopLevel(control)!)!.Value, control.Bounds.Size);

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
