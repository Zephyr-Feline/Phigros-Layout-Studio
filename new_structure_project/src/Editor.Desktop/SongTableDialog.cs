using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Editor.Application;

namespace Editor.Desktop;

/// <summary>Stage a complete table against the workbench's current order, never the live document.</summary>
internal sealed class SongTableDialog : Window
{
    private readonly TextBox _input = new()
    {
        Name = "SongTableInput", AcceptsReturn = true, AcceptsTab = false,
        PlaceholderText = "在这里粘贴表格数据，也可输入 CSV。例如\n潮汐线,昼,青石,IN,15",
        TextWrapping = TextWrapping.NoWrap, MinHeight = 76, MaxLength = SongTable.MaxInputLength + 1
    };
    private readonly CheckBox _reverse = new() { Name = "SongTableReverse", Content = "倒序填入" };
    private readonly CheckBox _match = new() { Name = "SongTableMatchTitles", Content = "按曲名匹配" };
    private readonly Button _fill = StudioUi.Primary("FillSongTable", "填入工作台");
    private readonly TextBlock _error = StudioUi.Feedback("SongTableError");
    private readonly StackPanel _preview = new() { Name = "SongTablePreview", Spacing = 4 };
    private readonly IReadOnlyList<string> _targets;
    private IReadOnlyList<SongInfoValues>? _parsed;

    public SongTableDialog(IReadOnlyList<string> targets)
    {
        _targets = targets;
        Title = "从表格填入曲目信息";
        Width = 800;
        Height = 570;
        MinWidth = 580;
        MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Themed((window, colors) => window.Background = colors.Surface);
        AutomationProperties.SetName(_input, "粘贴曲名、曲师、谱师、难度、等级五列数据");
        ScrollViewer.SetHorizontalScrollBarVisibility(_input, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(_input, ScrollBarVisibility.Auto);

        var heading = new StackPanel
        {
            Spacing = 5, Margin = new Thickness(0, 0, 0, 12),
            Children =
            {
                StudioUi.Heading($"从表格填入 · {targets.Count} 首歌曲"),
                StudioUi.Note("按「曲名、曲师、谱师、难度、等级」顺序复制五列，可含这行表头。支持制表符或英文逗号分隔。"),
                StudioUi.Note("曲名必填。曲师、谱师留空会清空对应文字。只替换工作台草稿，角色映射、曲绘和样式不变。")
            }
        };
        var cancel = new Button { Name = "CancelSongTable", Content = "取消", IsCancel = true };
        cancel.Click += (_, _) => Close(null);
        _fill.Click += (_, _) =>
        {
            if (_parsed is not null) Close(_parsed);
        };
        var buttons = StudioUi.Actions(cancel, _fill);
        DockPanel.SetDock(buttons, Dock.Right);
        const string matchHint = "按工作台当前曲名匹配，保留原曲名。忽略首尾空白，区分大小写。曲名必须一一对应。";
        ToolTip.SetTip(_match, matchHint);
        AutomationProperties.SetHelpText(_match, matchHint);
        var order = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 14, Children = { _reverse, _match }
        };
        var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0), Children = { buttons, order } };

        var review = new StackPanel
        {
            Margin = new Thickness(0, 10, 0, 6), Spacing = 6, Children =
            {
                _error, Row(["工作台当前曲名", "新曲名", "曲师", "谱师", "难度"], header: true)
            }
        };
        var scroll = new ScrollViewer
        {
            Content = _preview, Padding = StudioUi.ScrollClearance,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var body = new Grid { RowDefinitions = new RowDefinitions("2*,Auto,3*") };
        Grid.SetRow(review, 1);
        Grid.SetRow(scroll, 2);
        body.Children.Add(_input);
        body.Children.Add(review);
        body.Children.Add(scroll);
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        Content = new DockPanel { Margin = new Thickness(20), Children = { heading, footer, body } };
        _input.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) RefreshRows(); };
        _reverse.IsCheckedChanged += (_, _) => ChangeOrder(_reverse, _match);
        _match.IsCheckedChanged += (_, _) => ChangeOrder(_match, _reverse);
        Opened += (_, _) => _input.Focus();
        RefreshRows();
    }

    private void ChangeOrder(CheckBox current, CheckBox other)
    {
        if (current.IsChecked == true && other.IsChecked == true)
            other.IsChecked = false; // Its change event refreshes once with the final order.
        else RefreshRows();
    }

    private void RefreshRows()
    {
        _parsed = null;
        _error.Text = "";
        if (!string.IsNullOrWhiteSpace(_input.Text))
        {
            try
            {
                var parsed = SongTable.Parse(_input.Text, _targets.Count);
                _parsed = _match.IsChecked == true ? SongTable.MatchByTitle(parsed, _targets)
                    : _reverse.IsChecked == true ? parsed.Reverse().ToArray() : parsed;
            }
            catch (InvalidDataException error) { _error.Text = error.Message; }
        }
        _error.IsVisible = !string.IsNullOrEmpty(_error.Text);
        _fill.IsEnabled = _parsed is not null;
        _preview.Children.Clear();
        for (var i = 0; i < _targets.Count; i++)
        {
            var song = _parsed?[i];
            var title = string.IsNullOrWhiteSpace(_targets[i]) ? "（空曲名）" : _targets[i];
            _preview.Children.Add(Row([$"{i + 1:00}   {title}", song?.Title ?? "—",
                song?.Artist ?? "—", song?.Charter ?? "—", song is null ? "—" : $"{song.Difficulty} {song.Level}"]));
        }
    }

    private static Border Row(string[] values, bool header = false)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("1.4*,1.4*,*,*,84"), ColumnSpacing = 8 };
        for (var i = 0; i < values.Length; i++)
        {
            var cell = new TextBlock
            {
                Text = string.IsNullOrEmpty(values[i]) ? "（清空）" : values[i].ReplaceLineEndings(" ↵ "),
                FontSize = header ? 12 : 13, FontWeight = header || i == 1 ? FontWeight.SemiBold : FontWeight.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1
            };
            ToolTip.SetTip(cell, values[i]);
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        return new Border
        {
            Child = grid, Padding = new Thickness(10, 8), CornerRadius = new CornerRadius(5),
            Margin = header ? StudioUi.ScrollClearance : default
        }.Themed((row, palette) => row.Background = header ? palette.Tint : palette.Panel);
    }
}
