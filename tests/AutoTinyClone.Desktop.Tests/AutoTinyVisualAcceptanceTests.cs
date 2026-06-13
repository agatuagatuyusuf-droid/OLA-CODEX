using System.IO;
using System.Xml.Linq;

using AutoTinyClone.Desktop.ViewModels;
using AutoTinyClone.Vision;

namespace AutoTinyClone.Desktop.Tests;

public sealed class AutoTinyVisualAcceptanceTests
{
    [Fact]
    public void MainWindowMatchesAutoTinyStructuralContract()
    {
        XDocument document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "AutoTinyClone.Desktop", "MainWindow.xaml")));
        XElement window = document.Root ?? throw new InvalidOperationException("MainWindow.xaml 缺少根元素。");
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

        Assert.Equal("1080", window.Attribute("Width")?.Value);
        Assert.Equal("730", window.Attribute("Height")?.Value);
        Assert.Equal("AutoTinyClone", window.Attribute("Title")?.Value);

        string xaml = document.ToString(SaveOptions.DisableFormatting);
        Assert.Contains("x:Name=\"ProjectPane\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Width=\"258\"", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"FlowPane\"", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ModeRail\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Width=\"34\"", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ModulePane\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Width=\"222\"", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"BottomStatusBar\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Height=\"25\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("#18202A", xaml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Header=\"参数\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("StatusChip", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindowExposesReferenceToolbarsAndEveryVisibleButtonHasBehavior()
    {
        XDocument document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "AutoTinyClone.Desktop", "MainWindow.xaml")));
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace automation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        string xaml = document.ToString(SaveOptions.DisableFormatting);

        string[] expectedLabels =
        [
            "创建项目", "导入", "导出", "快捷键", "手机连接", "开机启动", "定时任务", "更新",
            "应用库", "教程", "反馈", "运行", "循环", "问AI", "基础模式", "硬件模式", "后台模式",
            "步骤搜索", "撤销", "编辑", "复制", "粘贴", "删除", "上移", "下移", "批量修改", "移动到"
        ];

        foreach (string label in expectedLabels)
        {
            Assert.Contains(label, xaml, StringComparison.Ordinal);
        }

        IEnumerable<XElement> visibleButtons = document.Descendants(presentation + "Button")
            .Where(button => !string.Equals(button.Attribute("Visibility")?.Value, "Collapsed", StringComparison.Ordinal));
        Assert.NotEmpty(visibleButtons);
        Assert.All(visibleButtons, button =>
        {
            bool hasCommand = button.Attributes().Any(attribute => attribute.Name.LocalName == "Command"
                && !string.IsNullOrWhiteSpace(attribute.Value));
            bool hasClick = button.Attributes().Any(attribute => attribute.Name.LocalName == "Click"
                && !string.IsNullOrWhiteSpace(attribute.Value));
            Assert.True(hasCommand || hasClick, $"可见按钮缺少行为：{button}");
        });
    }

    [Fact]
    public void ModuleLibraryDefaultSurfaceMatchesReferenceVisionOrderAndSupportsBackgroundAddGestures()
    {
        var library = new ComponentLibraryViewModel();
        string[] expected =
        [
            "文字识别",
            "查找图片",
            "查找文字",
            "多色找图",
            "验证码",
            "Yolo检测",
            "图片截取",
            "加载图片",
            "获取坐标颜色",
            "获取颜色数量"
        ];

        Assert.Equal("常用视觉", library.SelectedCategory);
        Assert.Equal(expected, library.FilteredComponents.Take(expected.Length).Select(component => component.DisplayName));

        XDocument document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "AutoTinyClone.Desktop", "MainWindow.xaml")));
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XElement moduleList = document.Descendants(presentation + "ListBox")
            .Single(element => element.Attributes().Any(attribute => attribute.Name.LocalName == "Name" && attribute.Value == "ModuleList"));

        Assert.Equal("ModuleList_MouseDoubleClick", moduleList.Attribute("MouseDoubleClick")?.Value);
        Assert.Equal("ModuleList_KeyDown", moduleList.Attribute("KeyDown")?.Value);
    }

    [Fact]
    public void ParameterDialogUsesSchemaDrivenControlsInsteadOfTextOnlyPlaceholders()
    {
        XDocument document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "AutoTinyClone.Desktop", "ParameterDialog.xaml")));
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        string xaml = document.ToString(SaveOptions.DisableFormatting);

        Assert.NotEmpty(document.Descendants(presentation + "ComboBox"));
        Assert.NotEmpty(document.Descendants(presentation + "CheckBox"));
        Assert.Contains("UsesSingleLineText", xaml, StringComparison.Ordinal);
        Assert.Contains("UsesSelect", xaml, StringComparison.Ordinal);
        Assert.Contains("UsesBoolean", xaml, StringComparison.Ordinal);
        Assert.Contains("UsesMultilineEditor", xaml, StringComparison.Ordinal);
        Assert.Contains("UsesPickerButton", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void VisualComparisonEngineProducesDeterministicMetricsAndArtifacts()
    {
        ImageFrame reference = ImageFrame.Solid(4, 3, 255, 255, 255, 255);
        ImageFrame clone = reference.WithPixel(1, 1, 0, 0, 0, 255);

        VisualComparisonResult result = VisualComparisonEngine.Compare(reference, clone, significantChannelDelta: 8);

        Assert.Equal(1d / 12d, result.Metrics.SignificantPixelDifferenceRatio, precision: 6);
        Assert.InRange(result.Metrics.GlobalSsim, 0, 1);
        Assert.Equal(8, result.SideBySide.Width);
        Assert.Equal(3, result.SideBySide.Height);
        Assert.Equal(4, result.Overlay.Width);
        Assert.Equal(4, result.Heatmap.Width);
        Assert.NotEqual(reference.Pixels, result.Heatmap.Pixels);
    }

    [Fact]
    public void VisualThresholdsRejectMeaningfulDifference()
    {
        ImageFrame reference = ImageFrame.Solid(10, 10, 255, 255, 255, 255);
        ImageFrame clone = ImageFrame.Solid(10, 10, 0, 0, 0, 255);

        VisualComparisonResult result = VisualComparisonEngine.Compare(reference, clone, significantChannelDelta: 8);
        VisualGateDecision decision = VisualThresholds.AutoTinyStrict.Evaluate(result.Metrics);

        Assert.False(decision.Passed);
        Assert.Contains(decision.Failures, failure => failure.Contains("SSIM", StringComparison.Ordinal));
        Assert.Contains(decision.Failures, failure => failure.Contains("显著像素差异", StringComparison.Ordinal));
    }

    [Fact]
    public void AutoTinyRegionComparisonReportsNamedRegionsAndAlignedSeparators()
    {
        ImageFrame reference = ImageFrame.Solid(1080, 730, 255, 255, 255, 255);
        ImageFrame clone = reference;

        AutoTinyVisualMetrics metrics = AutoTinyVisualAnalyzer.Analyze(reference, clone);

        Assert.Equal(1, metrics.Regions["左侧项目区"].GlobalSsim);
        Assert.Equal(1, metrics.Regions["中间流程区"].GlobalSsim);
        Assert.Equal(1, metrics.Regions["竖向模式栏"].GlobalSsim);
        Assert.Equal(1, metrics.Regions["右侧模块库"].GlobalSsim);
        Assert.Equal(0, metrics.MaximumBoundaryOffset);
        Assert.Equal(1, metrics.MainSeparatorOverlap);
    }

    private static string FindRepositoryFile(string relativePath, [System.Runtime.CompilerServices.CallerFilePath] string sourceFilePath = "")
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(sourceFilePath) ?? AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException($"未找到仓库文件：{relativePath}");
    }
}