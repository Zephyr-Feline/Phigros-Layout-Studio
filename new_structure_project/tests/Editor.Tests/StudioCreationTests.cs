using Avalonia.Threading;
using Editor.Application;
using Editor.Core;
using Editor.Desktop;
using NUnit.Framework;

namespace Editor.Tests;

[NonParallelizable]
public sealed class StudioCreationTests
{
    [TestCase(320, 180)]
    [TestCase(320, 4320)]
    [TestCase(7680, 180)]
    [TestCase(640, 480)]
    [TestCase(800, 600)]
    [TestCase(1920, 1080)]
    public void NewStandaloneLayersAreVisibleAndUndoableOnEverySupportedCanvas(int width, int height)
    {
        AvaloniaTestHost.EnsureStarted();
        var doc = new EditorDocument { CanvasWidth = width, CanvasHeight = height };
        var edit = new EditSession(doc);
        var window = new MainWindow(edit);
        try
        {
            window.Show();
            foreach (var action in new[] { "AddText", "AddShape", "AddBadge" })
            {
                UiTestActions.ClickNamed(window, action);
                Dispatcher.UIThread.RunJobs();
                Assert.That(UiTestActions.Error(window), Is.Null);
                var layer = edit.Document.Layers.Single();
                var b = layer.Bounds;
                Assert.Multiple(() =>
                {
                    Assert.That(b.X, Is.GreaterThanOrEqualTo(0), action);
                    Assert.That(b.Y, Is.GreaterThanOrEqualTo(0), action);
                    Assert.That(b.X + b.Width, Is.LessThanOrEqualTo(width), action);
                    Assert.That(b.Y + b.Height, Is.LessThanOrEqualTo(height), action);
                    Assert.That(ExportPreflight.Inspect(edit.Document, _ => false), Is.Empty);
                    Assert.That(edit.SelectedLayerId, Is.EqualTo(layer.Id));
                    Assert.That(edit.UndoCount, Is.EqualTo(1));
                    if (action == "AddBadge")
                        Assert.That(b.Width / b.Height, Is.EqualTo(EditorDocument.BadgeRatio).Within(1e-12));
                    if (action == "AddText")
                        Assert.That(layer.FontSize / b.Width, Is.EqualTo(54.0 / 650).Within(1e-12));
                    if (width == 1920)
                        Assert.That(b, Is.EqualTo(action switch
                        {
                            "AddText" => new RectD(200, 160, 650, 160),
                            "AddShape" => new RectD(760, 505, 400, 300),
                            _ => new RectD(700, 330, 128, 108)
                        }));
                });
                UiTestActions.ClickNamed(window, "Undo");
                Assert.That(edit.Document.StateEquals(doc), Is.True);
            }
        }
        finally { edit.MarkSaved(); window.Close(); }
    }

    [Test]
    public void AddingTextDoesNotCopyHiddenDraftFromAnEarlierProject()
    {
        AvaloniaTestHost.EnsureStarted();
        var original = new Layer { Kind = LayerKind.Text, Text = "旧工程私有内容" };
        var edit = new EditSession(new EditorDocument { Layers = { original } });
        edit.SetSelection([original.Id]);
        var window = new MainWindow(edit);
        try
        {
            window.Show();
            UiTestActions.ClickNamed(window, "NewProject");
            Dispatcher.UIThread.RunJobs();
            Assert.That(edit.Document.Layers, Is.Empty);
            UiTestActions.ClickNamed(window, "AddText");
            Assert.That(edit.Document.Layers.Single().Text, Is.EqualTo("双击编辑文字"));
            Assert.That(edit.UndoCount, Is.EqualTo(1));
        }
        finally { edit.MarkSaved(); window.Close(); }
    }
}
