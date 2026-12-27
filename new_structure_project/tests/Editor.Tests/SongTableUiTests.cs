using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Editor.Application;
using Editor.Core;
using Editor.Desktop;
using Editor.Formats;
using Editor.Rendering;
using NUnit.Framework;
using static Editor.Tests.StudioWorkspaceTests;

namespace Editor.Tests;

[NonParallelizable]
public sealed class SongTableUiTests
{
    private const string Sheet = "曲名\t曲师\t谱师\t难度\t等级\r\n" +
        "浮岛\t凌晨\t初一\tEZ\t5\r\n卡片, 二\t明天\t初二\tHD\t11\r\n夜行\t微光\t初三\tIN\t15\r\n";

    [Test]
    public void SpreadsheetTextInputKeepsTabsAndOnlyInvalidatesAffectedConfirmations()
    {
        using var host = new Host();
        var titles = new List<string>();
        var rows = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var form = host.Dialog;
            var title = Find<TextBox>(form, $"SongInfoTitleText_{i}").Text!;
            var artist = Find<TextBox>(form, $"SongInfoArtistText_{i}").Text;
            var charter = Find<TextBox>(form, $"SongInfoCharterText_{i}").Text;
            var difficulty = Find<ComboBox>(form, $"SongInfoDifficulty_{i}").SelectedItem;
            var level = Find<TextBox>(form, $"SongInfoLevel_{i}").Text;
            titles.Add(title);
            if (i == 1) artist = "修改过的曲师";
            rows.Add($"{title}\t{artist}\t{charter}\t{difficulty}\t{level}");
            Find<CheckBox>(form, $"SongInfoConfirm_{i}").IsChecked = true;
        }
        var table = host.OpenPaste();
        var input = Find<TextBox>(table, "SongTableInput");
        input.Focus();
        input.RaiseEvent(new TextInputEventArgs
        {
            RoutedEvent = InputElement.TextInputEvent, Text = string.Join("\r\n", rows)
        });
        Dispatcher.UIThread.RunJobs();
        Assert.That(input.Text?.Count(c => c == '\t'), Is.EqualTo(12));
        Assert.That(Find<Button>(table, "FillSongTable").IsEnabled, Is.True);
        host.Click(table, "FillSongTable");
        for (var i = 0; i < titles.Count; i++)
        {
            Assert.That(Find<TextBox>(host.Dialog, $"SongInfoTitleText_{i}").Text, Is.EqualTo(titles[i]));
            Assert.That(Find<CheckBox>(host.Dialog, $"SongInfoConfirm_{i}").IsChecked, Is.EqualTo(i != 1));
        }
        Assert.That(host.Edit.UndoCount, Is.Zero);
    }

    [Test]
    public void MatchingUsesUnsavedTitlesAndValidatesAgainOnEveryChange()
    {
        using var host = new Host();
        var form = host.Dialog;
        var before = host.Edit.Document.Copy();
        var titles = new[] { "夜行", "浮岛", "卡片, 二" };
        for (var i = 0; i < titles.Length; i++)
        {
            Find<TextBox>(form, $"SongInfoTitleText_{i}").Text = titles[i];
            Find<CheckBox>(form, $"SongInfoConfirm_{i}").IsChecked = true;
        }
        var table = host.OpenPaste();
        table.Width = table.MinWidth;
        table.Height = table.MinHeight;
        var input = Find<TextBox>(table, "SongTableInput");
        var reverse = Find<CheckBox>(table, "SongTableReverse");
        var match = Find<CheckBox>(table, "SongTableMatchTitles");
        var fill = Find<Button>(table, "FillSongTable");
        input.Text = Sheet;
        reverse.IsChecked = true;
        match.IsChecked = true;
        Assert.That(reverse.IsChecked, Is.False);
        input.Text = Sheet.Replace("夜行", "浮岛");
        Assert.That(fill.IsEnabled, Is.False);
        Assert.That(Find<TextBlock>(table, "SongTableError").Text, Does.Contain("重复"));
        host.Click(table, "FillSongTable");
        Assert.That(form.OwnedWindows.Single(), Is.SameAs(table));
        input.Text = Sheet;
        reverse.IsChecked = true;
        Assert.That(match.IsChecked, Is.False);
        match.IsChecked = true;
        Capture(table, "sheet-match-compact");
        Assert.That(match.TranslatePoint(default, table)!.Value.X + match.Bounds.Width,
            Is.LessThan(fill.TranslatePoint(default, table)!.Value.X));
        Assert.That(fill.IsEnabled, Is.True);
        host.Click(table, "FillSongTable");
        for (var i = 0; i < titles.Length; i++)
        {
            Assert.That(Find<TextBox>(form, $"SongInfoTitleText_{i}").Text, Is.EqualTo(titles[i]));
            var check = Find<CheckBox>(form, $"SongInfoConfirm_{i}");
            Assert.That(check.IsChecked, Is.False);
            check.IsChecked = true;
        }
        Assert.That(host.Edit.Document.StateEquals(before), Is.True);
        host.Click(form, "ApplySongInfo");
        Assert.That(host.Edit.Document.Layers.Where(layer => layer.SongRole == SongRole.Badge)
            .Select(layer => layer.Level), Is.EqualTo(new[] { 15, 5, 11 }));
        Assert.That(host.Edit.UndoCount, Is.EqualTo(1));
        Assert.That(host.Edit.Undo(), Is.True);
        Assert.That(host.Edit.Document.StateEquals(before), Is.True);
    }

    [Test]
    public void GeneratedGroupPlaceholderCannotMatchAnEmptyTitle()
    {
        using var host = new Host();
        Find<TextBox>(host.Dialog, "SongInfoTitleText_0").Text = "";
        var table = host.OpenPaste();
        Find<TextBox>(table, "SongTableInput").Text = Sheet.Replace("浮岛", "第 1 组");
        Find<CheckBox>(table, "SongTableMatchTitles").IsChecked = true;
        Assert.That(Find<Button>(table, "FillSongTable").IsEnabled, Is.False);
        Assert.That(Find<TextBlock>(table, "SongTableError").Text, Does.Contain("空曲名"));
        Find<CheckBox>(table, "SongTableMatchTitles").IsChecked = false;
        Assert.That(Find<Button>(table, "FillSongTable").IsEnabled, Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PastingRequiresExplicitRowConfirmationAndCommitsOnceWithUndoAndReopen(bool reverse)
    {
        using var host = new Host();
        var before = host.Edit.Document.Copy();
        var selection = host.Edit.SelectedLayerIds.ToArray();
        var dialog = host.Dialog;
        dialog.RequestedThemeVariant = reverse ? ThemeVariant.Dark : ThemeVariant.Light;
        var paste = host.OpenPaste();
        paste.RequestedThemeVariant = dialog.RequestedThemeVariant;
        Find<TextBox>(paste, "SongTableInput").Text = Sheet;
        Find<CheckBox>(paste, "SongTableReverse").IsChecked = reverse;
        Assert.That(Find<Button>(paste, "FillSongTable").IsEnabled, Is.True);
        Capture(paste, $"sheet-{reverse}");
        host.Click(paste, "FillSongTable");
        Assert.That(host.Edit.Document.StateEquals(before), Is.True);
        Assert.That(host.Edit.UndoCount, Is.Zero);
        var expected = reverse ? new[] { "夜行", "卡片, 二", "浮岛" } : new[] { "浮岛", "卡片, 二", "夜行" };
        Assert.That(Enumerable.Range(0, 3).Select(i => Find<TextBox>(dialog, $"SongInfoTitleText_{i}").Text),
            Is.EqualTo(expected));
        host.Click(dialog, "ApplySongInfo");
        Assert.That(Find<TextBlock>(dialog, "SongInfoError").Text, Does.Contain("尚未确认"));
        Assert.That(host.Edit.Document.StateEquals(before), Is.True);
        for (var i = 0; i < 3; i++) Find<CheckBox>(dialog, $"SongInfoConfirm_{i}").IsChecked = true;
        Assert.That(Find<TextBlock>(dialog, "SongInfoError").Text, Is.Empty);
        Assert.That(Find<TextBlock>(dialog, "SongInfoConfirmationCount").Text, Does.Contain("3 / 3"));
        Capture(dialog, $"workbench-{reverse}");
        host.Click(dialog, "ApplySongInfo");
        Assert.That(host.Window.OwnedWindows, Is.Empty);
        var after = host.Edit.Document.Copy();
        Assert.Multiple(() =>
        {
            Assert.That(after.Layers.Where(x => x.SongRole == SongRole.Title).Select(x => x.Text), Is.EqualTo(expected));
            Assert.That(after.Layers.Where(x => x.SongRole == SongRole.Badge).Select(x => x.Level),
                Is.EqualTo(reverse ? new[] { 15, 11, 5 } : new[] { 5, 11, 15 }));
            Assert.That(after.Layers.Select(x => (x.Bounds, x.Id, x.GroupId, x.AssetId, x.SongRole)),
                Is.EqualTo(before.Layers.Select(x => (x.Bounds, x.Id, x.GroupId, x.AssetId, x.SongRole))));
            Assert.That(host.Edit.UndoCount, Is.EqualTo(1));
            Assert.That(host.Edit.SelectedLayerIds, Is.EqualTo(selection));
        });
        var file = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"studio-sheet-{reverse}.ppgproj");
        NativePackageStore.Save(file, after, App.ProductVersion);
        var reopened = NativePackageStore.Read(file);
        Assert.That(reopened.StateEquals(after), Is.True);
        Assert.That(PngExporter.Render(reopened, outputWidth: 640), Is.EqualTo(PngExporter.Render(after, outputWidth: 640)));
        host.Edit.Undo();
        Assert.That(host.Edit.Document.StateEquals(before), Is.True);
        host.Edit.Redo();
        Assert.That(host.Edit.Document.StateEquals(after), Is.True);
    }

    [Test]
    public void BadLastRowAndCancelBothPreserveExistingManualDraftAndMappings()
    {
        using var host = new Host();
        var dialog = host.Dialog;
        var draft = Find<TextBox>(dialog, "SongInfoTitleText_0");
        var confirmed = Find<CheckBox>(dialog, "SongInfoConfirm_0");
        draft.Text = "保留手工草稿";
        confirmed.IsChecked = true;
        var paste = host.OpenPaste();
        var input = Find<TextBox>(paste, "SongTableInput");
        input.Text = Sheet;
        input.Text = Sheet.Replace("IN\t15", "IN\t0");
        Assert.That(Find<Button>(paste, "FillSongTable").IsEnabled, Is.False);
        Assert.That(Find<TextBlock>(paste, "SongTableError").Text, Does.Contain("第 4 行"));
        host.Click(paste, "FillSongTable");
        Assert.That(dialog.OwnedWindows.Single(), Is.EqualTo(paste));
        input.Text = Sheet;
        host.Click(paste, "CancelSongTable");
        Assert.That(draft.Text, Is.EqualTo("保留手工草稿"));
        Assert.That(confirmed.IsChecked, Is.True);
        Find<ComboBox>(dialog, "SongInfoTitle_0").SelectedIndex = 1;
        Assert.That(confirmed.IsChecked, Is.False, "changed mappings must be reconfirmed");
        host.Click(dialog, "CancelSongInfo");
        Assert.That(host.Edit.IsDirty, Is.False);
        Assert.That(host.Edit.UndoCount, Is.Zero);
    }

    [Test]
    public void CompactWorkbenchKeepsActionsReachableAndAnUnchangedApplyPreservesDrafts()
    {
        using var host = new Host();
        var dialog = host.Dialog;
        dialog.Width = 700;
        dialog.Height = 500;
        Capture(dialog, "workbench-compact");
        var apply = Find<Button>(dialog, "ApplySongInfo");
        Assert.That(apply.TranslatePoint(default, dialog)!.Value.Y + apply.Bounds.Height,
            Is.LessThanOrEqualTo(dialog.Bounds.Height));
        for (var i = 0; i < 3; i++) Find<CheckBox>(dialog, $"SongInfoConfirm_{i}").IsChecked = true;
        host.Click(dialog, "ApplySongInfo");
        Assert.That(host.Edit.IsDirty, Is.False);
        Assert.That(host.Edit.UndoCount, Is.Zero);
        Assert.That(UiTestActions.Status(host.Window), Does.Contain("未更改"));
        Assert.That(Find<TextBox>(host.Window, "CanvasWidth").Text, Is.EqualTo("画布草稿"));
    }

    private sealed class Host : IDisposable
    {
        private readonly FluentTheme _theme = new();
        public MainWindow Window { get; }
        public SongInfoWorkbenchDialog Dialog { get; }
        public EditSession Edit { get; }
        public Host()
        {
            AvaloniaTestHost.EnsureStarted();
            Avalonia.Application.Current!.Styles.Add(_theme);
            var document = Songs();
            Edit = new EditSession(document);
            Edit.SetSelection(document.Layers.Where(layer => layer.SongRole == SongRole.Artwork).Select(layer => layer.Id));
            Window = new MainWindow(Edit);
            Window.Show();
            Find<TextBox>(Window, "CanvasWidth").Text = "画布草稿";
            Click(Window, "OpenSongInfoWorkbench");
            Dialog = Window.OwnedWindows.OfType<SongInfoWorkbenchDialog>().Single();
        }

        public Window OpenPaste()
        {
            Click(Dialog, "OpenSongTable");
            return Dialog.OwnedWindows.Single();
        }
        public void Click(Window window, string name)
        {
            UiTestActions.ClickNamed(window, name);
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
        }
        public void Dispose()
        {
            Edit.MarkSaved();
            foreach (var owned in Dialog.OwnedWindows.ToArray()) owned.Close();
            foreach (var owned in Window.OwnedWindows.ToArray()) owned.Close();
            Window.Close();
            Avalonia.Application.Current!.Styles.Remove(_theme);
        }
    }
}
