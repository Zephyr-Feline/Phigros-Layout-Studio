using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Editor.Application;
using Editor.Core;
using Editor.Rendering;

namespace Editor.Desktop;

/// <summary>Output-only sizing; edits here never enter the document or undo history.</summary>
public sealed class PngExportDialog : Window
{
    public PngExportDialog(EditorDocument document,
        Func<AssetBlob, (int Width, int Height)>? readImageDimensions = null,
        bool transparent = false,
        ExportQualityPolicy defaultPolicy = ExportQualityPolicy.Notify)
    {
        var snapshot = document.Copy();
        var advisor = new PngResolutionAdvisor(snapshot, readImageDimensions ?? ImageAssetValidator.ReadEncodedDimensions,
            transparent);
        Title = transparent ? "导出透明 PNG" : "导出 PNG";
        Width = 898;
        Height = 508;
        MinWidth = 680;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Themed((window, colors) => window.Background = colors.Surface);
        var width = new TextBox { Name = "PngOutputWidth",
            Text = snapshot.CanvasWidth.ToString(CultureInfo.InvariantCulture) };
        var preview = new PngOutputPreview(snapshot, transparent) { Name = "PngPreview", IsHitTestVisible = false };
        var result = StudioUi.Heading("", 17);
        result.Name = "PngOutputSize";
        var scale = StudioUi.Note("");
        scale.Name = "PngOutputScale";
        var quality = StudioUi.Note("");
        quality.Name = "PngOutputQuality";
        Avalonia.Automation.AutomationProperties.SetLiveSetting(quality, Avalonia.Automation.AutomationLiveSetting.Polite);
        var block = new CheckBox
        {
            Name = "PngBlockLowResolution", Content = "发现源图放大提示时禁止继续",
            IsChecked = defaultPolicy == ExportQualityPolicy.BlockLowResolution
        };
        var next = StudioUi.Primary("ConfirmPngSize", "继续选择位置", isDefault: true);
        var cancel = new Button { Name = "CancelPngSize", Content = "取消", IsCancel = true };
        var original = new Button { Name = "ResetPngSize", Content = "使用画布尺寸" };
        var match = new Button { Name = "PngMatchArtwork", IsVisible = false };
        ToolTip.SetTip(match, "采用当前素材不触发放大提示的最大有效宽度。不会修改画布或素材。");
        int? suggestedWidth = null;
        original.Click += (_, _) => SetWidth(snapshot.CanvasWidth);
        match.Click += (_, _) => { if (suggestedWidth is int value) SetWidth(value); };
        cancel.Click += (_, _) => Close();
        next.Click += (_, _) =>
        {
            if (next.IsEnabled && TrySize(out var size)) Close((int?)size.Width);
        };
        var shortcuts = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*"), ColumnSpacing = 5 };
        foreach (var value in new[] { 1280, 1920, 2560, 3840 })
        {
            var button = new Button
            {
                Name = $"PngWidth{value}", Content = value.ToString(CultureInfo.InvariantCulture),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center
            };
            try
            {
                var size = PngExportSize.Create(snapshot, value);
                ToolTip.SetTip(button, $"{size.Width} × {size.Height} 像素");
            }
            catch (InvalidDataException)
            {
                button.IsEnabled = false;
                ToolTip.SetTip(button, "该宽度超过当前比例的导出上限。");
            }
            button.Click += (_, _) => SetWidth(value);
            Grid.SetColumn(button, shortcuts.Children.Count);
            shortcuts.Children.Add(button);
        }

        var previewHeader = new StackPanel
        {
            Spacing = 4, Margin = new Thickness(0, 0, 0, 10),
            Children =
            {
                StudioUi.Heading(transparent ? "透明 PNG 预览" : "PNG 预览"),
                StudioUi.Note(transparent ? "已隐藏画布背景。棋盘格表示透明区域。" :
                    "仅显示导出内容。辅助线、选框和安全区不会写入图片。")
            }
        };
        DockPanel.SetDock(previewHeader, Dock.Top);
        var viewer = new DockPanel
        {
            Children = { previewHeader, new Border
            {
                Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#121A24")),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Child = preview
            } }
        };
        original.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(original, Dock.Right);
        Avalonia.Automation.AutomationProperties.SetName(width, "导出宽度（像素）");
        var controls = new StackPanel
        {
            Spacing = 8, Children =
            {
                StudioUi.Heading("输出宽度", 16),
                StudioUi.Note("单位为像素，高度随画布比例自动计算。"),
                new DockPanel { Children = { original, width } },
                shortcuts,
                new Separator { Margin = new Thickness(0, 6) },
                StudioUi.Heading("素材分辨率", 15), block, match, quality
            }
        };
        var options = StudioUi.Panel(new ScrollViewer
        {
            Content = controls, Padding = StudioUi.ScrollClearance,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        });
        // Share the panel's outer padding with the scrollbar, keeping the numeric field wide.
        options.Padding = new Thickness(14, 14, 2, 14);
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,318"), ColumnSpacing = 16 };
        Grid.SetColumn(options, 1);
        body.Children.Add(viewer);
        body.Children.Add(options);
        var actions = StudioUi.Actions(cancel, next);
        actions.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        DockPanel.SetDock(actions, Dock.Right);
        var footer = new DockPanel
        {
            Margin = new Thickness(0, 12, 0, 0), Children =
            {
                actions, new StackPanel { Spacing = 2, Children = { result, scale } }
            }
        };
        DockPanel.SetDock(footer, Dock.Bottom);
        Content = new DockPanel { Margin = new Thickness(18), Children = { footer, body } };
        width.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) Update(); };
        block.IsCheckedChanged += (_, _) => Update();
        ActualThemeVariantChanged += (_, _) => Update();
        Opened += (_, _) => { width.Focus(); width.SelectAll(); };
        Update();

        void SetWidth(int value)
        {
            width.Text = value.ToString(CultureInfo.InvariantCulture);
            width.SelectAll();
        }

        bool TrySize(out PngExportSize size)
        {
            size = default;
            try
            {
                if (!int.TryParse(width.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                    throw new InvalidDataException("请输入大于 0 的整数宽度。");
                size = PngExportSize.Create(snapshot, value);
                result.Text = $"{size.Width} × {size.Height} 像素";
                return true;
            }
            catch (InvalidDataException error)
            {
                result.Text = error.Message switch
                {
                    "PNG output exceeds the 80 million pixel limit." => "导出图片超过 8000 万像素，请减小宽度。",
                    _ when error.Message.StartsWith("PNG width must be between", StringComparison.Ordinal) =>
                        $"导出宽度应为 1 至 {PngExportSize.MaxDimension} 像素。",
                    _ when error.Message.StartsWith("PNG height must be between", StringComparison.Ordinal) =>
                        $"计算后的高度应为 1 至 {PngExportSize.MaxDimension} 像素，请调整宽度。",
                    _ => error.Message
                };
                return false;
            }
        }
        void Update()
        {
            var valid = TrySize(out var selected);
            preview.Output = valid ? selected : null;
            var palette = StudioPalette.For(this);
            result.Foreground = valid ? palette.Text : palette.Error;
            scale.Text = valid
                ? $"画布的 {selected.Scale:P1}   ·   {selected.Width * (double)selected.Height / 1e6:0.##} 百万像素"
                : "只调整导出尺寸，工程保持原样。";
            var advice = valid ? advisor.Assess(selected.Width) : null;
            var warnings = advice?.Warnings ?? [];
            var blocked = block.IsChecked == true && warnings.Count > 0;
            next.IsEnabled = valid && !blocked;
            suggestedWidth = advice?.SuggestedWidth;
            match.Content = $"适配素材宽度  ·  {suggestedWidth} px";
            match.IsVisible = suggestedWidth.HasValue;
            quality.Foreground = blocked ? palette.Error :
                warnings.Count > 0 || advice?.Unknown == true ? palette.Warning : palette.Secondary;
            quality.Text = !valid ? "" : QualityText(warnings, blocked, advice!.Unknown);
        }

        string QualityText(IReadOnlyList<ExportWarning> warnings, bool blocked, bool unknown)
        {
            var unverified = unknown ? "有素材无法读取尺寸，暂不能推荐宽度。" : "";
            if (warnings.Count == 0) return unknown ? unverified : "未发现源图放大提示。";
            return (blocked ? "已按质量策略阻止继续。\n" : "") +
                $"有效分辨率提示 {warnings.Count} 项\n" +
                string.Join("\n", warnings.Select(warning =>
                    $"{(warning.LayerId == Guid.Empty ? "固定背景" : UiText.DisplayLayerName(snapshot.Find(warning.LayerId)))}：{UiText.Translate(warning.Message)}")) +
                (unknown ? "\n" + unverified : "");
        }
    }
}
