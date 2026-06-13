using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;

using AutoTinyClone.Automation;
using AutoTinyClone.Core;
using AutoTinyClone.Desktop.ViewModels;
using AutoTinyClone.Service;
using AutoTinyClone.Service.Contracts;

namespace AutoTinyClone.Desktop.Tests;

public sealed class DesktopProductShellTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"autotinyclone-desktop-{Guid.NewGuid():N}");

    [Fact]
    public void OpenProjectLoadsAutoflowJsonIntoExplorerEditorAndParameters()
    {
        string path = WritePackage(CreatePackage("invoice-flow", "Invoice approval", "2.5"));
        var viewModel = new MainWindowViewModel();

        viewModel.OpenProject(path);

        Assert.Equal("Invoice approval", viewModel.CurrentProjectName);
        Assert.Equal(path, viewModel.CurrentFilePath);
        Assert.False(viewModel.IsDirty);
        Assert.Contains(viewModel.ProjectExplorer.Nodes, node => node.Name == "Invoice approval");
        Assert.Contains(viewModel.FlowEditor.Nodes, node => node.Title == "Load orders");
        Assert.Equal("Load orders", viewModel.ParameterInspector.SelectedComponentName);
        Assert.Equal("2.5", GetField(viewModel, "retryDelaySeconds").DraftValue);
        Assert.True(viewModel.PreviewCommand.CanExecute(null));
    }

    [Fact]
    public void MinimalSampleOpensInDesktopAndShowsPreviewableParameters()
    {
        string path = FindRepositoryFile(Path.Combine("samples", "minimal.autoflow.json"));
        AutoflowPackage package = PackageJsonSerializer.Deserialize(File.ReadAllText(path));

        Assert.Empty(PackageValidator.Validate(package));

        var viewModel = new MainWindowViewModel();
        viewModel.OpenProject(path);

        Assert.Equal("Minimal Sample", viewModel.CurrentProjectName);
        Assert.Contains(viewModel.FlowEditor.Nodes, node => node.Title == "Write preview log");
        Assert.Equal("Write preview log", viewModel.ParameterInspector.SelectedComponentName);
        Assert.Equal("Hello from AutoTinyClone", GetField(viewModel, "message").DraftValue);
        Assert.True(viewModel.PreviewCommand.CanExecute(null));
    }

    [Fact]
    public void SaveProjectWritesEditedAutoflowJsonToDisk()
    {
        string path = WritePackage(CreatePackage("invoice-flow", "Invoice approval", "2.5"));
        string targetPath = Path.Combine(_root, "edited.autoflow.json");
        var viewModel = new MainWindowViewModel();
        viewModel.OpenProject(path);

        GetField(viewModel, "retryDelaySeconds").DraftValue = "4.25";
        viewModel.SaveProject(targetPath);

        AutoflowPackage saved = PackageJsonSerializer.Deserialize(File.ReadAllText(targetPath));
        JsonElement retryDelay = saved.Nodes
            .Single(node => node.NodeId == "flow")
            .Steps.Single(step => step.StepId == "load")
            .Action!.Parameters["retryDelaySeconds"];

        Assert.Equal(targetPath, viewModel.CurrentFilePath);
        Assert.False(viewModel.IsDirty);
        Assert.Equal(4.25m, retryDelay.GetDecimal());
    }

    [Fact]
    public void PreviewUsesCurrentAutoflowPackageIncludingUnselectedAndDisabledSteps()
    {
        string path = WritePackage(CreateMultiStepPackage());
        var facade = new RecordingPackageFacadeClient();
        var viewModel = new MainWindowViewModel(facade);
        viewModel.OpenProject(path);

        GetField(viewModel, "retryDelaySeconds").DraftValue = "4.25";

        viewModel.PreviewCommand.Execute(null);
        viewModel.ValidatePlanCommand.Execute(null);
        viewModel.ApproveCommand.Execute(null);
        viewModel.RunCommand.Execute(null);

        DesktopPackageSnapshot snapshot = Assert.IsType<DesktopPackageSnapshot>(facade.PreviewSnapshot);
        ProjectNode flow = snapshot.Package.Nodes.Single(node => node.NodeId == "flow");
        Assert.Equal(["load", "archive"], flow.Steps.Select(step => step.StepId ?? string.Empty).ToArray());
        Assert.Equal(4.25m, flow.Steps.Single(step => step.StepId == "load").Action!.Parameters["retryDelaySeconds"].GetDecimal());
        Assert.Equal("invoices/archive", flow.Steps.Single(step => step.StepId == "archive").Action!.Parameters["folder"].GetString());
        Assert.False(flow.Steps.Single(step => step.StepId == "archive").ExtensionData["enabled"].GetBoolean());
        Assert.Equal(facade.FullPackageHash, viewModel.LastPlanHash);
        Assert.Equal(facade.FullPackageHash, facade.ValidatedPlanHash);
        Assert.Equal(facade.FullPackageHash, facade.ApprovedPlanHash);
        Assert.Equal(facade.FullPackageHash, facade.RunPlanHash);
    }

    [Fact]
    public void ProjectTreeStepSelectionSwitchesFlowEditorAndParameters()
    {
        string path = WritePackage(CreateMultiStepPackage());
        var viewModel = new MainWindowViewModel(new RecordingPackageFacadeClient());
        viewModel.OpenProject(path);

        ProjectNodeViewModel archiveNode = Flatten(viewModel.ProjectExplorer.Nodes)
            .Single(node => node.StepId == "archive");

        viewModel.ProjectExplorer.SelectedNode = archiveNode;

        Assert.Equal("archive", viewModel.FlowEditor.SelectedNode?.StepId);
        Assert.Equal("Archive invoice", viewModel.ParameterInspector.SelectedComponentName);
        Assert.Equal("invoices/archive", GetField(viewModel, "folder").DraftValue);
    }

    [Fact]
    public void CommandsReflectPlanApprovalAndDirtyState()
    {
        var viewModel = new MainWindowViewModel();
        AddHighRiskFileWriteStep(viewModel);

        Assert.False(viewModel.ValidatePlanCommand.CanExecute(null));
        Assert.False(viewModel.RunCommand.CanExecute(null));

        viewModel.PreviewCommand.Execute(null);
        Assert.True(viewModel.ValidatePlanCommand.CanExecute(null));
        Assert.False(viewModel.RunCommand.CanExecute(null));

        viewModel.ValidatePlanCommand.Execute(null);
        Assert.True(viewModel.ApproveCommand.CanExecute(null));
        Assert.False(viewModel.RunCommand.CanExecute(null));

        viewModel.ApproveCommand.Execute(null);
        Assert.True(viewModel.RunCommand.CanExecute(null));

        viewModel.FlowEditor.SelectedNode = viewModel.FlowEditor.EditableNodes.Single(node => node.StepId == "log");
        GetField(viewModel, "message").DraftValue = "默认流程已被用户修改";

        Assert.True(viewModel.IsDirty);
        Assert.Empty(viewModel.LastPlanId);
        Assert.Empty(viewModel.LastPlanHash);
        Assert.False(viewModel.ValidatePlanCommand.CanExecute(null));
        Assert.False(viewModel.RunCommand.CanExecute(null));
    }

    [Fact]
    public void DefaultShellUsesServiceBackedFacadeNotPreviewOnlySimulator()
    {
        var viewModel = new MainWindowViewModel();

        Assert.Contains("服务门面已就绪", viewModel.FacadeStatusText, StringComparison.Ordinal);
        Assert.DoesNotContain("preview-only", viewModel.FacadeStatusText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(viewModel.RunConsole.Variables, value => value == "运行模式 = 服务后端");
    }

    [Fact]
    public void DesktopShellChromeUsesChineseLabelsAndVisionEulerTab()
    {
        string xaml = File.ReadAllText(FindRepositoryFile(Path.Combine("src", "AutoTinyClone.Desktop", "MainWindow.xaml")));

        Assert.Contains("Title=\"AutoTinyClone\"", xaml, StringComparison.Ordinal);
        Assert.Contains("创建项目", xaml, StringComparison.Ordinal);
        Assert.Contains("导入", xaml, StringComparison.Ordinal);
        Assert.Contains("导出", xaml, StringComparison.Ordinal);
        Assert.Contains("运行", xaml, StringComparison.Ordinal);
        Assert.Contains("后台模式", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ModulePane\"", xaml, StringComparison.Ordinal);
        Assert.Contains("OlaRuntimeStatusText", xaml, StringComparison.Ordinal);
        Assert.Contains("Header=\"运行日志\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Header=\"证据\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void DesktopBuilderSurfaceExposesComponentLibraryAsFirstClassPanel()
    {
        string xaml = File.ReadAllText(FindRepositoryFile(Path.Combine("src", "AutoTinyClone.Desktop", "MainWindow.xaml")));

        Assert.Contains("x:Name=\"ModulePane\"", xaml, StringComparison.Ordinal);
        Assert.Contains("ItemsSource=\"{Binding ComponentLibrary.FilteredComponents}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Command=\"{Binding DataContext.AddComponentCommand", xaml, StringComparison.Ordinal);
        Assert.Contains("CommandParameter=\"{Binding}\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Content=\"添加\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void DesktopExecutableFirstScreenExposesVisibleBuilderControls()
    {
        string exePath = Path.Combine(AppContext.BaseDirectory, "AutoTinyClone.Desktop.exe");
        Assert.True(File.Exists(exePath), $"未找到桌面可执行文件：{exePath}");

        using Process process = Process.Start(new ProcessStartInfo(exePath)
        {
            WorkingDirectory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory,
            UseShellExecute = false
        }) ?? throw new InvalidOperationException("桌面进程启动失败。");

        try
        {
            AutomationElement window = WaitForMainWindow(process);

            Assert.NotNull(FindByName(window, "项目管理"));
            Assert.NotNull(FindByName(window, "搜索欧拉函数和组件"));
            Assert.NotNull(FindByName(window, "编辑"));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.CloseMainWindow();
                if (!process.WaitForExit(2_000) && !process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
        }
    }

    [Fact]
    public void DesktopShellExposesBackgroundSafeModuleAutomationIds()
    {
        string xaml = File.ReadAllText(FindRepositoryFile(Path.Combine("src", "AutoTinyClone.Desktop", "MainWindow.xaml")));

        Assert.Contains("AutomationProperties.AutomationId=\"ModuleSearchBox\"", xaml, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.AutomationId=\"{Binding ComponentId}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("MouseDoubleClick=\"ModuleList_MouseDoubleClick\"", xaml, StringComparison.Ordinal);
        Assert.Contains("KeyDown=\"ModuleList_KeyDown\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void DesktopExecutableUiaCanBuildEditSaveReopenAndRunUnavailableOlaWorkflow()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("AUTOTINYCLONE_RUN_UIA"), "1", StringComparison.Ordinal))
        {
            return;
        }

        string exePath = Path.Combine(AppContext.BaseDirectory, "AutoTinyClone.Desktop.exe");
        string projectPath = Path.Combine(_root, "uia-bind-window.autoflow.json");
        Assert.True(File.Exists(exePath), $"未找到桌面可执行文件：{exePath}");

        var startInfo = new ProcessStartInfo(exePath)
        {
            WorkingDirectory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory,
            UseShellExecute = false
        };
        startInfo.Environment["AUTOTINYCLONE_ACCEPTANCE_SAVE_PATH"] = projectPath;
        startInfo.Environment["AUTOTINYCLONE_ACCEPTANCE_OPEN_PATH"] = projectPath;

        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("桌面进程启动失败。");
        try
        {
            AutomationElement window = WaitForMainWindow(process);
            var probe = new Win32DesktopInteractionProbe();
            DesktopInteractionSnapshot before = probe.Capture();
            AutomationElement moduleSearch = WaitForElementByAutomationId(window, "ModuleSearchBox", ControlType.Edit);

            Invoke(WaitForElementByAutomationId(window, "NewProjectButton", ControlType.Button));
            SetValue(moduleSearch, "BindWindow");
            Invoke(WaitForElementByAutomationId(window, "ola-bind-window", ControlType.Button));
            Invoke(WaitForElementByAutomationId(window, "EditStepButton", ControlType.Button));

            AutomationElement dialog = WaitForTopLevelWindow(process, "参数编辑");
            SetValue(WaitForValueElementByAutomationId(dialog, "hwnd"), "12345");
            SetValue(WaitForValueElementByAutomationId(dialog, "mode"), "1");
            SetValue(WaitForValueElementByAutomationId(dialog, "output"), "bindResult");
            Invoke(WaitForElementByAutomationId(dialog, "ApplyParameterButton", ControlType.Button));
            window = WaitForMainWindow(process);

            Invoke(WaitForElementByAutomationId(window, "SaveProjectButton", ControlType.Button));
            WaitUntil(() => File.Exists(projectPath), "等待 UIA 保存流程文件超时。");

            AutoflowPackage saved = PackageJsonSerializer.Deserialize(File.ReadAllText(projectPath));
            FlowStep bindWindow = saved.Nodes.SelectMany(node => node.Steps)
                .Single(step => step.Action?.ExtensionData["component"].GetString() == "ola-bind-window");
            Assert.Equal(12345, bindWindow.Action!.Parameters["hwnd"].GetInt32());
            Assert.Equal(1, bindWindow.Action.Parameters["mode"].GetInt32());
            Assert.Equal("bindResult", bindWindow.Action.Parameters["output"].GetString());

            window = WaitForMainWindow(process);
            Invoke(WaitForElementByAutomationId(window, "NewProjectButton", ControlType.Button));
            Invoke(WaitForElementByAutomationId(window, "ImportProjectButton", ControlType.Button));
            window = WaitForMainWindow(process);
            Assert.NotNull(WaitForElementByName(window, "绑定窗口"));

            AutomationElement previewButton = WaitForElementByAutomationId(window, "PreviewPlanButton", ControlType.Button);
            AutomationElement validateButton = WaitForElementByAutomationId(window, "ValidatePlanButton", ControlType.Button);
            AutomationElement approveButton = WaitForElementByAutomationId(window, "ApprovePlanButton", ControlType.Button);
            AutomationElement runButton = WaitForElementByAutomationId(window, "RunPlanButton", ControlType.Button);

            Invoke(previewButton);
            WaitUntil(() => validateButton.Current.IsEnabled, "预览后校验按钮未启用。");
            Invoke(validateButton);
            WaitUntil(() => approveButton.Current.IsEnabled, "校验后审批按钮未启用。");
            Invoke(approveButton);
            WaitUntil(() => runButton.Current.IsEnabled, "审批后运行按钮未启用。");
            Invoke(runButton);
            Assert.NotNull(WaitForElementByName(window, "欧拉运行时：未配置（未配置官方欧拉 DLL/COM）"));
            Assert.NotNull(WaitForElementByName(window, "证据"));

            DesktopInteractionSnapshot afterAction = probe.Capture();
            AssertCursorStable(before, afterAction);
            Assert.True(probe.RestoreForegroundWindow(before.ForegroundWindow));
            DesktopInteractionSnapshot afterRestore = probe.Capture();
            Assert.Equal(before.ForegroundWindow, afterRestore.ForegroundWindow);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.CloseMainWindow();
                if (!process.WaitForExit(2_000) && !process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
        }
    }

    [Fact]
    public void DesktopShellExposesExplicitPreviewValidateApproveAndRunActions()
    {
        string xaml = File.ReadAllText(FindRepositoryFile(Path.Combine("src", "AutoTinyClone.Desktop", "MainWindow.xaml")));

        Assert.Contains("AutomationProperties.Name=\"预览计划\"", xaml, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.Name=\"校验计划\"", xaml, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.Name=\"审批计划\"", xaml, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.Name=\"运行计划\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void DesktopExposesChineseVisionEulerCapabilitySurface()
    {
        var viewModel = new MainWindowViewModel();

        Assert.Contains("服务", viewModel.StatusText, StringComparison.Ordinal);
        Assert.Contains("服务", viewModel.FacadeStatusText, StringComparison.Ordinal);
        Assert.Contains(viewModel.RunConsole.Variables, value => value.Contains("运行模式 = 服务后端", StringComparison.Ordinal));

        var capabilityNames = viewModel.VisionCapabilities.Select(item => item.Name).ToArray();
        Assert.Contains("欧拉窗口插件", capabilityNames);
        Assert.Contains("后台窗口绑定", capabilityNames);
        Assert.Contains("截图识别", capabilityNames);
        Assert.Contains("OCR 识字", capabilityNames);
        Assert.Contains("找图点击", capabilityNames);
        Assert.Contains("颜色识别", capabilityNames);
        Assert.All(viewModel.VisionCapabilities, item => Assert.Contains("需审批", item.SafetyNote, StringComparison.Ordinal));
    }

    [Fact]
    public void BuilderAddsComponentFromLibraryEditsParametersAndSavesAutoflowJson()
    {
        string targetPath = Path.Combine(_root, "built.autoflow.json");
        var viewModel = new MainWindowViewModel(new RecordingPackageFacadeClient());
        ComponentTemplateViewModel logTemplate = viewModel.ComponentLibrary.Components.Single(component => component.ComponentId == "log");

        viewModel.ComponentLibrary.SelectedComponent = viewModel.ComponentLibrary.Components.Single(component => component.ComponentId == "delay");
        Assert.True(viewModel.AddComponentCommand.CanExecute(logTemplate));

        viewModel.AddComponentCommand.Execute(logTemplate);
        Assert.Equal("记录日志", viewModel.FlowEditor.SelectedNode?.Title);
        Assert.Equal("消息内容", GetField(viewModel, "message").DisplayName);
        string builtStepId = viewModel.FlowEditor.SelectedNode!.StepId!;
        Assert.Contains(Flatten(viewModel.ProjectExplorer.Nodes), node => node.StepId == builtStepId && node.Name == "记录日志");

        GetField(viewModel, "message").DraftValue = "从组件库搭建的自动化";
        viewModel.SaveProject(targetPath);

        AutoflowPackage saved = PackageJsonSerializer.Deserialize(File.ReadAllText(targetPath));
        ProjectNode flow = saved.Nodes.Single(node => node.NodeId == "flow");
        FlowStep builtStep = flow.Steps.Single(step => step.StepId == builtStepId);

        Assert.Equal("记录日志", builtStep.Name);
        Assert.Equal("AutoTinyClone.Components.Log", builtStep.Action?.ClassName);
        Assert.Equal("log", builtStep.Action?.ExtensionData["component"].GetString());
        Assert.Equal("从组件库搭建的自动化", builtStep.Action?.Parameters["message"].GetString());
        Assert.Empty(PackageValidator.Validate(saved));
    }

    [Fact]
    public void ComponentLibrarySearchFiltersByChineseNameAndComponentId()
    {
        var library = new ComponentLibraryViewModel();

        library.SearchText = "欧拉";

        Assert.Contains(library.FilteredComponents, component => component.ComponentId == "euler-window-plugin");
        Assert.All(library.FilteredComponents, component => Assert.Contains("欧拉", $"{component.DisplayName} {component.Category} {component.SearchText}", StringComparison.Ordinal));

        library.SearchText = "file-write";

        Assert.Single(library.FilteredComponents);
        Assert.Equal("file-write", library.FilteredComponents[0].ComponentId);
    }

    [Fact]
    public void ComponentLibraryExposesNativeOlaAndAutoTinyCapabilitiesWithSearchableChineseNames()
    {
        var library = new ComponentLibraryViewModel();

        Assert.True(library.Components.Count(component => component.ComponentId.StartsWith("ola-", StringComparison.Ordinal)) >= 850);
        Assert.Contains(library.Components, component => component.ComponentId == "ola-bind-window" && component.DisplayName == "绑定窗口");
        Assert.Contains(library.Components, component => component.ComponentId == "autotiny-selenium" && component.DisplayName == "Selenium");

        library.SearchText = "BindWindow";
        Assert.Contains(library.FilteredComponents, component => component.ComponentId == "ola-bind-window");

        library.SearchText = "识字";
        Assert.Contains(library.FilteredComponents, component => component.ComponentId == "ola-ocr");

        library.SearchText = "Selenium";
        Assert.Contains(library.FilteredComponents, component => component.ComponentId == "autotiny-selenium");
    }

    [Fact]
    public void AddingOlaComponentCreatesSchemaDrivenParameterControls()
    {
        var viewModel = new MainWindowViewModel(new RecordingPackageFacadeClient());
        ComponentTemplateViewModel bindWindow = viewModel.ComponentLibrary.Components.Single(component => component.ComponentId == "ola-bind-window");

        viewModel.AddComponentCommand.Execute(bindWindow);

        Assert.Equal("绑定窗口", viewModel.FlowEditor.SelectedNode?.Title);
        Assert.Equal(ParameterFieldKind.Window, GetField(viewModel, "hwnd").Kind);
        Assert.Equal(ParameterFieldKind.Select, GetField(viewModel, "display").Kind);
        Assert.Contains("dx", GetField(viewModel, "display").Options);
        Assert.Equal(ParameterFieldKind.Select, GetField(viewModel, "mouse").Kind);
        Assert.Equal(ParameterFieldKind.Select, GetField(viewModel, "keyboard").Kind);
        Assert.Equal(ParameterFieldKind.Number, GetField(viewModel, "mode").Kind);
        Assert.Equal(ParameterFieldKind.Variable, GetField(viewModel, "output").Kind);
    }

    [Fact]
    public void DesktopStatusBarReportsOlaAutoTinyAndBackgroundInputState()
    {
        var viewModel = new MainWindowViewModel(new RecordingPackageFacadeClient());

        Assert.Contains("欧拉运行时", viewModel.OlaRuntimeStatusText, StringComparison.Ordinal);
        Assert.Contains("欧拉函数", viewModel.OlaCatalogStatusText, StringComparison.Ordinal);
        Assert.Contains("兼容能力", viewModel.AutoTinyStatusText, StringComparison.Ordinal);
        Assert.Contains("禁止抢鼠标", viewModel.BackgroundInputStatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void ServiceBackedDesktopFacadeReadsOlaRuntimeConfigurationFromEnvironment()
    {
        string? previousEnable = Environment.GetEnvironmentVariable("Ola__EnableRealRuntime");
        string? previousDll = Environment.GetEnvironmentVariable("Ola__DllPath");
        try
        {
            Environment.SetEnvironmentVariable("Ola__EnableRealRuntime", "true");
            Environment.SetEnvironmentVariable("Ola__DllPath", @"C:\missing\official-ola.dll");

            var client = new ServiceBackedDesktopFacadeClient();
            DesktopIntegrationStatus status = client.GetIntegrationStatus();

            Assert.Equal("RealDll", status.OlaProvider);
            Assert.Contains("未找到欧拉 DLL", status.OlaMessage, StringComparison.Ordinal);
            Assert.Equal(@"C:\missing\official-ola.dll", status.OlaRuntimePath);
        }
        finally
        {
            Environment.SetEnvironmentVariable("Ola__EnableRealRuntime", previousEnable);
            Environment.SetEnvironmentVariable("Ola__DllPath", previousDll);
        }
    }

    [Fact]
    public void ComponentLibraryCategoryFilterNarrowsVisibleComponents()
    {
        var library = new ComponentLibraryViewModel();

        library.SelectedCategory = "文件";

        Assert.Contains(library.FilteredComponents, component => component.ComponentId == "file-write");
        Assert.All(library.FilteredComponents, component => Assert.Equal("文件", component.Category));

        library.SelectedCategory = "全部";

        Assert.Contains(library.FilteredComponents, component => component.ComponentId == "log");
        Assert.Contains(library.FilteredComponents, component => component.ComponentId == "file-write");
    }

    [Fact]
    public void BuilderCanReorderAndDeleteEditableSteps()
    {
        var viewModel = new MainWindowViewModel(new RecordingPackageFacadeClient());
        ComponentTemplateViewModel delayTemplate = viewModel.ComponentLibrary.Components.Single(component => component.ComponentId == "delay");
        ComponentTemplateViewModel logTemplate = viewModel.ComponentLibrary.Components.Single(component => component.ComponentId == "log");

        viewModel.ComponentLibrary.SelectedComponent = delayTemplate;
        viewModel.AddComponentCommand.Execute(null);
        string delayStepId = viewModel.FlowEditor.SelectedNode!.StepId!;

        viewModel.ComponentLibrary.SelectedComponent = logTemplate;
        viewModel.AddComponentCommand.Execute(null);
        string logStepId = viewModel.FlowEditor.SelectedNode!.StepId!;
        FlowNodeViewModel logNode = viewModel.FlowEditor.SelectedNode;

        viewModel.FlowEditor.SelectedNode = viewModel.FlowEditor.EditableNodes.First(node => node.StepId == "log");
        Assert.True(viewModel.MoveStepUpCommand.CanExecute(logNode));
        viewModel.MoveStepUpCommand.Execute(logNode);
        Assert.Equal(["log", logStepId, delayStepId], viewModel.FlowEditor.EditableNodes.Select(node => node.StepId ?? string.Empty).ToArray());
        Assert.Equal(["log", logStepId, delayStepId], StepTreeIds(viewModel).ToArray());

        viewModel.FlowEditor.SelectedNode = viewModel.FlowEditor.EditableNodes.First(node => node.StepId == "log");
        Assert.True(viewModel.MoveStepDownCommand.CanExecute(logNode));
        viewModel.MoveStepDownCommand.Execute(logNode);
        Assert.Equal(["log", delayStepId, logStepId], viewModel.FlowEditor.EditableNodes.Select(node => node.StepId ?? string.Empty).ToArray());
        Assert.Equal(["log", delayStepId, logStepId], StepTreeIds(viewModel).ToArray());

        viewModel.FlowEditor.SelectedNode = viewModel.FlowEditor.EditableNodes.First(node => node.StepId == "log");
        Assert.True(viewModel.RemoveStepCommand.CanExecute(logNode));
        viewModel.RemoveStepCommand.Execute(logNode);
        Assert.DoesNotContain(viewModel.FlowEditor.EditableNodes, node => node.StepId == logStepId);
        Assert.DoesNotContain(StepTreeIds(viewModel), stepId => stepId == logStepId);
        Assert.Equal(delayStepId, viewModel.FlowEditor.SelectedNode?.StepId);
        Assert.True(viewModel.IsDirty);
    }

    [Fact]
    public void BuilderCanInsertSelectedComponentBeforeAndAfterSpecificStep()
    {
        var viewModel = new MainWindowViewModel(new RecordingPackageFacadeClient());
        ComponentTemplateViewModel logTemplate = viewModel.ComponentLibrary.Components.Single(component => component.ComponentId == "log");
        ComponentTemplateViewModel delayTemplate = viewModel.ComponentLibrary.Components.Single(component => component.ComponentId == "delay");
        FlowNodeViewModel defaultLog = viewModel.FlowEditor.EditableNodes.Single(node => node.StepId == "log");

        viewModel.ComponentLibrary.SelectedComponent = logTemplate;
        Assert.True(viewModel.InsertComponentBeforeCommand.CanExecute(defaultLog));
        viewModel.InsertComponentBeforeCommand.Execute(defaultLog);
        string insertedLogStepId = viewModel.FlowEditor.SelectedNode!.StepId!;

        viewModel.ComponentLibrary.SelectedComponent = delayTemplate;
        Assert.True(viewModel.InsertComponentAfterCommand.CanExecute(defaultLog));
        viewModel.InsertComponentAfterCommand.Execute(defaultLog);
        string insertedDelayStepId = viewModel.FlowEditor.SelectedNode!.StepId!;

        Assert.Equal(
            [insertedLogStepId, "log", insertedDelayStepId],
            viewModel.FlowEditor.EditableNodes.Select(node => node.StepId ?? string.Empty).ToArray());
        Assert.Equal(
            [insertedLogStepId, "log", insertedDelayStepId],
            StepTreeIds(viewModel).ToArray());
    }

    [Fact]
    public void BuilderPreservesSchemaParameterTypesWhenSaving()
    {
        string targetPath = Path.Combine(_root, "typed-parameters.autoflow.json");
        var viewModel = new MainWindowViewModel(new RecordingPackageFacadeClient());
        ComponentTemplateViewModel ifTemplate = viewModel.ComponentLibrary.Components.Single(component => component.ComponentId == "if");
        ComponentTemplateViewModel tableLoopTemplate = viewModel.ComponentLibrary.Components.Single(component => component.ComponentId == "table-loop");

        viewModel.ComponentLibrary.SelectedComponent = ifTemplate;
        viewModel.AddComponentCommand.Execute(null);
        string ifStepId = viewModel.FlowEditor.SelectedNode!.StepId!;

        viewModel.ComponentLibrary.SelectedComponent = tableLoopTemplate;
        viewModel.AddComponentCommand.Execute(null);
        string tableLoopStepId = viewModel.FlowEditor.SelectedNode!.StepId!;

        viewModel.SaveProject(targetPath);

        AutoflowPackage saved = PackageJsonSerializer.Deserialize(File.ReadAllText(targetPath));
        ProjectNode flow = saved.Nodes.Single(node => node.NodeId == "flow");
        FlowStep conditionStep = flow.Steps.Single(step => step.StepId == ifStepId);
        FlowStep tableLoopStep = flow.Steps.Single(step => step.StepId == tableLoopStepId);

        Assert.Equal(JsonValueKind.True, conditionStep.Action!.Parameters["condition"].ValueKind);
        Assert.Equal(JsonValueKind.Array, tableLoopStep.Action!.Parameters["rows"].ValueKind);
    }

    [Fact]
    public void BuilderCanPreviewZeroParameterComponent()
    {
        var viewModel = new MainWindowViewModel(new RecordingPackageFacadeClient());
        ComponentTemplateViewModel stopFlowTemplate = viewModel.ComponentLibrary.Components.Single(component => component.ComponentId == "stop-flow");

        viewModel.ComponentLibrary.SelectedComponent = stopFlowTemplate;
        viewModel.AddComponentCommand.Execute(null);

        Assert.Empty(viewModel.ParameterInspector.Fields);
        Assert.True(viewModel.PreviewCommand.CanExecute(null));

        viewModel.PreviewCommand.Execute(null);

        Assert.Equal("recorded-plan", viewModel.LastPlanId);
    }

    [Fact]
    public void SimulatorFacadeWordingIsInternalAndDoesNotUsePreviewOnlyLabel()
    {
        var simulator = new DesktopSimulatorFacadeClient();

        DesktopFacadeResponse status = simulator.GetStatus();

        Assert.Contains("内部桌面模拟器", status.Message, StringComparison.Ordinal);
        Assert.Contains("真实运行驱动未连接", status.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("preview-only", status.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ApprovalCardShowsPlanRiskAndPendingActions()
    {
        var viewModel = new MainWindowViewModel();
        AddHighRiskFileWriteStep(viewModel);

        viewModel.PreviewCommand.Execute(null);

        ApprovalPreviewRequestViewModel request = Assert.IsType<ApprovalPreviewRequestViewModel>(
            viewModel.ApprovalPreview.CurrentRequest);

        Assert.Equal(viewModel.LastPlanId, request.PlanId);
        Assert.Equal(viewModel.LastPlanHash, request.PlanHash);
        Assert.Equal("High", request.RiskLevel);
        Assert.Contains(request.RiskItems, item => item.Id == "automation.execute");
        Assert.Contains(request.PendingActions, action => action.Contains("核对计划", StringComparison.Ordinal));
    }

    [Fact]
    public void RunCompletionShowsEvidencePathTimeHashAndResult()
    {
        var viewModel = new MainWindowViewModel();
        viewModel.PreviewCommand.Execute(null);
        viewModel.ValidatePlanCommand.Execute(null);
        viewModel.ApproveCommand.Execute(null);

        viewModel.RunCommand.Execute(null);

        Assert.Equal("completed", viewModel.OperationState);
        Assert.NotNull(viewModel.LastRunResult);
        Assert.Equal(viewModel.LastRunId, viewModel.LastRunResult.RunId);
        Assert.NotEqual(default, viewModel.LastRunResult.StartedAt);
        Assert.NotEqual(default, viewModel.LastRunResult.FinishedAt);
        Assert.Contains(viewModel.LastRunResult.Evidence, evidence => evidence.Path.StartsWith("logs/", StringComparison.Ordinal));
        Assert.Contains(viewModel.LastRunResult.Evidence, evidence => evidence.Hash.StartsWith("sha256:", StringComparison.Ordinal));
        Assert.Contains(viewModel.EvidenceTimeline.Events, entry => entry.Title.Contains("logs/", StringComparison.Ordinal));
        Assert.Contains(viewModel.RunConsole.Entries, entry => entry.Message.Contains("完成", StringComparison.Ordinal));
    }

    [Fact]
    public void RunFailureShowsErrorAndFailedEvidence()
    {
        var viewModel = new MainWindowViewModel(new FailingRunFacadeClient());
        viewModel.PreviewCommand.Execute(null);
        viewModel.ValidatePlanCommand.Execute(null);
        viewModel.ApproveCommand.Execute(null);

        viewModel.RunCommand.Execute(null);

        Assert.Equal("failed", viewModel.OperationState);
        Assert.NotNull(viewModel.LastRunResult);
        Assert.Equal("真实运行驱动已断开。", viewModel.LastRunResult.ErrorMessage);
        Assert.Contains(viewModel.RunConsole.Errors, error => error.Contains("真实运行驱动", StringComparison.Ordinal));
        Assert.Contains(viewModel.EvidenceTimeline.Events, entry => entry.State == "失败");
    }

    [Fact]
    public void ServiceBackedRunFailureUsesRunEventReasonAndFailureEvidence()
    {
        var facade = new ServiceRunFailureFacade();
        var client = new ServiceBackedDesktopFacadeClient(facade);
        var snapshot = new DesktopPackageSnapshot("Failure package", CreateMultiStepPackage());
        DesktopFacadeResponse preview = client.Preview(snapshot);

        DesktopFacadeResponse response = client.QueueRun(preview.PlanId!, preview.PlanHash!);

        Assert.Equal("failed", response.Status);
        Assert.NotNull(response.RunResult);
        Assert.Equal("点击选择器 '#submit' 未找到。", response.RunResult.ErrorMessage);
        Assert.Contains(response.Evidence, item => item.Contains("failures/run-failed.txt", StringComparison.Ordinal));
        Assert.DoesNotContain("Service runtime reported a failed run.", response.RunResult.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ServiceBackedPreviewUsesRealBuilderComponentsInsteadOfSummaryActions()
    {
        var facade = new CapturingServiceFacade();
        var client = new ServiceBackedDesktopFacadeClient(facade);
        AutoflowPackage package = CreateRuntimeComponentPackage(includeDisabledManifestStep: true);

        client.Preview(new DesktopPackageSnapshot("Runtime components", package));

        JsonElement flow = facade.LastPreviewRequest!.Flow;
        JsonElement[] invocations = flow.GetProperty("invocations").EnumerateArray().ToArray();

        Assert.Equal("runtime-component-flow", flow.GetProperty("package").GetProperty("packageId").GetString());
        Assert.Equal(["log", "delay", "color-detect"], invocations.Select(invocation => invocation.GetProperty("name").GetString() ?? string.Empty).ToArray());
        Assert.DoesNotContain(invocations, invocation => invocation.GetProperty("name").GetString() == "file-write");
        Assert.Equal("真实日志", invocations[0].GetProperty("parameters").GetProperty("message").GetString());
        Assert.Equal(250, invocations[1].GetProperty("parameters").GetProperty("milliseconds").GetInt32());
        Assert.True(invocations[2].GetProperty("disabled").GetBoolean());
    }

    [Fact]
    public void ServiceBackedSavePersistsDesktopPackageThroughServiceRepository()
    {
        var facade = new CapturingServiceFacade();
        var client = new ServiceBackedDesktopFacadeClient(facade);
        AutoflowPackage package = CreateRuntimeComponentPackage(includeDisabledManifestStep: false);

        DesktopFacadeResponse response = client.Save(new DesktopPackageSnapshot("Runtime components", package));

        Assert.Equal("saved", response.Status);
        Assert.NotNull(facade.SavedPackage);
        Assert.Equal("runtime-component-flow", facade.SavedPackage.PackageId);
        Assert.Equal("记录日志", facade.SavedPackage.Nodes.Single(node => node.NodeId == "flow").Steps[0].Name);
    }

    [Fact]
    public void ServiceBackedRunOfManifestOnlyComponentFailsInsteadOfCompletingSummaryActions()
    {
        var client = new ServiceBackedDesktopFacadeClient();
        AutoflowPackage package = CreateManifestOnlyRuntimePackage();
        var snapshot = new DesktopPackageSnapshot("Manifest runtime", package);

        DesktopFacadeResponse preview = client.Preview(snapshot);
        DesktopFacadeResponse validation = client.Validate(preview.PlanId!, preview.PlanHash!);
        client.Approve(validation.PlanId!, validation.PlanHash!, validation.RiskIds, validation.Scope);

        DesktopFacadeResponse run = client.QueueRun(validation.PlanId!, validation.PlanHash!);

        Assert.Equal("failed", run.Status);
        Assert.NotNull(run.RunResult);
        Assert.Contains("manifest-only placeholder", run.RunResult.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(run.Evidence, item => item.Contains("failures/", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SecretReferenceFieldsExposeReadOnlyState()
    {
        var inspector = new ParameterInspectorViewModel();

        ParameterFieldViewModel secret = inspector.Fields.Single(field => field.Name == "apiToken");
        ParameterFieldViewModel number = inspector.Fields.Single(field => field.Name == "maxAttempts");

        Assert.False(secret.IsEditable);
        Assert.True(secret.IsReadOnly);
        Assert.True(number.IsEditable);
        Assert.False(number.IsReadOnly);
    }

    [Fact]
    public void PreviewAuditDoesNotDescribePreviewClickAsRunCommand()
    {
        var viewModel = new MainWindowViewModel(new RecordingPackageFacadeClient());

        viewModel.PreviewCommand.Execute(null);

        Assert.Contains(viewModel.RunConsole.AuditLines, line => line.Contains("已请求预览", StringComparison.Ordinal));
        Assert.DoesNotContain(viewModel.RunConsole.AuditLines, line => line.Contains("Run command requested preview", StringComparison.OrdinalIgnoreCase));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string WritePackage(AutoflowPackage package)
    {
        Directory.CreateDirectory(_root);
        string path = Path.Combine(_root, $"{package.PackageId}.autoflow.json");
        File.WriteAllText(path, PackageJsonSerializer.Serialize(package));
        return path;
    }

    private static AutoflowPackage CreatePackage(string packageId, string name, string retryDelay)
    {
        return new AutoflowPackage
        {
            PackageId = packageId,
            Metadata = new PackageMetadata { Name = name, Version = "1.0.0" },
            Nodes =
            [
                new ProjectNode { NodeId = "root", Kind = ProjectNodeKinds.Folder, Name = name },
                new ProjectNode
                {
                    NodeId = "flow",
                    ParentNodeId = "root",
                    Kind = ProjectNodeKinds.Flow,
                    Name = "Invoice intake autoflow",
                    Steps =
                    [
                        new FlowStep
                        {
                            StepId = "load",
                            Name = "Load orders",
                            Action = new ActionSpec
                            {
                                ClassName = "AutoTinyClone.Actions.LoadOrders",
                                ComponentVersion = "1.0.0",
                                Parameters = new Dictionary<string, JsonElement>
                                {
                                    ["retryDelaySeconds"] = JsonSerializer.SerializeToElement(decimal.Parse(retryDelay)),
                                    ["maxAttempts"] = JsonSerializer.SerializeToElement(3),
                                    ["downloadFolder"] = JsonSerializer.SerializeToElement("%USERPROFILE%\\Downloads\\AutoTiny"),
                                    ["apiToken"] = JsonSerializer.SerializeToElement("secrets://project/api-token")
                                }
                            }
                        }
                    ]
                }
            ],
            ExecutionProfile = new ExecutionProfile { EntrypointNodeId = "flow" }
        };
    }

    private static AutoflowPackage CreateMultiStepPackage()
    {
        return new AutoflowPackage
        {
            PackageId = "multi-step-flow",
            Metadata = new PackageMetadata { Name = "Multi step flow", Version = "1.0.0" },
            Nodes =
            [
                new ProjectNode { NodeId = "root", Kind = ProjectNodeKinds.Folder, Name = "Multi step flow" },
                new ProjectNode
                {
                    NodeId = "flow",
                    ParentNodeId = "root",
                    Kind = ProjectNodeKinds.Flow,
                    Name = "Invoice processing",
                    Steps =
                    [
                        new FlowStep
                        {
                            StepId = "load",
                            Name = "Load orders",
                            Action = new ActionSpec
                            {
                                ClassName = "AutoTinyClone.Actions.LoadOrders",
                                ComponentVersion = "1.0.0",
                                Parameters = new Dictionary<string, JsonElement>
                                {
                                    ["retryDelaySeconds"] = JsonSerializer.SerializeToElement(2.5m),
                                    ["maxAttempts"] = JsonSerializer.SerializeToElement(3),
                                    ["apiToken"] = JsonSerializer.SerializeToElement("secrets://project/api-token")
                                }
                            }
                        },
                        new FlowStep
                        {
                            StepId = "archive",
                            Name = "Archive invoice",
                            Action = new ActionSpec
                            {
                                ClassName = "AutoTinyClone.Actions.ArchiveInvoice",
                                ComponentVersion = "1.0.0",
                                Parameters = new Dictionary<string, JsonElement>
                                {
                                    ["folder"] = JsonSerializer.SerializeToElement("invoices/archive")
                                }
                            },
                            ExtensionData = new Dictionary<string, JsonElement>
                            {
                                ["enabled"] = JsonSerializer.SerializeToElement(false)
                            }
                        }
                    ]
                }
            ],
            ExecutionProfile = new ExecutionProfile { EntrypointNodeId = "flow" }
        };
    }

    private static AutoflowPackage CreateRuntimeComponentPackage(bool includeDisabledManifestStep)
    {
        var steps = new List<FlowStep>
        {
            new()
            {
                StepId = "log",
                Name = "记录日志",
                Action = ComponentAction("log", "AutoTinyClone.Components.Log", new Dictionary<string, JsonElement>
                {
                    ["message"] = JsonSerializer.SerializeToElement("真实日志")
                })
            },
            new()
            {
                StepId = "delay",
                Name = "等待",
                Action = ComponentAction("delay", "AutoTinyClone.Components.Delay", new Dictionary<string, JsonElement>
                {
                    ["milliseconds"] = JsonSerializer.SerializeToElement(250)
                })
            }
        };

        if (includeDisabledManifestStep)
        {
            steps.Add(new FlowStep
            {
                StepId = "color",
                Name = "颜色识别",
                Action = ComponentAction("color-detect", "AutoTinyClone.Components.ColorDetect", new Dictionary<string, JsonElement>
                {
                    ["targetRef"] = JsonSerializer.SerializeToElement("desktop"),
                    ["color"] = JsonSerializer.SerializeToElement("#FFFFFF")
                }),
                ExtensionData = new Dictionary<string, JsonElement>
                {
                    ["enabled"] = JsonSerializer.SerializeToElement(false)
                }
            });
        }

        return PackageWithSteps("runtime-component-flow", "Runtime component flow", steps);
    }

    private static AutoflowPackage CreateManifestOnlyRuntimePackage()
    {
        return PackageWithSteps(
            "manifest-runtime-flow",
            "Manifest runtime flow",
            [
                new FlowStep
                {
                    StepId = "color",
                    Name = "颜色识别",
                    Action = ComponentAction("color-detect", "AutoTinyClone.Components.ColorDetect", new Dictionary<string, JsonElement>
                    {
                        ["targetRef"] = JsonSerializer.SerializeToElement("desktop"),
                        ["color"] = JsonSerializer.SerializeToElement("#FFFFFF")
                    })
                }
            ]);
    }

    private static AutoflowPackage PackageWithSteps(string packageId, string name, IList<FlowStep> steps)
    {
        return new AutoflowPackage
        {
            PackageId = packageId,
            Metadata = new PackageMetadata { Name = name, Version = "1.0.0" },
            Nodes =
            [
                new ProjectNode { NodeId = "root", Kind = ProjectNodeKinds.Folder, Name = name },
                new ProjectNode
                {
                    NodeId = "flow",
                    ParentNodeId = "root",
                    Kind = ProjectNodeKinds.Flow,
                    Name = name,
                    Steps = steps
                }
            ],
            ExecutionProfile = new ExecutionProfile { EntrypointNodeId = "flow" }
        };
    }

    private static ActionSpec ComponentAction(string componentId, string className, IDictionary<string, JsonElement> parameters)
    {
        return new ActionSpec
        {
            ClassName = className,
            ComponentVersion = "1.0.0",
            Parameters = parameters,
            ExtensionData = new Dictionary<string, JsonElement>
            {
                ["component"] = JsonSerializer.SerializeToElement(componentId)
            }
        };
    }

    private static IEnumerable<ProjectNodeViewModel> Flatten(IEnumerable<ProjectNodeViewModel> nodes)
    {
        foreach (ProjectNodeViewModel node in nodes)
        {
            yield return node;
            foreach (ProjectNodeViewModel child in Flatten(node.Children))
            {
                yield return child;
            }
        }
    }

    private static IEnumerable<string> StepTreeIds(MainWindowViewModel viewModel)
    {
        return Flatten(viewModel.ProjectExplorer.Nodes)
            .Where(node => string.Equals(node.Kind, "步骤", StringComparison.Ordinal))
            .Select(node => node.StepId ?? string.Empty);
    }

    private static ParameterFieldViewModel GetField(MainWindowViewModel viewModel, string name)
    {
        return viewModel.ParameterInspector.Fields.Single(field => field.Name == name);
    }

    private static void AddHighRiskFileWriteStep(MainWindowViewModel viewModel)
    {
        ComponentTemplateViewModel fileWrite = viewModel.ComponentLibrary.Components.Single(component => component.ComponentId == "file-write");
        viewModel.AddComponentCommand.Execute(fileWrite);
    }

    private static string FindRepositoryFile(string relativePath, [CallerFilePath] string sourceFilePath = "")
    {
        var configuredRoot = Environment.GetEnvironmentVariable("AUTOTINYCLONE_REPOSITORY_ROOT");
        if (!string.IsNullOrWhiteSpace(configuredRoot))
        {
            string configuredCandidate = Path.Combine(configuredRoot, relativePath);
            if (File.Exists(configuredCandidate))
            {
                return configuredCandidate;
            }
        }

        string startDirectory = Path.GetDirectoryName(sourceFilePath) ?? AppContext.BaseDirectory;
        var directory = new DirectoryInfo(startDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException($"Could not find repository file '{relativePath}'.", relativePath);
    }

    private static AutomationElement WaitForMainWindow(Process process)
    {
        return WaitForTopLevelWindow(process, "AutoTinyClone");
    }

    private static AutomationElement WaitForTopLevelWindow(Process process, string titlePart)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (DateTimeOffset.UtcNow < deadline)
        {
            process.Refresh();
            if (process.HasExited)
            {
                throw new InvalidOperationException($"桌面进程已退出，退出码：{process.ExitCode}。");
            }

            IntPtr windowHandle = FindTopLevelWindowHandle(process.Id, titlePart);
            if (windowHandle != IntPtr.Zero)
            {
                AutomationElement window = AutomationElement.FromHandle(windowHandle);
                if (window is not null)
                {
                    return window;
                }
            }

            Thread.Sleep(200);
        }

        throw new TimeoutException("等待桌面主窗口超时。");
    }

    private static IntPtr FindTopLevelWindowHandle(int processId, string titlePart)
    {
        IntPtr result = IntPtr.Zero;
        EnumWindows((handle, _) =>
        {
            _ = GetWindowThreadProcessId(handle, out int ownerProcessId);
            if (ownerProcessId != processId || !IsWindowVisible(handle) || GetWindowTextLength(handle) == 0)
            {
                return true;
            }

            var title = new StringBuilder(GetWindowTextLength(handle) + 1);
            _ = GetWindowText(handle, title, title.Capacity);
            if (title.ToString().Contains(titlePart, StringComparison.Ordinal))
            {
                result = handle;
                return false;
            }

            return true;
        }, IntPtr.Zero);
        return result;
    }

    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern int GetWindowThreadProcessId(IntPtr handle, out int processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr handle, StringBuilder text, int maximumCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr handle);

    private static AutomationElement? FindByName(AutomationElement root, string name)
    {
        return root.FindFirst(
            TreeScope.Descendants,
            new PropertyCondition(AutomationElement.NameProperty, name));
    }

    private static AutomationElement WaitForElementByName(AutomationElement root, string name)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        while (DateTimeOffset.UtcNow < deadline)
        {
            AutomationElement? element = FindByName(root, name);
            if (element is not null)
            {
                return element;
            }

            Thread.Sleep(100);
        }

        throw new TimeoutException($"等待 UIA 元素“{name}”超时。");
    }

    private static AutomationElement WaitForValueElementByName(AutomationElement root, string name)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        var condition = new PropertyCondition(AutomationElement.NameProperty, name);
        while (DateTimeOffset.UtcNow < deadline)
        {
            AutomationElementCollection candidates = root.FindAll(TreeScope.Descendants, condition);
            AutomationElement? valueElement = candidates.Cast<AutomationElement>()
                .FirstOrDefault(element => element.TryGetCurrentPattern(ValuePattern.Pattern, out _));
            if (valueElement is not null)
            {
                return valueElement;
            }

            Thread.Sleep(100);
        }

        throw new TimeoutException($"等待可编辑 UIA 元素“{name}”超时。");
    }

    private static AutomationElement WaitForElementByAutomationId(AutomationElement root, string automationId, ControlType? controlType = null)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        Condition condition = new PropertyCondition(AutomationElement.AutomationIdProperty, automationId);
        if (controlType is not null)
        {
            condition = new AndCondition(condition, new PropertyCondition(AutomationElement.ControlTypeProperty, controlType));
        }

        while (DateTimeOffset.UtcNow < deadline)
        {
            AutomationElement? element = root.FindFirst(TreeScope.Descendants, condition);
            if (element is not null)
            {
                return element;
            }

            Thread.Sleep(100);
        }

        throw new TimeoutException($"等待 UIA AutomationId“{automationId}”超时。");
    }

    private static AutomationElement WaitForValueElementByAutomationId(AutomationElement root, string automationId)
    {
        AutomationElement element = WaitForElementByAutomationId(root, automationId);
        if (!element.TryGetCurrentPattern(ValuePattern.Pattern, out _))
        {
            throw new InvalidOperationException($"元素“{automationId}”不支持 ValuePattern。");
        }

        return element;
    }

    private static void SetValue(AutomationElement element, string value)
    {
        if (!element.TryGetCurrentPattern(ValuePattern.Pattern, out object? pattern))
        {
            throw new InvalidOperationException($"元素“{element.Current.Name}”不支持 ValuePattern。");
        }

        ((ValuePattern)pattern).SetValue(value);
    }

    private static void Invoke(AutomationElement element)
    {
        if (!element.TryGetCurrentPattern(InvokePattern.Pattern, out object? pattern))
        {
            throw new InvalidOperationException($"元素“{element.Current.Name}”不支持 InvokePattern。");
        }

        ((InvokePattern)pattern).Invoke();
    }

    private static void WaitUntil(Func<bool> condition, string timeoutMessage)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            Thread.Sleep(100);
        }

        throw new TimeoutException(timeoutMessage);
    }

    private static void AssertCursorStable(DesktopInteractionSnapshot before, DesktopInteractionSnapshot after)
    {
        const int captureJitterTolerance = 25;
        int deltaX = Math.Abs(before.CursorX - after.CursorX);
        int deltaY = Math.Abs(before.CursorY - after.CursorY);
        Assert.True(
            deltaX <= captureJitterTolerance && deltaY <= captureJitterTolerance,
            $"后台 UIA 流程移动了鼠标：before=({before.CursorX},{before.CursorY}), after=({after.CursorX},{after.CursorY})。");
    }

    private sealed class RecordingPackageFacadeClient : IDesktopFacadeClient
    {
        public object? PreviewSnapshot { get; private set; }

        public string FullPackageHash { get; private set; } = string.Empty;

        public string? ValidatedPlanHash { get; private set; }

        public string? ApprovedPlanHash { get; private set; }

        public string? RunPlanHash { get; private set; }

        public DesktopFacadeResponse GetStatus()
        {
            return Response("ready", "记录门面已就绪。");
        }

        public DesktopFacadeResponse NewProject(string projectName)
        {
            return Response("new", $"已新建项目“{projectName}”。");
        }

        public DesktopFacadeResponse OpenProject(string projectName)
        {
            return Response("open", $"已打开项目“{projectName}”。");
        }

        public DesktopFacadeResponse Save(DesktopPackageSnapshot snapshot)
        {
            return Response("saved", $"已保存“{snapshot.ProjectName}”。");
        }

        public DesktopFacadeResponse Preview(DesktopPackageSnapshot snapshot)
        {
            PreviewSnapshot = snapshot;
            FullPackageHash = CreateHash(PackageJsonSerializer.Serialize(snapshot.Package));
            return Response(
                "preview",
                $"已生成“{snapshot.ProjectName}”的预览。",
                planId: "recorded-plan",
                planHash: FullPackageHash,
                scope: "desktop.workbench",
                riskIds: ["automation.execute"],
                evidence: [$"Package hash: {FullPackageHash}"],
                riskLevel: "High",
                riskItems: [new DesktopRiskItem("automation.execute", "High", "记录的包需要审批。")],
                pendingActions: ["核对记录的包计划。"]);
        }

        public DesktopFacadeResponse Validate(string planId, string planHash)
        {
            ValidatedPlanHash = planHash;
            return Response(
                "validated",
                $"计划 {planId} 已锁定。",
                planId: planId,
                planHash: planHash,
                scope: "desktop.workbench",
                riskIds: ["automation.execute"],
                riskLevel: "High",
                riskItems: [new DesktopRiskItem("automation.execute", "High", "记录的包需要审批。")]);
        }

        public DesktopFacadeResponse Approve(string planId, string planHash, IReadOnlyList<string> riskIds, string? scope)
        {
            ApprovedPlanHash = planHash;
            return Response(
                "approved",
                $"计划 {planId} 已审批。",
                planId: planId,
                planHash: planHash,
                scope: scope,
                riskIds: riskIds,
                riskLevel: "High",
                riskItems: [new DesktopRiskItem("automation.execute", "High", "记录的包需要审批。")]);
        }

        public DesktopFacadeResponse QueueRun(string planId, string planHash)
        {
            RunPlanHash = planHash;
            DateTimeOffset now = DateTimeOffset.UtcNow;
            var result = new DesktopRunResult(
                "recorded-run",
                "completed",
                now.AddMilliseconds(-100),
                now,
                planHash,
                [new DesktopRunEvidence("logs/recorded.txt", "sha256:recorded", now)],
                null);
            return Response(
                "completed",
                "记录运行已完成。",
                planId: planId,
                planHash: planHash,
                runId: result.RunId,
                scope: "desktop.workbench",
                riskIds: ["automation.execute"],
                evidence: ["证据包：logs/recorded.txt sha256:recorded"],
                runResult: result);
        }
    }

    private sealed class FailingRunFacadeClient : IDesktopFacadeClient
    {
        private readonly DesktopSimulatorFacadeClient _inner = new();

        public DesktopFacadeResponse GetStatus() => _inner.GetStatus();

        public DesktopFacadeResponse NewProject(string projectName) => _inner.NewProject(projectName);

        public DesktopFacadeResponse OpenProject(string projectName) => _inner.OpenProject(projectName);

        public DesktopFacadeResponse Save(DesktopPackageSnapshot snapshot) => _inner.Save(snapshot);

        public DesktopFacadeResponse Preview(DesktopPackageSnapshot snapshot) => _inner.Preview(snapshot);

        public DesktopFacadeResponse Validate(string planId, string planHash) => _inner.Validate(planId, planHash);

        public DesktopFacadeResponse Approve(string planId, string planHash, IReadOnlyList<string> riskIds, string? scope)
            => _inner.Approve(planId, planHash, riskIds, scope);

        public DesktopFacadeResponse QueueRun(string planId, string planHash)
        {
            DateTimeOffset startedAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            DateTimeOffset finishedAt = DateTimeOffset.UtcNow;
            return new DesktopFacadeResponse(
                "failed",
                "运行失败：真实运行驱动已断开。",
                planId,
                planHash,
                "desktop-run-failed",
                "desktop.sample",
                ["approval-required"],
                ["evidence/desktop-run-failed/error.json"],
                IsError: true)
            {
                RunResult = new DesktopRunResult(
                    "desktop-run-failed",
                    "failed",
                    startedAt,
                    finishedAt,
                    planHash,
                    [new DesktopRunEvidence("evidence/desktop-run-failed/error.json", "sha256:failed", finishedAt)],
                    "真实运行驱动已断开。")
            };
        }
    }

    private sealed class ServiceRunFailureFacade : IAutoTinyCloneFacade
    {
        public HealthResponse GetHealth() => new("ok");

        public IReadOnlyList<ComponentDescriptor> GetComponents() => [];

        public IReadOnlyList<CapabilityDescriptor> GetCapabilities() => [];

        public OlaCatalogResponse GetOlaCatalog()
        {
            return new OlaCatalogResponse([], []);
        }

        public OlaRuntimeHealthResponse GetOlaRuntimeHealth()
        {
            return new OlaRuntimeHealthResponse("Unavailable", false, "未配置官方欧拉 DLL/COM", null);
        }

        public FacadeResult<OlaFunctionDescriptor> GetOlaFunction(string apiName)
        {
            return FacadeResult<OlaFunctionDescriptor>.NotFound("未找到欧拉函数。");
        }

        public AutoTinyCapabilityResponse GetAutoTinyCapabilities()
        {
            return new AutoTinyCapabilityResponse([]);
        }

        public PreviewResponse Preview(FlowPreviewRequest request)
        {
            return new PreviewResponse("plan-failed", "sha256:failed-plan", true, "desktop.workbench", ["automation.execute"]);
        }

        public FacadeResult<ValidationResponse> Validate(ValidatePlanRequest request)
        {
            return FacadeResult<ValidationResponse>.Ok(new ValidationResponse(request.PlanId, request.PlanHash, true));
        }

        public FacadeResult<ApprovalResponse> Approve(ApprovalRequest request)
        {
            return FacadeResult<ApprovalResponse>.Ok(new ApprovalResponse("approval-failed", request.PlanId, request.PlanHash, request.Scope ?? "desktop.workbench", request.RiskIds));
        }

        public FacadeResult<ApprovalResponse> ApproveChallenge(string challengeId, ApprovalRequest request) => Approve(request);

        public FacadeResult<ApprovalDenyResponse> DenyApproval(string challengeId)
        {
            return FacadeResult<ApprovalDenyResponse>.Ok(new ApprovalDenyResponse(challengeId, "denied"));
        }

        public Task<FacadeResult<RunResponse>> RunAsync(RunRequest request, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(FacadeResult<RunResponse>.Ok(new RunResponse("run-failed", request.PlanId, "failed")));
        }

        public FacadeResult<RunResponse> Cancel(string runId)
        {
            return FacadeResult<RunResponse>.Ok(new RunResponse(runId, "plan-failed", "cancelled"));
        }

        public IReadOnlyList<RunEvent> GetEvents()
        {
            return GetEvents("run-failed");
        }

        public IReadOnlyList<RunEvent> GetEvents(string runId)
        {
            return
            [
                new RunEvent(runId, "queued", "Run accepted for service runtime execution.", DateTimeOffset.UtcNow.AddSeconds(-1)),
                new RunEvent(runId, "failed", "Click selector '#submit' was not found.", DateTimeOffset.UtcNow)
            ];
        }

        public FacadeResult<EvidenceResponse> GetEvidence(string runId)
        {
            return FacadeResult<EvidenceResponse>.Ok(new EvidenceResponse(runId, ["failure:failures/run-failed.txt:failedhash"]));
        }

        public Task<FacadeResult<PackageSaveResponse>> SavePackageAsync(AutoflowPackage package, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(FacadeResult<PackageSaveResponse>.Ok(new PackageSaveResponse(package.PackageId ?? string.Empty, "saved")));
        }

        public Task<FacadeResult<AutoflowPackage>> LoadPackageAsync(string packageId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(FacadeResult<AutoflowPackage>.NotFound("未找到包。"));
        }

        public Task<PackageListResponse> ListPackagesAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new PackageListResponse([]));
        }

        public IReadOnlyList<AuditRecord> GetAuditRecords() => [];

        public CompletionAuditResponse GetCompletionAudit()
        {
            return new CompletionAuditResponse("failed", Pending: 0, Failed: 1, WaitingExternal: 0, Notes: []);
        }
    }

    private sealed class CapturingServiceFacade : IAutoTinyCloneFacade
    {
        public FlowPreviewRequest? LastPreviewRequest { get; private set; }

        public AutoflowPackage? SavedPackage { get; private set; }

        public HealthResponse GetHealth() => new("ok");

        public IReadOnlyList<ComponentDescriptor> GetComponents() => [];

        public IReadOnlyList<CapabilityDescriptor> GetCapabilities() => [];

        public OlaCatalogResponse GetOlaCatalog()
        {
            return new OlaCatalogResponse([], []);
        }

        public OlaRuntimeHealthResponse GetOlaRuntimeHealth()
        {
            return new OlaRuntimeHealthResponse("Unavailable", false, "未配置官方欧拉 DLL/COM", null);
        }

        public FacadeResult<OlaFunctionDescriptor> GetOlaFunction(string apiName)
        {
            return FacadeResult<OlaFunctionDescriptor>.NotFound("未找到欧拉函数。");
        }

        public AutoTinyCapabilityResponse GetAutoTinyCapabilities()
        {
            return new AutoTinyCapabilityResponse([]);
        }

        public PreviewResponse Preview(FlowPreviewRequest request)
        {
            LastPreviewRequest = request;
            return new PreviewResponse("captured-plan", "sha256:captured", true, request.Scope ?? "desktop.workbench", ["automation.execute"]);
        }

        public FacadeResult<ValidationResponse> Validate(ValidatePlanRequest request)
        {
            return FacadeResult<ValidationResponse>.Ok(new ValidationResponse(request.PlanId, request.PlanHash, true));
        }

        public FacadeResult<ApprovalResponse> Approve(ApprovalRequest request)
        {
            return FacadeResult<ApprovalResponse>.Ok(new ApprovalResponse("approval-captured", request.PlanId, request.PlanHash, request.Scope ?? "desktop.workbench", request.RiskIds));
        }

        public FacadeResult<ApprovalResponse> ApproveChallenge(string challengeId, ApprovalRequest request) => Approve(request);

        public FacadeResult<ApprovalDenyResponse> DenyApproval(string challengeId)
        {
            return FacadeResult<ApprovalDenyResponse>.Ok(new ApprovalDenyResponse(challengeId, "denied"));
        }

        public Task<FacadeResult<RunResponse>> RunAsync(RunRequest request, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(FacadeResult<RunResponse>.Ok(new RunResponse("run-captured", request.PlanId, "completed")));
        }

        public FacadeResult<RunResponse> Cancel(string runId)
        {
            return FacadeResult<RunResponse>.Ok(new RunResponse(runId, "captured-plan", "cancelled"));
        }

        public IReadOnlyList<RunEvent> GetEvents() => [];

        public IReadOnlyList<RunEvent> GetEvents(string runId) => [];

        public FacadeResult<EvidenceResponse> GetEvidence(string runId)
        {
            return FacadeResult<EvidenceResponse>.Ok(new EvidenceResponse(runId, []));
        }

        public Task<FacadeResult<PackageSaveResponse>> SavePackageAsync(AutoflowPackage package, CancellationToken cancellationToken = default)
        {
            SavedPackage = package;
            return Task.FromResult(FacadeResult<PackageSaveResponse>.Ok(new PackageSaveResponse(package.PackageId ?? string.Empty, "saved")));
        }

        public Task<FacadeResult<AutoflowPackage>> LoadPackageAsync(string packageId, CancellationToken cancellationToken = default)
        {
            return SavedPackage is not null && string.Equals(SavedPackage.PackageId, packageId, StringComparison.Ordinal)
                ? Task.FromResult(FacadeResult<AutoflowPackage>.Ok(SavedPackage))
                : Task.FromResult(FacadeResult<AutoflowPackage>.NotFound("未找到包。"));
        }

        public Task<PackageListResponse> ListPackagesAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new PackageListResponse([]));
        }

        public IReadOnlyList<AuditRecord> GetAuditRecords() => [];

        public CompletionAuditResponse GetCompletionAudit()
        {
            return new CompletionAuditResponse("captured", Pending: 0, Failed: 0, WaitingExternal: 0, Notes: []);
        }
    }

    private static DesktopFacadeResponse Response(
        string status,
        string message,
        string? planId = null,
        string? planHash = null,
        string? runId = null,
        string? scope = null,
        IReadOnlyList<string>? riskIds = null,
        IReadOnlyList<string>? evidence = null,
        string riskLevel = "Low",
        IReadOnlyList<DesktopRiskItem>? riskItems = null,
        IReadOnlyList<string>? pendingActions = null,
        DesktopRunResult? runResult = null,
        bool isError = false)
    {
        return new DesktopFacadeResponse(
            status,
            message,
            planId,
            planHash,
            runId,
            scope,
            riskIds ?? [],
            evidence ?? [],
            isError)
        {
            RiskLevel = riskLevel,
            RiskItems = riskItems ?? [],
            PendingActions = pendingActions ?? [],
            RunResult = runResult
        };
    }

    private static string CreateHash(string value)
    {
        return $"sha256:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant()}";
    }
}