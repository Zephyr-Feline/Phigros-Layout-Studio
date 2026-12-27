using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Editor.Application;
using Editor.Core;
using Editor.Desktop;
using NUnit.Framework;

namespace Editor.Tests;

[NonParallelizable]
public sealed class StudioWorkflowRegressionTests
{
    [TestCase("NextLayerMatch")]
    [TestCase("PreviousLayerMatch")]
    [TestCase("SelectAllLayerMatches")]
    public void SelectingSearchResultsCannotApplyTheOldLayersFieldsToANewTarget(string action)
    {
        using var host = new Host();
        host.Field("LayerName").Text = "第一层的草稿";
        host.Field("TextContent").Text = "第一层未提交的正文";
        host.Field("CanvasWidth").Text = "独立画布草稿";
        host.Search("目标");
        var before = host.Edit.Document.Copy();
        host.Click(action);

        // Matches follow the top-to-bottom list. Previous starts at the last match.
        var target = before.Layers[action == "PreviousLayerMatch" ? 1 : 2];
        Assert.Multiple(() =>
        {
            Assert.That(host.Edit.SelectedLayerId, Is.EqualTo(target.Id));
            Assert.That(host.Field("LayerName").Text, Is.EqualTo(target.Name));
            Assert.That(host.Field("TextContent").Text, Is.EqualTo(target.Text));
            Assert.That(host.Field("LayerX").Text, Is.EqualTo(target.Bounds.X.ToString("0")));
            Assert.That(host.Field("CanvasWidth").Text, Is.EqualTo("独立画布草稿"));
            Assert.That(host.Find<Expander>("BatchStyleSection").IsVisible,
                Is.EqualTo(action == "SelectAllLayerMatches"));
        });
        host.Click("ApplyLayerProperties");
        UiTestActions.Click(host.Window, "Apply Text");
        Assert.That(host.Edit.Document.StateEquals(before), Is.True);
        Assert.That(host.Edit.UndoCount, Is.Zero);
    }

    [Test]
    public void RevisitingTheSameSearchResultDoesNotDiscardDrafts()
    {
        using var host = new Host();
        host.Search("第一层");
        host.Field("LayerName").Text = "尚未应用";
        host.Field("TextContent").Text = "未提交";
        host.Click("NextLayerMatch");
        Assert.That(host.Field("LayerName").Text, Is.EqualTo("尚未应用"));
        Assert.That(host.Field("TextContent").Text, Is.EqualTo("未提交"));
        Assert.That(host.Edit.IsDirty, Is.False);
    }

    [Test]
    public void ClearingSelectionAlsoClearsBatchEditingContext()
    {
        using var host = new Host(multiple: true);
        Assert.That(host.Find<Expander>("BatchStyleSection").IsVisible, Is.True);
        host.Click("ClearSelection");
        Assert.That(host.Edit.SelectedLayerIds, Is.Empty);
        Assert.That(host.Find<Expander>("BatchStyleSection").IsVisible, Is.False);
    }

    [Test]
    public void ApplyingTextThatRemovesThePrimaryMatchRebindsTheInspector()
    {
        using var host = new Host(multiple: true);
        host.Search("内容");
        host.Find<CheckBox>("FilterLayerMatches").IsChecked = true;
        host.Field("TextContent").Text = "已改写";
        UiTestActions.Click(host.Window, "Apply Text");
        Dispatcher.UIThread.RunJobs();
        Assert.That(host.Edit.SelectedLayerIds, Is.EqualTo(new[] { host.Edit.Document.Layers[1].Id }));
        Assert.That(host.Field("LayerName").Text, Is.EqualTo("目标二"));
        Assert.That(host.Field("TextContent").Text, Is.EqualTo("内容 2"));
        Assert.That(host.Find<Expander>("BatchStyleSection").IsVisible, Is.False);
        Assert.That(host.Edit.UndoCount, Is.EqualTo(1));
    }

    [Test]
    public void ApplyingSinglePropertiesAfterBatchStylesDoesNotRestoreOldStyleValues()
    {
        using var host = new Host(multiple: true);
        host.Field("LayerName").Text = "保留名称草稿";
        host.Field("TextContent").Text = "保留文字草稿";
        host.Find<CheckBox>("BatchApplyFontSize").IsChecked = true;
        host.Find<CheckBox>("BatchApplyColor").IsChecked = true;
        host.Field("BatchFontSize").Text = "62";
        host.Field("BatchColor").Text = "FFAABBCC";
        host.Click("ApplyBatchStyle");
        Assert.That(host.Field("LayerName").Text, Is.EqualTo("保留名称草稿"));
        Assert.That(host.Field("TextContent").Text, Is.EqualTo("保留文字草稿"));
        host.Click("ApplyLayerProperties");
        var layer = host.Edit.Document.Layers[0];
        Assert.That(layer.Name, Is.EqualTo("保留名称草稿"));
        Assert.That(layer.FontSize, Is.EqualTo(62));
        Assert.That(layer.ColorArgb, Is.EqualTo(0xFFAABBCCu));
        Assert.That(layer.Text, Is.EqualTo("内容 1"));
        Assert.That(host.Edit.UndoCount, Is.EqualTo(2));
    }

    [TestCase(197)]
    [TestCase(200)]
    public void SafeAreaIsAllOrNothingWhenGuidesAreNearlyFull(int count)
    {
        using var host = new Host();
        var guides = host.Window.GetVisualDescendants().OfType<SceneCanvas>().Single().ManualGuides;
        for (var i = 0; i < count; i++) guides.Add(true, i + 0.25, 1000, 600);
        var before = guides.Items.ToArray();
        host.Click("AddSafeAreaGuidesMenu");
        Assert.Multiple(() =>
        {
            Assert.That(guides.Items, Is.EqualTo(before));
            Assert.That(UiTestActions.Status(host.Window), Does.Contain("上限"));
            Assert.That(host.Edit.UndoCount, Is.Zero);
            Assert.That(host.Edit.IsDirty, Is.False);
        });
    }

    private sealed class Host : IDisposable
    {
        public EditSession Edit { get; }
        public MainWindow Window { get; }
        public Host(bool multiple = false)
        {
            AvaloniaTestHost.EnsureStarted();
            var layers = new[] { "第一层", "目标二", "目标三" }.Select((name, index) => new Layer
            {
                Kind = LayerKind.Text, Name = name, Text = $"内容 {index + 1}",
                Bounds = new RectD(80 + 140 * index, 40, 130, 60)
            }).ToList();
            Edit = new EditSession(new EditorDocument { CanvasWidth = 1000, CanvasHeight = 600, Layers = layers });
            Edit.SetSelection(layers.Take(multiple ? 2 : 1).Select(layer => layer.Id));
            Window = new MainWindow(Edit);
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public T Find<T>(string name) where T : Control =>
            Window.GetLogicalDescendants().OfType<T>().Single(control => control.Name == name);
        public TextBox Field(string name) => Find<TextBox>(name);
        public void Search(string query)
        {
            Field("LayerSearch").Text = query;
            Dispatcher.UIThread.RunJobs();
        }

        public void Click(string name)
        {
            UiTestActions.ClickNamed(Window, name);
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            Edit.MarkSaved();
            Window.Close();
        }
    }
}
