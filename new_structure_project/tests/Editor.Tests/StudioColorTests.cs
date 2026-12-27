using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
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
public sealed class StudioColorTests
{
    [TestCase("2211aa", "FF2211AA")]
    [TestCase("#ff333344", "FF333344")]
    [TestCase("  #00F230  ", "FF00F230")]
    [TestCase("00000000", "00000000")]
    [TestCase("111112222", null)]
    [TestCase("#124", null)]
    [TestCase("FFFFFF 1", null)]
    [TestCase("GGFFFFFF", null)]
    [TestCase("", null)]
    public void PickerParsesOnlyCompleteRgbOrArgb(string input, string? expected)
    {
        Assert.That(StudioColorDialog.Parse(input)?.ToString("X8"), Is.EqualTo(expected));
    }

    [TestCase("EZ", 0xFF0FB428u)]
    [TestCase("HD", 0xFF0078AFu)]
    [TestCase("IN", 0xFFCF1313u)]
    [TestCase("AT", 0xFF232323u)]
    public void DifficultySwatchesKeepTheExistingRendererColors(string difficulty, uint expected)
    {
        Assert.That(ScenePainter.BadgeColor(difficulty), Is.EqualTo(expected));
    }

    [TestCase("LayerColor", "ApplyLayerProperties", false)]
    [TestCase("BackgroundColor", "ApplyCanvasSettings", false)]
    [TestCase("BatchColor", "ApplyBatchStyle", true)]
    public void ColorChoiceIsOnlyADraftUntilItsOwnPanelIsApplied(string name, string apply, bool batch)
    {
        using var host = new Host(batch);
        var before = host.Edit.Document.Copy();
        var field = Find<TextBox>(host.Window, name);
        var original = field.Text;
        var dialog = host.Open(name);
        var hex = Find<TextBox>(dialog, "ColorValue");
        hex.Text = "#334455";
        Find<Slider>(dialog, "ColorAlpha").Value = 128;
        Assert.That(hex.Text, Is.EqualTo("80334455"));
        host.Click(dialog, "CancelColor");
        Assert.That(field.Text, Is.EqualTo(original));
        Assert.That(host.Edit.RedoCount, Is.EqualTo(1));
        dialog = host.Open(name);
        hex = Find<TextBox>(dialog, "ColorValue");
        hex.Text = "F23";
        Assert.That(Find<Button>(dialog, "ConfirmColor").IsEnabled, Is.False);
        host.Click(dialog, "ConfirmColor");
        Assert.That(dialog.IsVisible, Is.True);
        hex.Text = "80334455";
        host.Click(dialog, "ConfirmColor");
        Assert.That(field.Text, Is.EqualTo("80334455"));
        Assert.That(host.Edit.Document.StateEquals(before), Is.True);
        Assert.That(host.Edit.UndoCount, Is.Zero);
        Assert.That(host.Edit.RedoCount, Is.EqualTo(1));
        if (batch)
        {
            var check = Find<CheckBox>(host.Window, "BatchApplyColor");
            Assert.That(check.IsChecked, Is.False);
            check.IsChecked = true;
        }
        host.Click(host.Window, apply);
        if (name == "BackgroundColor")
            Assert.That(host.Edit.Document.BackgroundArgb, Is.EqualTo(0x80334455u));
        else
            Assert.That(host.Edit.SelectedLayerIds.All(id =>
                host.Edit.Document.Find(id).ColorArgb == 0x80334455u), Is.True);
        Assert.That(host.Edit.UndoCount, Is.EqualTo(1));
        Assert.That(host.Edit.Undo(), Is.True);
        Assert.That(host.Edit.Document.StateEquals(before), Is.True);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void SpectrumMouseKeyboardHueAndAlphaStayInSyncWithTheHexField(bool dark)
    {
        using var host = new Host(false);
        var dialog = host.Open("LayerColor");
        dialog.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var hex = Find<TextBox>(dialog, "ColorValue");
        hex.Text = "80FF0000";
        var hue = Find<Slider>(dialog, "ColorHue");
        hue.Value = 120;
        Assert.That(hex.Text, Is.EqualTo("8000FF00"));
        var plane = Find<Control>(dialog, "ColorPlane");
        dialog.UpdateLayout();
        var center = plane.TranslatePoint(new Point(plane.Bounds.Width / 2, plane.Bounds.Height / 2), dialog)!.Value;
        dialog.MouseDown(center, MouseButton.Left);
        dialog.MouseUp(center, MouseButton.Left);
        var rgb = Color.FromUInt32(StudioColorDialog.Parse(hex.Text)!.Value);
        Assert.That(rgb.A, Is.EqualTo(128));
        Assert.That(rgb.R, Is.EqualTo(64).Within(2));
        Assert.That(rgb.G, Is.EqualTo(128).Within(2));
        Assert.That(rgb.B, Is.EqualTo(64).Within(2));
        plane.Focus();
        var last = hex.Text;
        dialog.KeyPress(Key.Up, RawInputModifiers.Shift, PhysicalKey.None, null);
        Assert.That(hex.Text, Is.Not.EqualTo(last));
        Assert.That(StudioColorDialog.Parse(hex.Text)!.Value >> 24, Is.EqualTo(128));
        Capture(dialog, $"color-{dark}");
        host.Click(dialog, "ProjectColor0");
        Assert.That(hex.Text, Is.EqualTo($"{host.Edit.Document.BackgroundArgb:X8}"));
        host.Click(dialog, "ResetColor");
        Assert.That(hex.Text, Is.EqualTo("FFAA6677"));
        host.Click(dialog, "CancelColor");
        Assert.That(host.Edit.IsDirty, Is.False);
    }

    [Test]
    public void ChangedSelectionCannotReceiveAnEarlierColorDraft()
    {
        using var host = new Host(false);
        var dialog = host.Open("LayerColor");
        Find<TextBox>(dialog, "ColorValue").Text = "FF223344";
        var field = Find<TextBox>(host.Window, "LayerColor");
        host.Edit.SetSelection([host.Edit.Document.Layers.Last().Id]);
        var old = field.Text;
        host.Click(dialog, "ConfirmColor");
        Assert.That(field.Text, Is.EqualTo(old));
        Assert.That(host.Edit.IsDirty, Is.False);
    }

    private sealed class Host : IDisposable
    {
        private readonly FluentTheme _theme = new();
        public MainWindow Window { get; }
        public EditSession Edit { get; }
        public Host(bool multiple)
        {
            AvaloniaTestHost.EnsureStarted();
            Avalonia.Application.Current!.Styles.Add(_theme);
            var document = new EditorDocument
            {
                Layers =
                {
                    new Layer { Name = "甲", Kind = LayerKind.Text, ColorArgb = 0xFFAA6677 },
                    new Layer { Name = "乙", Kind = LayerKind.Text, ColorArgb = 0xFF114488 }
                }
            };
            Edit = new EditSession(document);
            Edit.UpdateLayer(document.Layers[0].Id, layer => layer.Name = "draft");
            Edit.Undo();
            Edit.SetSelection(document.Layers.Take(multiple ? 2 : 1).Select(layer => layer.Id));
            Window = new MainWindow(Edit);
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public Window Open(string field)
        {
            Click(Window, "Pick" + field);
            return Window.OwnedWindows.Single();
        }

        public void Click(Window window, string name)
        {
            UiTestActions.ClickNamed(window, name);
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            foreach (var window in Window.OwnedWindows.ToArray()) window.Close();
            Edit.MarkSaved();
            Window.Close();
            Avalonia.Application.Current!.Styles.Remove(_theme);
        }
    }
}
