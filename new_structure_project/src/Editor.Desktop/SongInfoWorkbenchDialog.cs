using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Editor.Application;
using Editor.Core;

namespace Editor.Desktop;

/// <summary>
/// Explicit-role song editor. Suggestions are visible defaults only; every row must be confirmed
/// and the service rejects missing/ambiguous mappings rather than guessing by layer name or index.
/// </summary>
public sealed class SongInfoWorkbenchDialog : Window
{
    private readonly Func<IReadOnlyList<SongInfoEdit>, SongTextStyle?, string?> _apply;
    private readonly PendingSongArtwork _pendingArtwork;
    private readonly List<RowEditor> _rows = [];
    private readonly TextBlock _error;
    private readonly CheckBox _applyFontSize = new()
        { Name = "SongInfoApplyFontSize", Content = "统一字号" };
    private readonly TextBox _fontSize = new() { Name = "SongInfoCommonFontSize" };
    private readonly CheckBox _applyColor = new()
        { Name = "SongInfoApplyColor", Content = "统一颜色" };
    private readonly TextBox _color = new() { Name = "SongInfoCommonColor" };
    private readonly CheckBox _applyBold = new()
        { Name = "SongInfoApplyBold", Content = "统一粗体" };
    private readonly ComboBox _bold = new()
        { Name = "SongInfoCommonBold", ItemsSource = new[] { true, false } };

    public SongInfoWorkbenchDialog(EditorDocument document,
        IReadOnlyList<SongInfoSuggestion> suggestions,
        Func<Window, Task<string?>> chooseArtwork,
        Func<string, Task<LoadedImage>> loadImage,
        Func<IReadOnlyList<SongInfoEdit>, SongTextStyle?, string?> apply)
        : this(document, suggestions, chooseArtwork, loadImage, apply, AssetResourceBudget.MaxDocumentBytes) { }

    internal SongInfoWorkbenchDialog(EditorDocument document,
        IReadOnlyList<SongInfoSuggestion> suggestions,
        Func<Window, Task<string?>> chooseArtwork,
        Func<string, Task<LoadedImage>> loadImage,
        Func<IReadOnlyList<SongInfoEdit>, SongTextStyle?, string?> apply, long maximumPendingBytes)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(suggestions);
        ArgumentNullException.ThrowIfNull(chooseArtwork);
        _apply = apply ?? throw new ArgumentNullException(nameof(apply));
        _pendingArtwork = new PendingSongArtwork(maximumPendingBytes);
        Closed += (_, _) => _pendingArtwork.Close();
        Title = "歌曲信息工作台";
        Width = 960;
        Height = 710;
        MinWidth = 700;
        MinHeight = 470;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Themed((window, colors) => window.Background = colors.Surface);
        _error = StudioUi.Feedback("SongInfoError");
        _bold.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<bool>((value, _) =>
            new TextBlock { Text = value ? "是" : "否" });
        _fontSize.PlaceholderText = "字号";
        _color.PlaceholderText = "AARRGGBB";

        var openTable = new Button
        {
            Name = "OpenSongTable", Content = "从表格填入…", IsEnabled = suggestions.Count > 0,
            CornerRadius = new CornerRadius(6), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        StudioIcons.Decorate(openTable, StudioIcons.Grid);
        openTable.Click += async (_, _) =>
        {
            if (_pendingArtwork.IsLoading || _pendingArtwork.IsClosed) return;
            try
            {
                var values = await new SongTableDialog(_rows.Select(row => row.CurrentTitle).ToArray()).FitOwner(this)
                    .ShowDialog<IReadOnlyList<SongInfoValues>?>(this);
                if (values is null || _pendingArtwork.IsClosed) return;
                for (var i = 0; i < _rows.Count; i++) _rows[i].Fill(values[i]);
                _error.Text = "";
                _rows[0].View.BringIntoView();
                _tableNote.Text = $"已填入 {values.Count} 行草稿，请核对并确认每组的图层映射。";
            }
            catch (Exception error) { _error.Text = UiText.Translate(error.Message); }
        };
        var heading = StudioUi.Heading($"曲目信息  ·  {suggestions.Count} 组");
        heading.Name = "SongInfoHeader";
        _tableNote.Text = suggestions.Count == 0 ? "没有可编辑的歌曲组。"
            : "逐组核对角色映射，确认后一次应用。也可以从 Excel、WPS 或 CSV 粘贴多首歌曲。";
        var intro = new StackPanel { Spacing = 4, Children = { heading, _tableNote } };
        DockPanel.SetDock(openTable, Dock.Right);
        var header = new DockPanel
        {
            Margin = new Thickness(0, 0, 0, 12), Children = { openTable, intro }
        };

        var panel = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, StudioUi.ScrollClearance.Right, 4) };
        var confirmed = StudioUi.Note("");
        confirmed.Name = "SongInfoConfirmationCount";
        confirmed.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        void UpdateCount()
        {
            confirmed.Text = $"已确认 {_rows.Count(row => row.Confirmed)} / {_rows.Count} 组";
            _error.Text = "";
        }
        foreach (var suggestion in suggestions)
        {
            var row = new RowEditor(document, suggestion, () => chooseArtwork(this), loadImage, _rows.Count,
                _pendingArtwork, UpdateCount);
            _rows.Add(row);
            panel.Children.Add(StudioUi.Panel(row.View));
        }
        UpdateCount();
        var styleRow = new WrapPanel();
        AddStyleField(styleRow, _applyFontSize, _fontSize);
        AddStyleField(styleRow, _applyColor, ColorChip.WithField(_color, "公共文字颜色", async () =>
        {
            try
            {
                var value = await new StudioColorDialog(document, "公共文字颜色", _color.Text).FitOwner(this)
                    .ShowDialog<uint?>(this);
                if (value is not null && !_pendingArtwork.IsClosed) _color.Text = $"{value.Value:X8}";
            }
            catch (Exception error) { _error.Text = UiText.Translate(error.Message); }
        }));
        AddStyleField(styleRow, _applyBold, _bold);
        panel.Children.Add(StudioUi.Panel(new StackPanel
        {
            Spacing = 6,
            Children = { StudioUi.Heading("公共文字样式", 15),
                StudioUi.Note("仅影响已映射的曲名、曲师、谱师。未勾选的字段保持原样。"), styleRow }
        }));

        var applyButton = StudioUi.Primary("ApplySongInfo", "应用全部（一次撤销）", isDefault: true);
        applyButton.Click += (_, _) => ApplyAll();
        var cancel = new Button { Name = "CancelSongInfo", Content = "取消", IsCancel = true };
        cancel.Click += (_, _) => Close(false);
        var buttons = StudioUi.Actions(cancel, applyButton);
        DockPanel.SetDock(buttons, Dock.Right);
        var footer = new StackPanel
        {
            Margin = new Thickness(0, 6, 0, 0), Spacing = 4, Children =
            {
                new ScrollViewer { MaxHeight = 76, Content = _error, Padding = StudioUi.ScrollClearance },
                new DockPanel { Children = { buttons, confirmed } }
            }
        };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        Content = new DockPanel
        {
            Margin = new Thickness(18), Children = { header, footer, new ScrollViewer { Content = panel } }
        };
    }

    private readonly TextBlock _tableNote = StudioUi.Note("");

    private static void AddStyleField(Panel panel, CheckBox check, Control field)
    {
        var stack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        check.Margin = new Thickness(8, 0, 2, 0);
        field.Width = field is Grid ? 148 : 92;
        Avalonia.Automation.AutomationProperties.SetName(field, check.Content!.ToString()!);
        stack.Children.Add(check);
        stack.Children.Add(field);
        panel.Children.Add(stack);
    }

    private void ApplyAll()
    {
        _error.Text = "";
        if (_pendingArtwork.IsLoading)
        {
            _error.Text = "曲绘正在读取，请稍后再应用。";
            return;
        }
        if (_rows.Count == 0)
        {
            _error.Text = "没有可编辑的歌曲组。";
            return;
        }
        var edits = new List<SongInfoEdit>(_rows.Count);
        foreach (var row in _rows)
        {
            var edit = row.Build(out var rowError);
            if (edit is null)
            {
                _error.Text = rowError ?? "歌曲信息行无效。";
                row.View.BringIntoView();
                return;
            }
            edits.Add(edit);
        }
        SongTextStyle? style;
        try { style = BuildStyle(); }
        catch (Exception error)
        {
            _error.Text = error.Message;
            return;
        }
        var applyError = _apply(edits, style);
        if (applyError is not null)
        {
            _error.Text = applyError;
            return;
        }
        Close(true);
    }

    private SongTextStyle? BuildStyle()
    {
        if (!_applyFontSize.IsChecked.HasValue || !_applyColor.IsChecked.HasValue ||
            !_applyBold.IsChecked.HasValue)
            throw new InvalidOperationException("公共样式勾选状态无效。");
        double? size = null;
        uint? color = null;
        bool? bold = null;
        if (_applyFontSize.IsChecked == true)
        {
            if (!double.TryParse(_fontSize.Text, NumberStyles.Float, CultureInfo.InvariantCulture,
                out var parsed) || !double.IsFinite(parsed))
                throw new InvalidDataException("公共字号必须是有效数字。");
            size = parsed;
        }
        if (_applyColor.IsChecked == true)
        {
            if ((_color.Text?.Length ?? 0) != 8 ||
                !uint.TryParse(_color.Text, NumberStyles.HexNumber, CultureInfo.InvariantCulture,
                    out var parsedColor))
                throw new InvalidDataException("公共颜色必须为 8 位 AARRGGBB。");
            color = parsedColor;
        }
        if (_applyBold.IsChecked == true)
        {
            if (_bold.SelectedItem is not bool parsedBold)
                throw new InvalidDataException("请选择公共粗体值。");
            bold = parsedBold;
        }
        if (size is null && color is null && bold is null) return null;
        var style = new SongTextStyle(size, color, bold);
        style.Validate();
        return style;
    }

    private sealed class RowEditor
    {
        private readonly int _index;
        private readonly ComboBox _artwork;
        private readonly ComboBox _title;
        private readonly ComboBox _artist;
        private readonly ComboBox _charter;
        private readonly ComboBox _badge;
        private readonly TextBox _titleText;
        private readonly TextBox _artistText;
        private readonly TextBox _charterText;
        private readonly ComboBox _difficulty;
        private readonly TextBox _level;
        private readonly CheckBox _confirm;
        private readonly TextBlock _preview;
        private readonly TextBlock _rowError;
        private readonly TextBlock _replacementStatus;
        private PendingSongArtwork.Entry? _replacement;
        private string? _replacementPath;
        public Control View { get; }
        public bool Confirmed => _confirm.IsChecked == true;
        public string CurrentTitle => _titleText.Text ?? "";

        public void Fill(SongInfoValues values)
        {
            // A pasted table can replace an already confirmed draft in a different order.
            var level = values.Level.ToString(CultureInfo.InvariantCulture);
            if (CurrentTitle != values.Title || (_artistText.Text ?? "") != values.Artist ||
                (_charterText.Text ?? "") != values.Charter || !Equals(_difficulty.SelectedItem, values.Difficulty)
                || _level.Text != level)
                _confirm.IsChecked = false;
            _titleText.Text = values.Title;
            _artistText.Text = values.Artist;
            _charterText.Text = values.Charter;
            _difficulty.SelectedItem = values.Difficulty;
            _level.Text = level;
            UpdatePreview();
        }

        public RowEditor(EditorDocument document, SongInfoSuggestion suggestion,
            Func<Task<string?>> chooseArtwork, Func<string, Task<LoadedImage>> loadImage, int index,
            PendingSongArtwork pendingArtwork, Action confirmationChanged)
        {
            _index = index;
            _groupId = suggestion.GroupId;
            var layers = document.Layers.Where(layer => layer.GroupId == suggestion.GroupId).ToArray();
            _artwork = Choice($"SongInfoArtwork_{index}", layers, LayerKind.Image, suggestion.ArtworkId);
            _title = Choice($"SongInfoTitle_{index}", layers, LayerKind.Text, suggestion.TitleId);
            _artist = Choice($"SongInfoArtist_{index}", layers, LayerKind.Text, suggestion.ArtistId);
            _charter = Choice($"SongInfoCharter_{index}", layers, LayerKind.Text, suggestion.CharterId);
            _badge = Choice($"SongInfoBadge_{index}", layers, LayerKind.Badge, suggestion.BadgeId);
            _titleText = Text($"SongInfoTitleText_{index}", suggestion.Title);
            _artistText = Text($"SongInfoArtistText_{index}", suggestion.Artist);
            _charterText = Text($"SongInfoCharterText_{index}", suggestion.Charter);
            _difficulty = new ComboBox
            {
                Name = $"SongInfoDifficulty_{index}",
                ItemsSource = new[] { "EZ", "HD", "IN", "AT" },
                SelectedItem = suggestion.Difficulty
            };
            _level = Text($"SongInfoLevel_{index}", suggestion.Level.ToString(CultureInfo.InvariantCulture));
            _level.AcceptsReturn = false;
            _confirm = new CheckBox
            {
                Name = $"SongInfoConfirm_{index}",
                Content = "确认角色映射"
            };
            _confirm.IsCheckedChanged += (_, _) => confirmationChanged();
            foreach (var combo in new[] { _artwork, _title, _artist, _charter, _badge })
                combo.SelectionChanged += (_, _) => _confirm.IsChecked = false;
            _preview = StudioUi.Note("");
            _preview.Name = $"SongInfoRowPreview_{index}";
            _preview.MaxLines = 2;
            _preview.TextTrimming = TextTrimming.CharacterEllipsis;
            _rowError = StudioUi.Feedback($"SongInfoRowError_{index}");
            _rowError.IsVisible = false;
            _replacementStatus = new TextBlock
            {
                Name = $"SongInfoReplacement_{index}", TextWrapping = TextWrapping.Wrap,
                FontSize = 12, IsVisible = false
            };
            var replace = new Button
            {
                Name = $"SongInfoReplace_{index}", Content = "替换曲绘…"
            };
            replace.Click += async (_, _) =>
            {
                // One in-flight loader bounds temporary input across every workbench row.
                if (!pendingArtwork.TryBeginLoad()) return;
                replace.IsEnabled = false;
                replace.Content = "读取中…";
                try
                {
                    var path = await chooseArtwork();
                    if (path is null || pendingArtwork.IsClosed) return;
                    var loaded = await loadImage(path);
                    if (pendingArtwork.IsClosed) return;
                    if (loaded.Image is null || loaded.Image.Length == 0 ||
                        loaded.Width <= 0 || loaded.Height <= 0)
                        throw new InvalidDataException("图片尺寸或数据无效。");
                    var fullPath = Path.GetFullPath(path);
                    // Admission happens before retaining this row's new payload or making a copy.
                    var replacement = pendingArtwork.Replace(index, loaded.Image);
                    _replacement = replacement;
                    _replacementPath = fullPath;
                    _replacementStatus.Text = "已选择替换曲绘：" + Path.GetFileName(path);
                    _replacementStatus.IsVisible = true;
                    _rowError.Text = "";
                    _rowError.IsVisible = false;
                }
                catch (Exception error)
                {
                    _rowError.Text = "替换曲绘失败：" + error.Message;
                    _rowError.IsVisible = true;
                }
                finally
                {
                    pendingArtwork.EndLoad();
                    replace.IsEnabled = true;
                    replace.Content = "替换曲绘…";
                }
            };

            var mapping = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*") };
            AddCell(mapping, 0, 0, "曲绘", _artwork);
            AddCell(mapping, 1, 0, "曲名图层", _title);
            AddCell(mapping, 2, 0, "曲师图层", _artist);
            AddCell(mapping, 3, 0, "谱师图层", _charter);
            AddCell(mapping, 4, 0, "难度徽标", _badge);
            var fields = new Grid { ColumnDefinitions = new ColumnDefinitions("1.6*,1.3*,1.3*,90,85") };
            AddCell(fields, 0, 0, "曲名", _titleText);
            AddCell(fields, 1, 0, "曲师", _artistText);
            AddCell(fields, 2, 0, "谱师", _charterText);
            AddCell(fields, 3, 0, "难度", _difficulty);
            AddCell(fields, 4, 0, "等级", _level);
            var original = string.IsNullOrWhiteSpace(suggestion.Title) ? suggestion.GroupLabel : suggestion.Title;
            var label = StudioUi.Heading($"{index + 1:00}    {original.ReplaceLineEndings(" ")}", 15);
            label.MaxLines = 1;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            ToolTip.SetTip(label, $"{original}  ·  {suggestion.GroupLabel}");
            var actions = StudioUi.Actions(replace, _confirm);
            DockPanel.SetDock(actions, Dock.Right);
            View = new StackPanel
            {
                Spacing = 6, Children =
                {
                    new DockPanel { Children = { actions, label } }, mapping, fields,
                    _preview, _replacementStatus, _rowError
                }
            };
            _titleText.TextChanged += (_, _) => UpdatePreview();
            _artistText.TextChanged += (_, _) => UpdatePreview();
            _charterText.TextChanged += (_, _) => UpdatePreview();
            _difficulty.SelectionChanged += (_, _) => UpdatePreview();
            _level.TextChanged += (_, _) => UpdatePreview();
            UpdatePreview();
        }

        public SongInfoEdit? Build(out string? error)
        {
            error = null;
            if (_confirm.IsChecked != true)
            {
                error = $"第 {_index + 1} 行尚未确认角色映射。";
                return null;
            }
            if (_artwork.SelectedItem is not LayerChoice artwork ||
                _title.SelectedItem is not LayerChoice title ||
                _artist.SelectedItem is not LayerChoice artist ||
                _charter.SelectedItem is not LayerChoice charter ||
                _badge.SelectedItem is not LayerChoice badge)
            {
                error = $"第 {_index + 1} 行必须为五个角色选择图层。";
                return null;
            }
            if (new[] { artwork.Id, title.Id, artist.Id, charter.Id, badge.Id }
                .Distinct().Count() != 5)
            {
                error = $"第 {_index + 1} 行的角色不能指向同一个图层。";
                return null;
            }
            if (!int.TryParse(_level.Text, NumberStyles.None, CultureInfo.InvariantCulture,
                out var level) || level < 1)
            {
                error = $"第 {_index + 1} 行等级必须是正整数。";
                return null;
            }
            var mapping = new SongInfoMapping(_groupId, artwork.Id, title.Id, artist.Id, charter.Id, badge.Id);
            return new SongInfoEdit(mapping, new SongInfoValues(
                _titleText.Text ?? "", _artistText.Text ?? "", _charterText.Text ?? "",
                _difficulty.SelectedItem as string ?? "IN", level),
                _replacement?.Bytes, _replacementPath);
        }

        private readonly Guid _groupId;

        private static ComboBox Choice(string name, IReadOnlyList<Layer> layers,
            LayerKind kind, Guid? selected)
        {
            var choices = layers.Where(layer => layer.Kind == kind)
                .Select(layer => new LayerChoice(layer.Id,
                    UiText.DisplayLayerName(layer))).ToArray();
            var combo = new ComboBox { Name = name, ItemsSource = choices };
            combo.SelectedItem = choices.FirstOrDefault(item => item.Id == selected);
            ToolTip.SetTip(combo, combo.SelectedItem?.ToString());
            combo.SelectionChanged += (_, _) => ToolTip.SetTip(combo, combo.SelectedItem?.ToString());
            return combo;
        }

        private static TextBox Text(string name, string text) =>
            new() { Name = name, Text = text, MaxLength = 4000, AcceptsReturn = true, MaxHeight = 72 };

        private static void AddCell(Grid grid, int column, int row, string label, Control field)
        {
            field.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
            var stack = StudioUi.Field(label, field);
            stack.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(stack, column);
            Grid.SetRow(stack, row);
            grid.Children.Add(stack);
        }

        private void UpdatePreview() => _preview.Text =
            $"预览：{_titleText.Text} — {_artistText.Text} / {_charterText.Text} · " +
            $"{_difficulty.SelectedItem ?? "IN"} {_level.Text}";
    }

    private sealed record LayerChoice(Guid Id, string Label)
    {
        public override string ToString() => Label;
    }
}

/// <summary>
/// Workbench-only pending resources. The final document is admitted separately by EditSession;
/// this budget prevents unsubmitted row replacements and repeated copies from accumulating.
/// </summary>
internal sealed class PendingSongArtwork
{
    private readonly long _maximumBytes;
    private readonly Dictionary<int, Entry> _rows = [];
    private bool _loading;
    public bool IsLoading => _loading;
    public bool IsClosed { get; private set; }

    public PendingSongArtwork(long maximumBytes = AssetResourceBudget.MaxDocumentBytes)
    {
        if (maximumBytes is < 1 or > AssetResourceBudget.MaxDocumentBytes)
            throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        _maximumBytes = maximumBytes;
    }

    public Entry Replace(int row, AssetBlob incoming)
    {
        if (IsClosed) throw new InvalidOperationException("歌曲信息工作台已关闭。");
        if (row < 0) throw new ArgumentOutOfRangeException(nameof(row));
        ArgumentNullException.ThrowIfNull(incoming);
        var candidate = _rows.Where(pair => pair.Key != row).Select(pair => pair.Value.Image)
            .Append(incoming);
        // An empty baseline intentionally disallows legacy growth exceptions for pending data.
        AssetResourceBudget.ValidateChange([], candidate, _maximumBytes);
        var retained = _rows.Values.FirstOrDefault(entry => entry.Image.ContentEquals(incoming))
            ?? new Entry(incoming);
        _rows[row] = retained;
        return retained;
    }

    public bool TryBeginLoad()
    {
        if (_loading || IsClosed) return false;
        _loading = true;
        return true;
    }

    public void EndLoad() => _loading = false;
    public void Close() { IsClosed = true; _rows.Clear(); }

    internal sealed class Entry(AssetBlob image)
    {
        private byte[]? _bytes;
        public AssetBlob Image { get; } = image;
        // The current SongInfoEdit contract uses byte[]. Reuse one snapshot per unique payload,
        // including across rows, instead of cloning the same large image in each Build call.
        public byte[] Bytes => _bytes ??= Image.ToArray();
    }
}
