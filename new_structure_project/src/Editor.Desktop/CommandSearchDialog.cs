using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Editor.Desktop;

/// <summary>One invocation's enabled menu commands. No history, text inputs or recent files.</summary>
internal sealed record StudioCommand(string Label, string Category, string Shortcut, Func<Task> Run, string? Name)
{
    public override string ToString() => $"{Category} › {Label} {Shortcut}".TrimEnd();

    public string Keywords => Name switch
    {
        "AddGridGuidesMenu" => "网格 行列 边距 间距",
        "OpenSongInfoWorkbench" => "表格 批量填入 按曲名匹配 倒序填入 曲师 谱师 Excel WPS CSV TSV",
        "ExportPng" => "图片 输出宽度 预览 分辨率 适配素材",
        "FocusLayerSearch" => "搜索 筛选",
        _ => ""
    };

    public int Priority => Name switch
    {
        "FocusLayerSearch" => 0, "OpenSongInfoWorkbench" => 1, "AddGridGuidesMenu" => 2,
        "ExportPng" => 3, "BuildSongBatch" => 4, "BuildSongGrid" => 5, "OpenResourcePanelMenu" => 6,
        _ => 7
    };
}

internal sealed class CommandSearchDialog : Window
{
    private readonly TextBox _query = new()
    {
        Name = "CommandQuery", PlaceholderText = "搜索命令，例如 曲名、辅助线、导出 PNG",
        MaxLength = 120, FontSize = 15, MinHeight = 38
    };
    private readonly ListBox _results = new()
    {
        Name = "CommandResults", SelectionMode = SelectionMode.Single,
        ItemTemplate = new FuncDataTemplate<StudioCommand>((entry, _) =>
            entry is null ? new TextBlock() : ResultRow(entry))
    };
    private readonly Button _run = StudioUi.Primary("RunCommand", "执行");
    private readonly TextBlock _summary = StudioUi.Note("");
    private readonly IReadOnlyList<StudioCommand> _commands;

    public CommandSearchDialog(IReadOnlyList<StudioCommand> commands)
    {
        _commands = commands;
        Title = "搜索命令";
        Width = 570;
        Height = 436;
        MinWidth = 440;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Themed((window, palette) => window.Background = palette.Surface);
        AutomationProperties.SetName(_query, "输入命令名称、菜单或快捷键");
        AutomationProperties.SetName(_results, "匹配的命令");
        AutomationProperties.SetLiveSetting(_summary, AutomationLiveSetting.Polite);
        _summary.VerticalAlignment = VerticalAlignment.Center;
        _results.Themed((list, colors) => list.Background = colors.Panel);
        ScrollViewer.SetHorizontalScrollBarVisibility(_results, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        _query.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Filter(); };
        _results.DoubleTapped += (_, e) =>
        {
            if (e.Source is Visual visual &&
                visual.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is StudioCommand selected)
                Close(selected);
        };
        _run.Click += (_, _) => Accept();
        var cancel = new Button { Name = "CancelCommand", Content = "取消", IsCancel = true };
        cancel.Click += (_, _) => Close(null);
        var actions = StudioUi.Actions(cancel, _run);
        DockPanel.SetDock(actions, Dock.Right);
        var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 0), Children = { actions, _summary } };
        DockPanel.SetDock(bottom, Dock.Bottom);
        DockPanel.SetDock(_query, Dock.Top);
        _query.Margin = new Thickness(0, 0, 0, 10);
        Content = new DockPanel
        {
            Margin = new Thickness(16), Children = { _query, bottom, _results }
        };
        AddHandler(KeyDownEvent, Navigate, RoutingStrategies.Tunnel);
        Opened += (_, _) => _query.Focus();
        Filter();
    }

    private void Filter()
    {
        var words = (_query.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var matches = _commands.Where(item => words.All(word =>
            item.ToString().Contains(word, StringComparison.OrdinalIgnoreCase) ||
            item.Keywords.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(item => words.All(word =>
                item.Label.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .ThenBy(item => words.Length == 0 ? item.Priority : 0).ToArray();
        _results.ItemsSource = matches;
        _results.SelectedIndex = matches.Length == 0 ? -1 : 0;
        if (matches.Length > 0) _results.ScrollIntoView(0);
        _run.IsEnabled = matches.Length > 0;
        _summary.Text = matches.Length == 0 ? "没有匹配项，请换个关键词。"
            : $"{matches.Length} 项    ↑ ↓ 选择    Enter 执行    Esc 关闭";
    }

    private void Navigate(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || MainWindow.HasPreedit(_query)) return;
        if (e.Key == Key.Escape) Close(null);
        else if (!_query.IsKeyboardFocusWithin && !_results.IsKeyboardFocusWithin) return;
        else if (e.Key == Key.Enter) Accept();
        else if (e.Key is Key.Up or Key.Down && _results.ItemCount > 0)
        {
            _results.SelectedIndex = (_results.SelectedIndex + (e.Key == Key.Up ? -1 : 1) +
                _results.ItemCount) % _results.ItemCount;
            _results.ScrollIntoView(_results.SelectedIndex);
        }
        else return;
        e.Handled = true;
    }

    private void Accept()
    {
        if (_results.SelectedItem is StudioCommand selected) Close(selected);
    }

    private static Control ResultRow(StudioCommand entry)
    {
        var label = new TextBlock
        {
            Text = entry.Label, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis
        };
        var path = StudioUi.Note(entry.Category);
        path.MaxLines = 1;
        path.TextTrimming = TextTrimming.CharacterEllipsis;
        var shortcut = StudioUi.Note(entry.Shortcut);
        shortcut.VerticalAlignment = VerticalAlignment.Center;
        shortcut.Margin = new Thickness(12, 0, 4, 0);
        DockPanel.SetDock(shortcut, Dock.Right);
        var row = new DockPanel
        {
            Margin = new Thickness(3, 2),
            Children = { shortcut, new StackPanel { Spacing = 1, Children = { label, path } } }
        };
        AutomationProperties.SetName(row, entry.ToString());
        return row;
    }
}
