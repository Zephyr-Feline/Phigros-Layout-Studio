using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Editor.Core;

namespace Editor.Desktop;

/// <summary>The small diagram and the confirmed guides share the same fractional positions.</summary>
internal sealed class GuideGridDialog : Window
{
    public GuideGridDialog(int width, int height)
    {
        Title = "等分辅助线";
        Width = 660;
        Height = 400;
        MinWidth = 540;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Themed((window, palette) => window.Background = palette.Surface);
        var columns = new TextBox { Name = "GridGuideColumns", Text = "3" };
        var rows = new TextBox { Name = "GridGuideRows", Text = "3" };
        var inset = new TextBox { Name = "GridGuideInset", Text = "0" };
        var gap = new TextBox { Name = "GridGuideGap", Text = "0" };
        var preview = new GridDiagram(width, height) { Name = "GridGuidePreview", MinHeight = 144 };
        var info = StudioUi.Note("");
        info.Name = "GridGuideInfo";
        var error = StudioUi.Feedback("GridGuideError");
        var apply = StudioUi.Primary("ApplyGridGuides", "添加辅助线", isDefault: true);
        var cancel = new Button { Name = "CancelGridGuides", Content = "取消", IsCancel = true };
        cancel.Click += (_, _) => Close(null);
        apply.Click += (_, _) =>
        {
            if (preview.Grid is { } valid) Close(valid);
        };

        var fields = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 10, RowSpacing = 10
        };
        var inputs = new[] { columns, rows, inset, gap };
        string[] labels = ["列数", "行数", "四边边距（px）", "格间距（px）"];
        for (var i = 0; i < inputs.Length; i++)
        {
            var cell = StudioUi.Field(labels[i], inputs[i]);
            Grid.SetRow(cell, i / 2);
            Grid.SetColumn(cell, i % 2);
            fields.Children.Add(cell);
            inputs[i].PropertyChanged += (_, args) =>
            {
                if (args.Property == TextBox.TextProperty) Update();
            };
        }
        var editor = new StackPanel
        {
            Spacing = 10, Children = { fields, info, error }
        };
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,226"), ColumnSpacing = 16 };
        Grid.SetColumn(editor, 1);
        body.Children.Add(preview);
        body.Children.Add(editor);
        var actions = StudioUi.Actions(cancel, apply);
        DockPanel.SetDock(actions, Dock.Bottom);
        actions.Margin = new Thickness(0, 12, 0, 0);
        Content = new DockPanel
        {
            Margin = new Thickness(18),
            Children =
            {
                actions, new ScrollViewer
                {
                    Padding = StudioUi.ScrollClearance,
                    Content = new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            StudioUi.Heading("等分辅助线"),
                            StudioUi.Note($"画布 {width} × {height} px。保留已有辅助线，重复位置只添加一次。"),
                            StudioUi.Panel(body),
                            StudioUi.Note("辅助线可用于吸附，只在当前会话中可见，不写入工程或 PNG。")
                        }
                    }
                }
            }
        };
        Update();

        void Update()
        {
            try
            {
                if (!int.TryParse(columns.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) ||
                    !int.TryParse(rows.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var y) ||
                    !double.TryParse(inset.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var margin) ||
                    !double.TryParse(gap.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var gutter))
                    throw new InvalidDataException("请填写行列数、边距和间距，小数使用小数点。");
                var layout = GuideGrid.Create(width, height, x, y, margin, gutter);
                preview.Grid = layout;
                info.Text = $"每格 {layout.CellWidth:0.##} × {layout.CellHeight:0.##} px，共 {layout.Guides.Count} 条线。";
                error.Text = "";
            }
            catch (InvalidDataException e)
            {
                preview.Grid = null;
                info.Text = "";
                error.Text = e.Message;
            }
            error.IsVisible = preview.Grid is null;
            info.IsVisible = apply.IsEnabled = preview.Grid is not null;
            AutomationProperties.SetName(preview, $"辅助线预览 {info.Text}");
            preview.InvalidateVisual();
        }
    }

    private sealed class GridDiagram(int width, int height) : Control
    {
        public GuideGrid? Grid { get; set; }

        public override void Render(DrawingContext context)
        {
            if (Bounds.Width <= 20 || Bounds.Height <= 20) return;
            var view = new ViewportTransform(width, height, Bounds.Width - 20, Bounds.Height - 20,
                pan: new PointD(10, 10));
            var page = view.ToView(new RectD(0, 0, width, height));
            context.DrawRectangle(new SolidColorBrush(Color.Parse("#14212F")), null, new Rect(Bounds.Size), 5, 5);
            context.FillRectangle(new SolidColorBrush(Color.Parse("#29445A")),
                new Rect(page.X, page.Y, page.Width, page.Height));
            if (Grid is null) return;
            var pen = new Pen(new SolidColorBrush(Color.Parse("#71F0D6")), 1);
            foreach (var guide in Grid.Guides)
            {
                var offset = guide.Position * view.Scale;
                if (guide.Vertical)
                    context.DrawLine(pen, new Point(page.X + offset, page.Y),
                        new Point(page.X + offset, page.Y + page.Height));
                else
                    context.DrawLine(pen, new Point(page.X, page.Y + offset),
                        new Point(page.X + page.Width, page.Y + offset));
            }
        }
    }
}
