using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Editor.Application;
using Editor.Core;
using Editor.Desktop;
using Editor.Rendering;
using NUnit.Framework;

namespace Editor.Tests;

[NonParallelizable]
public sealed class GuideGridAndRoleSelectionTests
{
    [Test]
    public void GuideBatchDeduplicatesBeforeCheckingCapacityAndNotifiesOnce()
    {
        var set = new ManualGuideSet();
        for (var i = 0; i < 198; i++) set.Add(true, i, 1000, 600);
        var changes = 0;
        set.Changed += () => changes++;
        var guides = new ManualGuide[]
            { new(true, 0), new(false, 100), new(true, 450), new(false, 100.00000001) };
        Assert.That(set.AddRange(guides, 1000, 600, out var count), Is.EqualTo(ManualGuideAddResult.Added));
        Assert.That(count, Is.EqualTo(2));
        Assert.That(set.AddRange(guides, 1000, 600, out count), Is.EqualTo(ManualGuideAddResult.Duplicate));
        Assert.That(count, Is.Zero);
        Assert.That(changes, Is.EqualTo(1));
        Assert.That(set.Items.TakeLast(2), Is.EqualTo(new[] { guides[1], guides[2] }));
        set.Clear();
        Assert.That(set.AddRange([new(true, 10), new(false, double.NaN)], 1000, 600, out count),
            Is.EqualTo(ManualGuideAddResult.OutOfRange));
        Assert.That(set.Count, Is.Zero);
        Assert.That(count, Is.Zero);
        Assert.That(changes, Is.EqualTo(2));
    }

    [Test]
    public void DivisionsSkipPageEdgesAndKeepExactLogicalPositions()
    {
        var thirds = GuideGrid.Create(1000, 600, 3, 3, 0, 0);
        Assert.That(thirds.Guides.Select(g => g.Position),
            Is.EqualTo(new[] { 1000d / 3, 2000d / 3, 200, 400 }).Within(1e-9));
        Assert.That(thirds.Guides.Select(g => g.Vertical), Is.EqualTo(new[] { true, true, false, false }));
        var spaced = GuideGrid.Create(1440, 1080, 2, 1, 40, 20);
        Assert.That(spaced.CellWidth, Is.EqualTo(670));
        Assert.That(spaced.CellHeight, Is.EqualTo(1000));
        Assert.That(spaced.Guides.Select(g => g.Position), Is.EqualTo(new[] { 40, 710, 730, 1400, 40, 1040 }));
    }

    [TestCase(0, 2, 0, 0)]
    [TestCase(2, 33, 0, 0)]
    [TestCase(3, 3, -1, 0)]
    [TestCase(3, 3, double.NaN, 0)]
    [TestCase(3, 3, 0, double.PositiveInfinity)]
    [TestCase(3, 3, 0, 300)]
    [TestCase(1, 1, 0, 0)]
    public void InvalidOrEmptyGuideLayoutsAreRejected(int columns, int rows, double inset, double gap)
    {
        Assert.That(() => GuideGrid.Create(1000, 600, columns, rows, inset, gap),
            Throws.TypeOf<InvalidDataException>());
    }

    [Test]
    public void CancellingAndApplyingTheGridOnlyChangeSessionGuides()
    {
        using var host = new Host();
        var before = PngExporter.Render(host.Edit.Document, outputWidth: 400);
        var guides = host.Canvas.ManualGuides;
        guides.Add(true, 120, 1000, 600);
        host.Click("AddGridGuidesMenu");
        var dialog = host.Window.OwnedWindows.Single();
        Host.Find<TextBox>(dialog, "GridGuideColumns").Text = "0";
        Assert.That(UiTestActions.FindNamed(dialog, "ApplyGridGuides").IsEnabled, Is.False);
        UiTestActions.ClickNamed(dialog, "CancelGridGuides");
        Dispatcher.UIThread.RunJobs();
        Assert.That(guides.Count, Is.EqualTo(1));

        host.Click("AddGridGuides");
        dialog = host.Window.OwnedWindows.Single();
        Host.Find<TextBox>(dialog, "GridGuideColumns").Text = "4";
        Host.Find<TextBox>(dialog, "GridGuideRows").Text = "2";
        UiTestActions.ClickNamed(dialog, "ApplyGridGuides");
        Dispatcher.UIThread.RunJobs();
        Assert.That(guides.Positions(true), Is.EqualTo(new[] { 120, 250, 500, 750 }));
        Assert.That(guides.Positions(false), Is.EqualTo(new[] { 300 }));
        Assert.That(host.Edit.UndoCount, Is.Zero);
        Assert.That(host.Edit.IsDirty, Is.False);
        Assert.That(host.Edit.RedoCount, Is.EqualTo(1));
        Assert.That(PngExporter.Render(host.Edit.Document, outputWidth: 400), Is.EqualTo(before));
    }

    [Test]
    public void RoleSelectionUsesExplicitMetadataRespectsFilteringAndSupportsBatchEditing()
    {
        using var host = new Host();
        var before = host.Edit.Document.Copy();
        host.Click("SelectRoleTitle");
        Assert.That(host.Edit.SelectedLayerIds, Is.EqualTo(new[] { before.Layers[1].Id, before.Layers[0].Id }));
        Assert.That(host.Field("LayerName").Text, Is.EqualTo("乙"));
        Assert.That(Host.Find<Expander>(host.Window, "BatchStyleSection").IsVisible, Is.True);
        host.Click("SelectRoleCharter");
        Assert.That(host.Edit.SelectedLayerIds.Count, Is.EqualTo(2), "no matches preserve selection");
        host.Field("LayerSearch").Text = "甲";
        Dispatcher.UIThread.RunJobs();
        Host.Find<CheckBox>(host.Window, "FilterLayerMatches").IsChecked = true;
        host.Click("SelectRoleTitle");
        Assert.That(host.Edit.SelectedLayerIds, Is.EqualTo(new[] { before.Layers[0].Id }));
        Assert.That(host.Field("LayerName").Text, Is.EqualTo("甲"));
        Assert.That(host.Edit.Document.StateEquals(before), Is.True);
        Assert.That(host.Edit.UndoCount, Is.Zero);
        Assert.That(host.Edit.RedoCount, Is.EqualTo(1));
    }

    [Test]
    public void FindShortcutFocusesSearchAndEscapeClearsQueryWithoutEditing()
    {
        using var host = new Host();
        host.Canvas.Focus();
        host.Window.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.None, null);
        var search = host.Field("LayerSearch");
        Assert.That(search.IsFocused, Is.True);
        search.Text = "甲";
        Dispatcher.UIThread.RunJobs();
        host.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
        Assert.That(search.Text, Is.Empty);
        Assert.That(host.Edit.IsDirty, Is.False);
        Assert.That(host.Edit.RedoCount, Is.EqualTo(1));
    }

    private sealed class Host : IDisposable
    {
        public MainWindow Window { get; }
        public EditSession Edit { get; }
        public SceneCanvas Canvas => Window.GetVisualDescendants().OfType<SceneCanvas>().Single();
        public Host()
        {
            AvaloniaTestHost.EnsureStarted();
            var layers = new[] { "甲", "乙", "甲隐藏", "甲锁定", "甲 · title" }.Select((name, i) =>
                new Layer
                {
                    Kind = LayerKind.Text, Name = name, Text = name, GroupId = Guid.NewGuid(),
                    SongRole = i == 4 ? SongRole.None : SongRole.Title,
                    Locked = i == 3, Visible = i != 2, Bounds = new(120 * i, 120, 96, 80)
                }).ToList();
            Edit = new EditSession(new EditorDocument { CanvasWidth = 1000, CanvasHeight = 600, Layers = layers });
            Edit.UpdateLayer(layers[0].Id, layer => layer.Bold = true);
            Edit.Undo();
            Window = new MainWindow(Edit);
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }
        public static T Find<T>(Control root, string name) where T : Control =>
            root.GetLogicalDescendants().OfType<T>().Single(element => element.Name == name);
        public TextBox Field(string name) => Find<TextBox>(Window, name);
        public void Click(string name)
        {
            UiTestActions.ClickNamed(Window, name);
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            Edit.MarkSaved();
            foreach (var owned in Window.OwnedWindows.ToArray()) owned.Close();
            Window.Close();
        }
    }
}
