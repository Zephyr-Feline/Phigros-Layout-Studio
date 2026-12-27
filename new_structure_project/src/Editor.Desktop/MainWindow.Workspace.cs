using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Editor.Core;
using HorizontalAlignment = Avalonia.Layout.HorizontalAlignment;
using VerticalAlignment = Avalonia.Layout.VerticalAlignment;

namespace Editor.Desktop;

public sealed partial class MainWindow
{
    private readonly TextBlock _documentMetrics = StudioUi.Note("");
    private readonly Border _quickStart = new() { Name = "QuickStart" };
    private readonly Control _emptyCanvasHint = BuildEmptyCanvasHint();
    private bool _hintDismissed;
    private readonly Dictionary<MenuItem, Func<Task>> _menuActions = [];
    private Menu _mainMenu = null!;

    private void BuildWorkspace(Menu menu, WrapPanel toolbar, Grid body, Grid canvasWorkspace,
        ScrollViewer sidebar, StackPanel sections)
    {
        _mainMenu = menu;
        _documentMetrics.Name = "DocumentMetrics";
        _documentMetrics.VerticalAlignment = VerticalAlignment.Center;
        _documentMetrics.Margin = new Thickness(4, 0, 10, 0);
        _documentMetrics.TextWrapping = TextWrapping.NoWrap;
        _documentMetrics.TextTrimming = TextTrimming.CharacterEllipsis;
        _documentMetrics.MaxLines = 1;
        SizeChanged += (_, _) => UpdateDocumentMetrics();
        _zoomStatus.FontSize = 12;
        _zoomStatus.FontWeight = FontWeight.SemiBold;
        _zoomStatus.Themed((label, colors) => label.Foreground = colors.Secondary);

        var search = new Button
        {
            Name = "SearchCommands", Content = "搜索命令    Ctrl+K", FontSize = 12,
            Padding = new Thickness(10, 4), CornerRadius = new CornerRadius(6)
        }.Themed((button, colors) =>
        {
            button.Background = colors.Surface;
            button.BorderBrush = colors.Border;
            button.Foreground = colors.Secondary;
        });
        StudioIcons.Decorate(search, StudioIcons.Find);
        SetAccessibility(search, "搜索命令", "Ctrl+K 按名称、菜单或快捷键查找命令。");
        search.Click += async (_, _) => await SearchCommands();
        var export = StudioUi.Primary("QuickExport", "导出 PNG");
        StudioIcons.Decorate(export, StudioIcons.Export, primary: true);
        SetAccessibility(export, "导出 PNG", "Ctrl+E 导出 PNG，Ctrl+Shift+E 导出透明 PNG。");
        export.Click += async (_, _) => await RunMenuAction("ExportPng");
        var actions = StudioUi.Actions(search, export);
        actions.Name = "HeaderActions";
        actions.Margin = new Thickness(6, 5, 12, 5);
        var brand = StudioIcons.Wordmark();
        menu.VerticalAlignment = VerticalAlignment.Center;
        menu.HorizontalAlignment = HorizontalAlignment.Left;
        menu.Background = Brushes.Transparent;
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        Grid.SetColumn(menu, 1);
        Grid.SetColumn(actions, 2);
        header.Children.Add(brand);
        header.Children.Add(menu);
        header.Children.Add(actions);

        var tools = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(_documentMetrics, 1);
        _documentMetrics.HorizontalAlignment = HorizontalAlignment.Right;
        tools.Children.Add(toolbar);
        tools.Children.Add(_documentMetrics);
        var menuBar = Bar(header, topLine: false);
        var toolBar = Bar(tools, topLine: false);
        DockPanel.SetDock(menuBar, Dock.Top);
        DockPanel.SetDock(toolBar, Dock.Top);
        _status.Margin = new Thickness(12, 5);
        _status.FontSize = 12;
        _status.Themed((block, palette) => block.Foreground = palette.Text);
        var statusBar = Bar(new ScrollViewer
        {
            MaxHeight = 60, Content = _status, HorizontalScrollBarVisibility =
                Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        }, topLine: true);
        DockPanel.SetDock(statusBar, Dock.Bottom);
        sidebar.Themed((pane, colors) => pane.Background = colors.Surface);
        foreach (var section in sections.Children.OfType<Expander>())
        {
            section.HorizontalAlignment = HorizontalAlignment.Stretch;
            section.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            section.Themed((panel, colors) =>
            {
                panel.Background = colors.Panel;
                panel.BorderBrush = colors.Border;
                panel.Resources["ExpanderHeaderBackground"] = colors.Panel;
                panel.Resources["ExpanderContentBackground"] = colors.Panel;
                panel.Resources["ExpanderBorderBrush"] = colors.Border;
            });
        }
        _layers.Styles.Add(new Style(selector => selector.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(ListBoxItem.PaddingProperty, new Thickness(8, 1)),
                new Setter(ListBoxItem.MinHeightProperty, 32d),
                new Setter(ListBoxItem.MarginProperty, new Thickness(0))
            }
        });
        _layers.Themed((list, colors) =>
        {
            list.Background = colors.Panel;
            list.BorderBrush = colors.Border;
            list.BorderThickness = new Thickness(1);
            list.CornerRadius = new CornerRadius(6);
        });
        Grid.SetRow(_emptyCanvasHint, 1);
        Grid.SetColumn(_emptyCanvasHint, 1);
        canvasWorkspace.Children.Add(_emptyCanvasHint);
        _canvas.AddHandler(PointerPressedEvent, (_, _) => DismissHint(), RoutingStrategies.Tunnel);
        _canvas.AddHandler(PointerWheelChangedEvent, (_, _) => DismissHint(), RoutingStrategies.Tunnel);
        _session.DocumentReplaced += ResetHint;
        Closed += (_, _) => _session.DocumentReplaced -= ResetHint;
        Content = new DockPanel { Children = { menuBar, toolBar, statusBar, body } };

        static Border Bar(Control child, bool topLine) => new Border
        {
            Child = child, BorderThickness = new Thickness(0, topLine ? 1 : 0, 0, topLine ? 0 : 1)
        }.Themed((band, colors) =>
        {
            band.Background = colors.Panel;
            band.BorderBrush = colors.Border;
        });

        void ResetHint() => _hintDismissed = false;
        void DismissHint() { _hintDismissed = true; _emptyCanvasHint.IsVisible = false; }
    }

    private WrapPanel BuildToolbar()
    {
        var toolbar = new WrapPanel { Name = "MainToolbar", Margin = new Thickness(7, 2) };
        StyleTool(AddAsyncButton(toolbar, "Open Project", OpenNative), StudioIcons.Open, "打开工程  Ctrl+O");
        StyleTool(AddAsyncButton(toolbar, "Save Project", async () => { await SaveNative(); }),
            StudioIcons.Save, "保存工程  Ctrl+S");
        AddSeparator();
        StyleTool(AddAsyncButton(toolbar, "Import Image", ImportImage), StudioIcons.Image, "导入一张图片");
        StyleTool(AddButton(toolbar, "Add Text", AddText), StudioIcons.Text, "添加文字图层");
        AddSeparator();
        _undoButton = AddButton(toolbar, "Undo", UndoLastEdit, "Undo");
        StyleTool(_undoButton, StudioIcons.Undo, "撤销  Ctrl+Z");
        StyleTool(AddButton(toolbar, "Fit view", _canvas.FitView, "FitView"), StudioIcons.Fit, "适合窗口  Ctrl+0");
        toolbar.Children.Add(_zoomStatus);
        return toolbar;

        static void StyleTool(Button button, string icon, string tooltip)
        {
            button.Margin = new Thickness(1, 0);
            button.Padding = new Thickness(8, 4);
            button.CornerRadius = new CornerRadius(5);
            button.FontSize = 13;
            button.Background = Brushes.Transparent;
            button.BorderBrush = Brushes.Transparent;
            StudioIcons.Decorate(button, icon);
            SetAccessibility(button, button.Content?.ToString() ?? tooltip, tooltip);
        }

        void AddSeparator() => toolbar.Children.Add(new Border
        {
            Width = 1, Height = 18, Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center
        }.Themed((line, colors) => line.Background = colors.Border));
    }

    private Control BuildLayerHeading()
    {
        var label = StudioUi.Heading("图层", 14);
        var note = StudioUi.Note("上方显示在前");
        note.VerticalAlignment = VerticalAlignment.Center;
        var heading = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children = { StudioIcons.Icon(StudioIcons.Layers), label, note }
        };
        ToolTip.SetTip(heading, "拖动图层行或按 Ctrl+↑/↓ 调整层序。");
        return heading;
    }

    private void BuildQuickStart()
    {
        var panel = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(StudioUi.Heading("从曲绘开始", 15));
        var preset = AddAsyncButton(panel, "生成三曲 / 五曲布局", BuildSongBatch, "QuickSongBatch");
        var grid = AddAsyncButton(panel, "自定义 N 曲网格", BuildSongGrid, "QuickSongGrid");
        foreach (var item in new[] { preset, grid })
        {
            item.HorizontalAlignment = HorizontalAlignment.Stretch;
            item.HorizontalContentAlignment = HorizontalAlignment.Left;
            item.Padding = new Thickness(10, 6);
            item.Margin = new Thickness(0);
            item.CornerRadius = new CornerRadius(5);
            item.Themed((button, colors) =>
            {
                button.Background = colors.Tint;
                button.BorderBrush = Brushes.Transparent;
                button.Foreground = colors.Text;
            });
        }
        StudioIcons.Decorate(preset, StudioIcons.Cards);
        StudioIcons.Decorate(grid, StudioIcons.Grid);
        _quickStart.Child = StudioUi.Panel(panel);
        _layerListHost.Children.Add(_quickStart);
    }

    private static Control BuildEmptyCanvasHint()
    {
        var art = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6)
        };
        foreach (var (ink, offset) in new[] { ("#75AAD7", 10), ("#64E5CD", 0), ("#FFC783", 10) })
        {
            art.Children.Add(new Avalonia.Controls.Shapes.Path
            {
                Width = 50, Height = 50, Margin = new Thickness(0, offset, 0, 0),
                Fill = new SolidColorBrush(Color.Parse(ink)), VerticalAlignment = VerticalAlignment.Top,
                Data = StreamGeometry.Parse("M10 0 L50 0 L42 31 L2 31 Z M1 36 L32 36 L31 40 L0 40 Z M0 44 L20 44 L19 47 L0 47 Z")
            });
        }
        var hint = new StackPanel
        {
            Spacing = 7, Children =
            {
                art,
                new TextBlock { Text = "拖入曲绘，开始排版", Foreground = Brushes.White, FontSize = 23,
                    FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center },
                new TextBlock { Text = "也可从右侧选择三曲、五曲或自定义网格", FontSize = 14,
                    Foreground = new SolidColorBrush(Color.Parse("#C2D7E0")), TextAlignment = TextAlignment.Center }
            }
        };
        return new Viewbox
        {
            Name = "EmptyCanvasHint", IsHitTestVisible = false, Margin = new Thickness(32),
            StretchDirection = StretchDirection.DownOnly, Child = hint
        };
    }

    private void UpdateDocumentMetrics()
    {
        var document = _session.Document;
        _documentMetrics.Text = ClientSize.Width < 940
            ? $"{document.CanvasWidth}×{document.CanvasHeight} · {document.Layers.Count} 层"
            : $"{document.CanvasWidth} × {document.CanvasHeight} px    ·    {document.Layers.Count} 层";
        _quickStart.IsVisible = document.Layers.Count == 0;
        UpdateEmptyHint();
    }

    private void UpdateEmptyHint()
    {
        var document = _session.Document;
        _emptyCanvasHint.IsVisible = !_hintDismissed && !_session.IsDirty && _native.CurrentPath is null &&
            _projects.SourceLabel is null && document.Layers.Count == 0 && document.FixedBackgroundAssetId is null &&
            document.BackgroundArgb == EditorDocument.DefaultBackgroundArgb && !_canvas.ShowSafeArea &&
            _canvas.ManualGuides.Count == 0 && !_canvas.IsInteracting;
    }

    private Grid ColorField(TextBox field, string label) => ColorChip.WithField(field, label, async () =>
    {
        try
        {
            await RunFileOperation(async () =>
            {
                var document = _session.Document;
                var ids = _session.SelectedLayerIds.ToArray();
                var original = field.Text;
                var value = await new StudioColorDialog(document, label, original).FitOwner(this).ShowDialog<uint?>(this);
                if (value is null) return;
                if (field.Text != original || !ReferenceEquals(document, _session.Document) ||
                    (!ReferenceEquals(field, _backgroundColor) && !_session.SelectedLayerIds.SequenceEqual(ids)))
                {
                    _status.Text = "当前选择或草稿已变化，未填入颜色。";
                    return;
                }
                field.Text = $"{value.Value:X8}";
                _status.Text = ReferenceEquals(field, _batchColor) ? "颜色已填入。勾选“应用颜色”并应用批量样式即可生效。" :
                    "颜色已填入。请应用面板中的修改。";
            });
        }
        catch (Exception error) { ShowStatusError(error.Message); }
    });

    private async Task SearchCommands()
    {
        if (_canvas.IsInteracting || _session.ActiveGestureIds.Count > 0 ||
            _layerDragPointer is not null || _fileOperationPending) return;
        try
        {
            RefreshHistoryFeedback();
            var entries = new List<StudioCommand>();
            foreach (var menu in _mainMenu.Items.OfType<MenuItem>())
                Collect(menu, menu.Header?.ToString() ?? "");
            void Collect(MenuItem parent, string category)
            {
                foreach (var entry in parent.Items.OfType<MenuItem>())
                {
                    if (!entry.IsEnabled || ReferenceEquals(entry, _recentMenu)) continue;
                    var label = entry.Header?.ToString() ?? "";
                    if (_menuActions.TryGetValue(entry, out var run))
                        entries.Add(new(label, category, Shortcut(entry.Name), run, entry.Name));
                    else Collect(entry, $"{category} › {label}");
                }
            }
            StudioCommand? chosen = null;
            await RunFileOperation(async () =>
                chosen = await new CommandSearchDialog(entries).ShowDialog<StudioCommand?>(this));
            // Release the modal guard before dispatching commands that open their own dialogs.
            if (chosen is not null) await chosen.Run();
        }
        catch (Exception error) { ShowStatusError(error.Message); }
    }

    private static string Shortcut(string? name) => name switch
    {
        "OpenProject" => "Ctrl+O", "SaveProject" => "Ctrl+S", "SaveProjectAs" => "Ctrl+Shift+S",
        "ExportPng" => "Ctrl+E", "ExportTransparentPng" => "Ctrl+Shift+E",
        "FocusLayerSearch" => "Ctrl+F", "Undo" => "Ctrl+Z", "Redo" => "Ctrl+Y",
        "DuplicateLayers" => "Ctrl+D", "CopySelectedLayers" => "Ctrl+C", "PasteLayers" => "Ctrl+V",
        "FitViewMenu" => "Ctrl+0", "ZoomActualSizeMenu" => "Ctrl+1", "ZoomToSelectionMenu" => "Ctrl+2",
        _ => ""
    };

    private Task RunMenuAction(string name) =>
        _menuActions.Single(pair => pair.Key.Name == name).Value();
}
