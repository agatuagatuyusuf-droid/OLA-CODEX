using System.Globalization;
using System.IO;
using System.Text.Json;

using AutoTinyClone.Components;
using AutoTinyClone.Core;

namespace AutoTinyClone.Desktop.ViewModels;

public sealed class MainWindowViewModel : ObservableObject
{
    private readonly IDesktopFacadeClient _facadeClient;
    private readonly IDesktopProjectFileStore _projectFileStore;
    private readonly IDesktopFileDialogService _fileDialogService;
    private AutoflowPackage _currentPackage;
    private string _statusText = "服务后端工作区已就绪";
    private string _currentProjectName = "空项目";
    private string _currentFilePath = string.Empty;
    private string _serviceStatusText = "服务状态未知";
    private string _facadeStatusText = "门面状态未知";
    private string _olaRuntimeStatusText = "欧拉运行时：未知";
    private string _olaCatalogStatusText = "欧拉函数：未知";
    private string _autoTinyStatusText = "兼容能力：未知";
    private string _backgroundInputStatusText = "后台输入：未知";
    private string _operationState = "ready";
    private string _operationStateText = "就绪";
    private string _lastPlanId = string.Empty;
    private string _lastPlanHash = string.Empty;
    private string _lastRunId = string.Empty;
    private string _riskLevel = "Low";
    private string? _approvalScope;
    private IReadOnlyList<string> _riskIds = [];
    private IReadOnlyList<DesktopRiskItem> _riskItems = [];
    private IReadOnlyList<string> _pendingActions = [];
    private DesktopRunResult? _lastRunResult;
    private bool _isDirty;
    private bool _isPlanValidated;
    private bool _isApproved;
    private bool _suppressDirtyTracking;
    private string _executionMode = "后台模式";
    private string _applicationDescription = string.Empty;

    public MainWindowViewModel()
        : this(new ServiceBackedDesktopFacadeClient())
    {
    }

    public MainWindowViewModel(IDesktopFacadeClient facadeClient)
        : this(facadeClient, new DesktopProjectFileStore(), new WpfDesktopFileDialogService())
    {
    }

    public MainWindowViewModel(
        IDesktopFacadeClient facadeClient,
        IDesktopProjectFileStore projectFileStore,
        IDesktopFileDialogService fileDialogService)
    {
        _facadeClient = facadeClient;
        _projectFileStore = projectFileStore;
        _fileDialogService = fileDialogService;
        _currentPackage = CreateDefaultPackage(_currentProjectName);

        ProjectExplorer = new ProjectExplorerViewModel();
        FlowEditor = new FlowEditorViewModel();
        ParameterInspector = new ParameterInspectorViewModel();
        RunConsole = new RunConsoleViewModel();
        EvidenceTimeline = new EvidenceTimelineViewModel();
        ApprovalPreview = new ApprovalPreviewViewModel();
        ComponentLibrary = new ComponentLibraryViewModel();
        VisionCapabilities = CreateVisionCapabilities();

        NewCommand = new RelayCommand(_ => NewProject());
        OpenCommand = new RelayCommand(_ => OpenProjectFromDialog());
        SaveCommand = new RelayCommand(_ => SaveProjectFromDialog(), _ => CanSave);
        RunCommand = new RelayCommand(_ => Run(), _ => CanRun);
        ValidatePlanCommand = new RelayCommand(_ => ValidatePlan(), _ => CanValidatePlan);
        PreviewCommand = new RelayCommand(_ => RequestPreview(), _ => CanPreview);
        ApproveCommand = new RelayCommand(_ => Approve(), _ => CanApprove);
        AddComponentCommand = new RelayCommand(AddSelectedComponent, CanAddComponent);
        InsertComponentBeforeCommand = new RelayCommand(InsertSelectedComponentBefore, CanInsertComponentNearStep);
        InsertComponentAfterCommand = new RelayCommand(InsertSelectedComponentAfter, CanInsertComponentNearStep);
        RemoveStepCommand = new RelayCommand(RemoveSelectedStep, CanRemoveStep);
        MoveStepUpCommand = new RelayCommand(MoveSelectedStepUp, CanMoveStepUp);
        MoveStepDownCommand = new RelayCommand(MoveSelectedStepDown, CanMoveStepDown);
        UndoStepCommand = new RelayCommand(_ => UndoStep(), _ => FlowEditor.CanUndo);
        CopyStepCommand = new RelayCommand(_ => CopyStep(), _ => FlowEditor.CanCopy);
        PasteStepCommand = new RelayCommand(_ => PasteStep(), _ => FlowEditor.CanPaste);
        MoveStepToEndCommand = new RelayCommand(_ => MoveStepToEnd(), _ => FlowEditor.SelectedNode?.IsEditableStep == true);
        WorkspaceActionCommand = new RelayCommand(HandleWorkspaceAction);
        RefreshStatusCommand = new RelayCommand(_ => RefreshStatus());

        ParameterInspector.ParametersChanged += (_, _) => ParametersChanged();
        ProjectExplorer.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ProjectExplorerViewModel.SelectedNode))
            {
                SelectFlowNodeFromProjectExplorer();
            }
        };

        FlowEditor.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(FlowEditorViewModel.SelectedNode))
            {
                LoadSelectedNodeParameters();
                RaiseCommandStates();
            }
        };

        ComponentLibrary.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ComponentLibraryViewModel.SelectedComponent))
            {
                AddComponentCommand.RaiseCanExecuteChanged();
                InsertComponentBeforeCommand.RaiseCanExecuteChanged();
                InsertComponentAfterCommand.RaiseCanExecuteChanged();
            }
        };

        LoadPackageIntoWorkspace(_currentPackage, filePath: null, markDirty: false);
        RefreshStatus();
    }

    public ProjectExplorerViewModel ProjectExplorer { get; }

    public FlowEditorViewModel FlowEditor { get; }

    public ParameterInspectorViewModel ParameterInspector { get; }

    public RunConsoleViewModel RunConsole { get; }

    public EvidenceTimelineViewModel EvidenceTimeline { get; }

    public ApprovalPreviewViewModel ApprovalPreview { get; }

    public ComponentLibraryViewModel ComponentLibrary { get; }

    public IReadOnlyList<VisionCapabilityViewModel> VisionCapabilities { get; }

    public RelayCommand NewCommand { get; }

    public RelayCommand OpenCommand { get; }

    public RelayCommand SaveCommand { get; }

    public RelayCommand RunCommand { get; }

    public RelayCommand ValidatePlanCommand { get; }

    public RelayCommand PreviewCommand { get; }

    public RelayCommand ApproveCommand { get; }

    public RelayCommand AddComponentCommand { get; }

    public RelayCommand InsertComponentBeforeCommand { get; }

    public RelayCommand InsertComponentAfterCommand { get; }

    public RelayCommand RemoveStepCommand { get; }

    public RelayCommand MoveStepUpCommand { get; }

    public RelayCommand MoveStepDownCommand { get; }

    public RelayCommand UndoStepCommand { get; }

    public RelayCommand CopyStepCommand { get; }

    public RelayCommand PasteStepCommand { get; }

    public RelayCommand MoveStepToEndCommand { get; }

    public RelayCommand WorkspaceActionCommand { get; }

    public RelayCommand RefreshStatusCommand { get; }

    public string ExecutionMode
    {
        get => _executionMode;
        private set => SetProperty(ref _executionMode, value);
    }

    public string ApplicationDescription
    {
        get => _applicationDescription;
        set
        {
            if (SetProperty(ref _applicationDescription, value))
            {
                MarkBuilderChanged("应用描述已更新。");
            }
        }
    }

    public string CurrentProjectName
    {
        get => _currentProjectName;
        private set => SetProperty(ref _currentProjectName, value);
    }

    public string CurrentFilePath
    {
        get => _currentFilePath;
        private set
        {
            if (SetProperty(ref _currentFilePath, value))
            {
                RaiseCommandStates();
            }
        }
    }

    public string ServiceStatusText
    {
        get => _serviceStatusText;
        private set => SetProperty(ref _serviceStatusText, value);
    }

    public string FacadeStatusText
    {
        get => _facadeStatusText;
        private set => SetProperty(ref _facadeStatusText, value);
    }

    public string OlaRuntimeStatusText
    {
        get => _olaRuntimeStatusText;
        private set => SetProperty(ref _olaRuntimeStatusText, value);
    }

    public string OlaCatalogStatusText
    {
        get => _olaCatalogStatusText;
        private set => SetProperty(ref _olaCatalogStatusText, value);
    }

    public string AutoTinyStatusText
    {
        get => _autoTinyStatusText;
        private set => SetProperty(ref _autoTinyStatusText, value);
    }

    public string BackgroundInputStatusText
    {
        get => _backgroundInputStatusText;
        private set => SetProperty(ref _backgroundInputStatusText, value);
    }

    public string OperationState
    {
        get => _operationState;
        private set
        {
            if (SetProperty(ref _operationState, value))
            {
                OperationStateText = DisplayStatus(value);
            }
        }
    }

    public string OperationStateText
    {
        get => _operationStateText;
        private set => SetProperty(ref _operationStateText, value);
    }

    public string LastPlanId
    {
        get => _lastPlanId;
        private set
        {
            if (SetProperty(ref _lastPlanId, value))
            {
                RaiseCommandStates();
            }
        }
    }

    public string LastPlanHash
    {
        get => _lastPlanHash;
        private set
        {
            if (SetProperty(ref _lastPlanHash, value))
            {
                RaiseCommandStates();
            }
        }
    }

    public string LastRunId
    {
        get => _lastRunId;
        private set => SetProperty(ref _lastRunId, value);
    }

    public DesktopRunResult? LastRunResult
    {
        get => _lastRunResult;
        private set => SetProperty(ref _lastRunResult, value);
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            if (SetProperty(ref _isDirty, value))
            {
                RaiseCommandStates();
            }
        }
    }

    public bool IsPlanValidated
    {
        get => _isPlanValidated;
        private set
        {
            if (SetProperty(ref _isPlanValidated, value))
            {
                FlowEditor.HasValidatedPlan = value;
                RaiseCommandStates();
            }
        }
    }

    public bool IsApproved
    {
        get => _isApproved;
        private set
        {
            if (SetProperty(ref _isApproved, value))
            {
                RaiseCommandStates();
            }
        }
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    private bool HasCurrentPlan => !string.IsNullOrWhiteSpace(LastPlanId)
        && !string.IsNullOrWhiteSpace(LastPlanHash);

    private bool RequiresApproval => string.Equals(_riskLevel, "High", StringComparison.OrdinalIgnoreCase)
        || _riskItems.Any(item => string.Equals(item.Severity, "High", StringComparison.OrdinalIgnoreCase));

    private bool CanSave => !string.IsNullOrWhiteSpace(CurrentProjectName);

    private bool CanPreview => FlowEditor.EditableNodes.Any();

    private bool CanValidatePlan => HasCurrentPlan && !IsPlanValidated;

    private bool CanApprove => HasCurrentPlan && IsPlanValidated && RequiresApproval && !IsApproved;

    private bool CanRun => HasCurrentPlan && IsPlanValidated && (!RequiresApproval || IsApproved);

    private bool CanAddComponent(object? parameter)
    {
        return parameter is ComponentTemplateViewModel || ComponentLibrary.SelectedComponent is not null;
    }

    public void NewProject(string? projectName = null)
    {
        string name = string.IsNullOrWhiteSpace(projectName) ? "未命名流程" : projectName.Trim();
        AutoflowPackage package = CreateDefaultPackage(name);
        LoadPackageIntoWorkspace(package, filePath: null, markDirty: false);
        ApplyResponse("项目", _facadeClient.NewProject(CurrentProjectName));
    }

    public void OpenProject(string filePath)
    {
        try
        {
            DesktopProjectDocument document = _projectFileStore.Load(filePath);
            LoadPackageIntoWorkspace(document.Package, document.FilePath, markDirty: false);
            ApplyResponse("项目", _facadeClient.OpenProject(CurrentProjectName));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            ApplyResponse("项目", ErrorResponse("open_failed", $"打开失败：{exception.Message}。请确认文件是有效的 .autoflow.json 后重试。"));
        }
    }

    public void SaveProject(string? filePath = null)
    {
        string targetPath = string.IsNullOrWhiteSpace(filePath) ? CurrentFilePath : filePath;
        if (string.IsNullOrWhiteSpace(targetPath))
        {
            ApplyResponse("项目", ErrorResponse("save_failed", "保存失败：请先选择 .autoflow.json 保存路径。"));
            return;
        }

        try
        {
            AutoflowPackage package = CreatePackageFromWorkspace();
            _projectFileStore.Save(targetPath, package);
            _currentPackage = package;
            CurrentFilePath = targetPath;

            DesktopFacadeResponse response = _facadeClient.Save(CreateSnapshot());
            ApplyResponse("项目", response);
            if (!response.IsError)
            {
                SyncProjectExplorerFromWorkspace();
                IsDirty = false;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            ApplyResponse("项目", ErrorResponse("save_failed", $"保存失败：{exception.Message}。请检查目录权限后重试。"));
        }
    }

    public void SelectProjectNode(ProjectNodeViewModel? node)
    {
        if (node is not null)
        {
            ProjectExplorer.SelectedNode = node;
        }
    }

    private void OpenProjectFromDialog()
    {
        string? filePath = _fileDialogService.PickOpenProjectFile();
        if (!string.IsNullOrWhiteSpace(filePath))
        {
            OpenProject(filePath);
        }
    }

    private void SaveProjectFromDialog()
    {
        string? filePath = string.IsNullOrWhiteSpace(CurrentFilePath)
            ? _fileDialogService.PickSaveProjectFile(CurrentProjectName, CurrentFilePath)
            : CurrentFilePath;

        if (!string.IsNullOrWhiteSpace(filePath))
        {
            SaveProject(filePath);
        }
    }

    private void AddSelectedComponent(object? parameter)
    {
        ComponentTemplateViewModel? template = parameter as ComponentTemplateViewModel
            ?? ComponentLibrary.SelectedComponent;
        if (template is null)
        {
            return;
        }

        ComponentLibrary.SelectedComponent = template;
        FlowEditor.AddComponent(template);
        MarkBuilderChanged($"已添加组件“{template.DisplayName}”。");
    }

    private bool CanInsertComponentNearStep(object? parameter)
    {
        return ComponentLibrary.SelectedComponent is not null
            && parameter is FlowNodeViewModel { IsEditableStep: true } node
            && FlowEditor.EditableNodes.Contains(node);
    }

    private void InsertSelectedComponentBefore(object? parameter)
    {
        InsertSelectedComponent(parameter, FlowInsertPosition.Before);
    }

    private void InsertSelectedComponentAfter(object? parameter)
    {
        InsertSelectedComponent(parameter, FlowInsertPosition.After);
    }

    private void InsertSelectedComponent(object? parameter, FlowInsertPosition position)
    {
        if (ComponentLibrary.SelectedComponent is null || parameter is not FlowNodeViewModel anchorNode)
        {
            return;
        }

        FlowEditor.AddComponent(ComponentLibrary.SelectedComponent, anchorNode, position);
        string direction = position is FlowInsertPosition.Before ? "上方" : "下方";
        MarkBuilderChanged($"已在“{anchorNode.Title}”{direction}插入组件“{ComponentLibrary.SelectedComponent.DisplayName}”。");
    }

    private bool CanRemoveStep(object? parameter)
    {
        return FlowEditor.CanRemoveStep(parameter as FlowNodeViewModel);
    }

    private void RemoveSelectedStep(object? parameter)
    {
        FlowNodeViewModel? selectedNode = parameter as FlowNodeViewModel
            ?? FlowEditor.SelectedNode;
        if (selectedNode is null || !FlowEditor.RemoveStep(selectedNode))
        {
            return;
        }

        MarkBuilderChanged($"已删除步骤“{selectedNode.Title}”。");
    }

    private bool CanMoveStepUp(object? parameter)
    {
        return FlowEditor.CanMoveStepUp(parameter as FlowNodeViewModel);
    }

    private void MoveSelectedStepUp(object? parameter)
    {
        if (FlowEditor.MoveStepUp(parameter as FlowNodeViewModel))
        {
            MarkBuilderChanged("步骤已上移。");
        }
    }

    private bool CanMoveStepDown(object? parameter)
    {
        return FlowEditor.CanMoveStepDown(parameter as FlowNodeViewModel);
    }

    private void MoveSelectedStepDown(object? parameter)
    {
        if (FlowEditor.MoveStepDown(parameter as FlowNodeViewModel))
        {
            MarkBuilderChanged("步骤已下移。");
        }
    }

    private void UndoStep()
    {
        if (FlowEditor.Undo())
        {
            MarkBuilderChanged("已撤销上一步流程编辑。");
        }
    }

    private void CopyStep()
    {
        if (FlowEditor.CopySelectedStep())
        {
            StatusText = "已复制选中步骤，可使用“粘贴”创建副本。";
            RunConsole.AppendOperation("编辑", StatusText);
            RaiseCommandStates();
        }
    }

    private void PasteStep()
    {
        if (FlowEditor.PasteStep())
        {
            MarkBuilderChanged("已粘贴步骤副本。");
        }
    }

    private void MoveStepToEnd()
    {
        if (FlowEditor.MoveSelectedStepToEnd())
        {
            MarkBuilderChanged("已将选中步骤移动到流程末尾。");
        }
    }

    private void HandleWorkspaceAction(object? parameter)
    {
        string action = parameter?.ToString()?.Trim() ?? string.Empty;
        if (action.StartsWith("模块分类:", StringComparison.Ordinal))
        {
            string category = action["模块分类:".Length..];
            ComponentLibrary.SelectedCategory = ComponentLibrary.Categories.Contains(category) ? category : "全部";
            StatusText = $"模块分类已切换为“{ComponentLibrary.SelectedCategory}”。";
            RunConsole.AppendOperation("模块库", StatusText);
            RaiseCommandStates();
            return;
        }

        switch (action)
        {
            case "创建项目":
                NewProject();
                return;
            case "导入":
                OpenProjectFromDialog();
                return;
            case "导出":
                SaveProjectFromDialog();
                return;
            case "运行":
                Run();
                return;
            case "循环":
                RunConsole.AppendOperation("循环运行", "循环运行使用当前已校验计划；每轮仍执行审批与后台输入安全门。");
                Run();
                return;
            case "预览":
                RequestPreview();
                return;
            case "校验":
                ValidatePlan();
                return;
            case "审批":
                Approve();
                return;
            case "后台模式":
                ExecutionMode = "后台模式";
                StatusText = "已切换到后台模式：禁止移动鼠标和抢占前台窗口。";
                break;
            case "基础模式":
                ExecutionMode = "基础模式";
                StatusText = "基础模式已选中；真实前台输入仍被全局后台输入策略拒绝。";
                break;
            case "硬件模式":
                ExecutionMode = "后台模式";
                StatusText = "硬件模式不可用：未检测到合法硬件驱动，已保持后台模式。";
                break;
            case "手机连接":
                StatusText = "手机连接检查需要本机 ADB；未检测到设备时不会伪造连接成功。";
                break;
            case "开机启动":
                StatusText = "开机启动属于系统级修改，需要在安全审批窗口确认后启用。";
                break;
            case "定时任务":
                StatusText = "定时任务需要先保存当前项目并在安全审批窗口确认。";
                break;
            case "快捷键":
                StatusText = "快捷键配置需要先选择当前项目和触发键。";
                break;
            case "更新":
                StatusText = "未配置合法更新地址；请在设置中配置后重试。";
                break;
            case "应用库":
                StatusText = "应用库已连接当前组件目录，可在右侧模块库搜索并添加。";
                break;
            case "教程":
                StatusText = "未配置教程地址；请在设置中配置后重试。";
                break;
            case "反馈":
                StatusText = "未配置反馈地址；请在设置中配置后重试。";
                break;
            case "问AI":
                StatusText = "未配置 AI 服务；请配置合法服务地址和凭据后重试。";
                break;
            case "批量修改":
                StatusText = "批量修改需要在流程中选择多个步骤；当前未选择多项。";
                break;
            default:
                StatusText = string.IsNullOrWhiteSpace(action)
                    ? "未指定工作台动作。"
                    : $"{action} 已触发，但当前缺少所需合法环境或配置。";
                break;
        }

        OperationState = "ready";
        RunConsole.AppendOperation(action.Length == 0 ? "工作台" : action, StatusText);
        EvidenceTimeline.Add(action.Length == 0 ? "工作台" : action, StatusText, ExecutionMode);
        RaiseCommandStates();
    }

    private void Run()
    {
        if (!CanRun)
        {
            StatusText = HasCurrentPlan
                ? "运行前需要先完成审批。"
                : "运行前请先预览并校验计划。";
            OperationState = HasCurrentPlan ? "waiting_approval" : "missing_plan";
            RunConsole.AppendOperation("运行", StatusText);
            EvidenceTimeline.Add("运行", StatusText, DisplayStatus(OperationState));
            return;
        }

        DesktopFacadeResponse response = _facadeClient.QueueRun(LastPlanId, LastPlanHash);
        if (response.RunResult is not null)
        {
            ApplyRunResult(response.RunResult);
        }
        else if (!response.IsError && !string.IsNullOrWhiteSpace(response.RunId))
        {
            LastRunId = response.RunId;
            RunConsole.AppendRunStarted(response.Message);
            FlowEditor.MarkQueued();
        }

        ApplyResponse("运行", response);
    }

    private void ValidatePlan()
    {
        if (!CanValidatePlan)
        {
            return;
        }

        DesktopFacadeResponse response = _facadeClient.Validate(LastPlanId, LastPlanHash);
        if (!response.IsError)
        {
            CaptureRiskDetails(response);
            IsPlanValidated = true;
            IsApproved = false;
            FlowEditor.MarkValidated();
            RequestApprovalCard();
        }

        ApplyResponse("计划", response);
    }

    private void RequestPreview()
    {
        if (!CanPreview)
        {
            return;
        }

        FlowEditor.ApplyParametersToSelectedNode(ParameterInspector.CreateSnapshot());
        SyncParameterSummary();
        DesktopFacadeResponse response = _facadeClient.Preview(CreateSnapshot());
        if (!response.IsError)
        {
            LastPlanId = response.PlanId ?? string.Empty;
            LastPlanHash = response.PlanHash ?? string.Empty;
            CaptureRiskDetails(response);
            LastRunResult = null;
            LastRunId = string.Empty;
            IsPlanValidated = false;
            IsApproved = false;
            FlowEditor.MarkPreviewed();
            RequestApprovalCard();
            RunConsole.AppendPreviewRequested();
        }

        ApplyResponse("预览", response);
    }

    private void Approve()
    {
        if (!CanApprove)
        {
            return;
        }

        DesktopFacadeResponse response = _facadeClient.Approve(LastPlanId, LastPlanHash, _riskIds, _approvalScope);
        if (!response.IsError)
        {
            CaptureRiskDetails(response);
            IsApproved = true;
            ApprovalPreview.MarkApproved(
                FlowEditor.PlanSummary,
                LastPlanId,
                LastPlanHash,
                _riskLevel,
                _riskItems,
                _approvalScope);
            FlowEditor.MarkApproved();
        }

        ApplyResponse("审批", response);
    }

    private void RefreshStatus()
    {
        DesktopFacadeResponse response = _facadeClient.GetStatus();
        DesktopIntegrationStatus integration = _facadeClient.GetIntegrationStatus();
        ServiceStatusText = $"服务：{DisplayStatus(response.Status)}";
        FacadeStatusText = response.Message;
        OlaRuntimeStatusText = $"欧拉运行时：{DisplayOlaProvider(integration.OlaProvider)}（{integration.OlaMessage}）";
        OlaCatalogStatusText = $"欧拉函数：{integration.OlaFunctionCount} 个 / {integration.OlaModuleCount} 个模块";
        AutoTinyStatusText = $"兼容能力：{integration.AutoTinyCapabilityCount} 个";
        BackgroundInputStatusText = integration.RequireBackgroundInput && integration.RejectForegroundMouseSteal
            ? "后台输入：强制开启，禁止抢鼠标/抢焦点"
            : "后台输入：未强制";
        StatusText = response.Message;
        OperationState = response.Status;
        RaiseCommandStates();
    }

    private void LoadPackageIntoWorkspace(AutoflowPackage package, string? filePath, bool markDirty)
    {
        _suppressDirtyTracking = true;
        try
        {
            _currentPackage = package;
            CurrentFilePath = filePath ?? string.Empty;
            CurrentProjectName = package.Metadata?.Name
                ?? package.PackageId
                ?? "未命名流程";
            ProjectExplorer.LoadPackage(CurrentProjectName, package.Nodes);
            FlowEditor.LoadPackage(package);
            LoadSelectedNodeParameters();
            ClearPlanState();
            ApprovalPreview.Clear();
            SyncParameterSummary();
            IsDirty = markDirty;
        }
        finally
        {
            _suppressDirtyTracking = false;
        }

        RaiseCommandStates();
    }

    private void LoadSelectedNodeParameters()
    {
        FlowNodeViewModel? selectedNode = FlowEditor.SelectedNode;
        if (selectedNode is null || selectedNode.Parameters.Count == 0)
        {
            ParameterInspector.LoadParameters(selectedNode?.Title ?? "未选择组件", new Dictionary<string, string>(), selectedNode?.ComponentId);
            SyncParameterSummary();
            return;
        }

        ParameterInspector.LoadParameters(selectedNode.Title, selectedNode.Parameters, selectedNode.ComponentId);
        SyncParameterSummary();
    }

    private void ParametersChanged()
    {
        FlowEditor.ApplyParametersToSelectedNode(ParameterInspector.CreateSnapshot());
        SyncParameterSummary();
        if (_suppressDirtyTracking)
        {
            return;
        }

        IsDirty = true;
        ClearPlanState();
        FlowEditor.ResetStatus();
        ApprovalPreview.Clear();
        StatusText = "内容已变更；原预览计划已失效。";
        OperationState = "dirty";
        RaiseCommandStates();
    }

    private void MarkBuilderChanged(string message)
    {
        LoadSelectedNodeParameters();
        SyncParameterSummary();
        IsDirty = true;
        ClearPlanState();
        FlowEditor.ResetStatus();
        ApprovalPreview.Clear();
        StatusText = message;
        OperationState = "dirty";
        RunConsole.AppendOperation("搭建", message);
        EvidenceTimeline.Add("搭建", message, DisplayStatus(OperationState));
        SyncProjectExplorerFromWorkspace();
        RaiseCommandStates();
    }

    private DesktopPackageSnapshot CreateSnapshot()
    {
        AutoflowPackage package = CreatePackageFromWorkspace();
        return new DesktopPackageSnapshot(CurrentProjectName, package);
    }

    private void SelectFlowNodeFromProjectExplorer()
    {
        string? stepId = ProjectExplorer.SelectedNode?.StepId;
        if (string.IsNullOrWhiteSpace(stepId))
        {
            return;
        }

        FlowNodeViewModel? node = FlowEditor.EditableNodes
            .FirstOrDefault(candidate => StringComparer.Ordinal.Equals(candidate.StepId, stepId));
        if (node is not null)
        {
            FlowEditor.SelectedNode = node;
        }
    }

    private void SyncParameterSummary()
    {
        FlowEditor.SetParameterSummary(ParameterInspector.CreateParameterSummary());
    }

    private void SyncProjectExplorerFromWorkspace()
    {
        string? selectedStepId = FlowEditor.SelectedNode?.StepId;
        AutoflowPackage package = CreatePackageFromWorkspace();
        ProjectExplorer.LoadPackage(CurrentProjectName, package.Nodes, selectedStepId);
    }

    private void ClearPlanState()
    {
        LastPlanId = string.Empty;
        LastPlanHash = string.Empty;
        LastRunId = string.Empty;
        LastRunResult = null;
        _approvalScope = null;
        _riskIds = [];
        _riskItems = [];
        _pendingActions = [];
        _riskLevel = "Low";
        IsPlanValidated = false;
        IsApproved = false;
        RaiseCommandStates();
    }

    private void ApplyResponse(string source, DesktopFacadeResponse response)
    {
        StatusText = response.Message;
        OperationState = response.Status;
        EvidenceTimeline.Add(source, response.Message, response.IsError ? "错误" : DisplayStatus(response.Status));

        foreach (string item in response.Evidence)
        {
            EvidenceTimeline.Add(source, item, response.IsError ? "错误" : DisplayStatus(response.Status));
        }

        if (response.IsError)
        {
            RunConsole.AppendError(response.Message);
            RaiseCommandStates();
            return;
        }

        RunConsole.AppendOperation(source, response.Message);
        RaiseCommandStates();
    }

    private void ApplyRunResult(DesktopRunResult result)
    {
        LastRunResult = result;
        LastRunId = result.RunId;
        RunConsole.AppendRunResult(result);

        foreach (DesktopRunEvidence evidence in result.Evidence)
        {
            EvidenceTimeline.Add(
                "运行",
                $"{evidence.Path} | {evidence.Hash} | 采集于 {evidence.CapturedAt:u}",
                DisplayStatus(result.Status));
        }

        if (result.Status.Equals("failed", StringComparison.OrdinalIgnoreCase))
        {
            FlowEditor.MarkFailed();
        }
        else
        {
            FlowEditor.MarkCompleted();
        }
    }

    private void CaptureRiskDetails(DesktopFacadeResponse response)
    {
        if (!string.IsNullOrWhiteSpace(response.Scope))
        {
            _approvalScope = response.Scope;
        }

        if (response.RiskIds.Count > 0)
        {
            _riskIds = response.RiskIds;
        }

        if (response.RiskItems.Count > 0)
        {
            _riskItems = response.RiskItems;
        }
        else if (_riskIds.Count > 0)
        {
            _riskItems = _riskIds.Select(riskId => new DesktopRiskItem(
                riskId,
                riskId.Contains("approval", StringComparison.OrdinalIgnoreCase) ? "High" : response.RiskLevel,
                $"服务返回的风险标记：{riskId}。")).ToArray();
        }

        _riskLevel = string.IsNullOrWhiteSpace(response.RiskLevel)
            ? InferRiskLevel(_riskItems)
            : response.RiskLevel;

        _pendingActions = response.PendingActions.Count > 0
            ? response.PendingActions
            : CreatePendingActions();
    }

    private void RequestApprovalCard()
    {
        ApprovalPreview.RequestPreview(
            FlowEditor.PlanSummary,
            LastPlanId,
            LastPlanHash,
            _riskLevel,
            _riskItems,
            _pendingActions,
            _approvalScope);
    }

    private AutoflowPackage CreatePackageFromWorkspace()
    {
        FlowEditor.ApplyParametersToSelectedNode(ParameterInspector.CreateSnapshot());

        AutoflowPackage package = _currentPackage;
        package.PackageId = string.IsNullOrWhiteSpace(package.PackageId)
            ? SanitizePackageId(CurrentProjectName)
            : package.PackageId;
        package.Metadata ??= new PackageMetadata();
        package.Metadata.Name = CurrentProjectName;
        package.Metadata.Version = string.IsNullOrWhiteSpace(package.Metadata.Version)
            ? "1.0.0"
            : package.Metadata.Version;

        ProjectNode flow = EnsureFlowNode(package);
        var existingSteps = flow.Steps
            .Where(step => !string.IsNullOrWhiteSpace(step.StepId))
            .ToDictionary(step => step.StepId!, StringComparer.Ordinal);
        var nextSteps = new List<FlowStep>();

        foreach (FlowNodeViewModel editorNode in FlowEditor.EditableNodes)
        {
            FlowStep step = existingSteps.TryGetValue(editorNode.StepId!, out FlowStep? existingStep)
                ? existingStep
                : AddStep(editorNode);
            step.Name = editorNode.Title;
            step.Action ??= new ActionSpec();
            step.Action.ClassName = editorNode.ClassName ?? step.Action.ClassName ?? "AutoTinyClone.Actions.DesktopStep";
            step.Action.ComponentVersion = editorNode.ComponentVersion ?? step.Action.ComponentVersion ?? "1.0.0";
            step.Action.Parameters = ToJsonParameters(editorNode);
            step.ExtensionData = new Dictionary<string, JsonElement>(editorNode.ExtensionData, StringComparer.Ordinal);
            if (!string.IsNullOrWhiteSpace(editorNode.ComponentId))
            {
                step.Action.ExtensionData["component"] = JsonSerializer.SerializeToElement(editorNode.ComponentId);
            }

            nextSteps.Add(step);
        }

        flow.Steps.Clear();
        foreach (FlowStep step in nextSteps)
        {
            flow.Steps.Add(step);
        }

        return package;
    }

    private static ProjectNode EnsureFlowNode(AutoflowPackage package)
    {
        ProjectNode? flow = package.Nodes.FirstOrDefault(node => StringComparer.Ordinal.Equals(node.NodeId, package.ExecutionProfile?.EntrypointNodeId))
            ?? package.Nodes.FirstOrDefault(node => string.Equals(node.Kind, ProjectNodeKinds.Flow, StringComparison.OrdinalIgnoreCase));
        if (flow is not null)
        {
            package.ExecutionProfile ??= new ExecutionProfile();
            package.ExecutionProfile.EntrypointNodeId = flow.NodeId;
            return flow;
        }

        ProjectNode root = package.Nodes.FirstOrDefault(node => string.IsNullOrWhiteSpace(node.ParentNodeId))
            ?? new ProjectNode { NodeId = "root", Kind = ProjectNodeKinds.Folder, Name = package.Metadata?.Name ?? "项目" };
        if (!package.Nodes.Contains(root))
        {
            package.Nodes.Add(root);
        }

        flow = new ProjectNode
        {
            NodeId = "flow",
            ParentNodeId = root.NodeId,
            Kind = ProjectNodeKinds.Flow,
            Name = package.Metadata?.Name ?? "流程"
        };
        package.Nodes.Add(flow);
        package.ExecutionProfile = new ExecutionProfile { EntrypointNodeId = flow.NodeId };
        return flow;
    }

    private static FlowStep AddStep(FlowNodeViewModel editorNode)
    {
        return new FlowStep
        {
            StepId = editorNode.StepId,
            Name = editorNode.Title
        };
    }

    private static Dictionary<string, JsonElement> ToJsonParameters(FlowNodeViewModel editorNode)
    {
        ComponentDefinition? definition = ResolveComponentDefinition(editorNode.ComponentId, editorNode.ClassName);
        return editorNode.Parameters.ToDictionary(
            parameter => parameter.Key,
            parameter => CreateJsonParameter(definition, parameter.Key, parameter.Value),
            StringComparer.Ordinal);
    }

    private static JsonElement CreateJsonParameter(ComponentDefinition? definition, string name, string value)
    {
        string? type = definition?.Schema.Parameters.TryGetValue(name, out ComponentParameter? parameter) == true
            ? parameter.Type
            : null;

        return type?.ToLowerInvariant() switch
        {
            "integer" when int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int intValue)
                => JsonSerializer.SerializeToElement(intValue),
            "number" when decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal decimalValue)
                => JsonSerializer.SerializeToElement(decimalValue),
            "boolean" when bool.TryParse(value, out bool boolValue)
                => JsonSerializer.SerializeToElement(boolValue),
            "array" => CreateStructuredJsonParameter(value, JsonValueKind.Array),
            "object" => CreateStructuredJsonParameter(value, JsonValueKind.Object),
            "any" => CreateAnyJsonParameter(value),
            _ when decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal fallbackNumber)
                => JsonSerializer.SerializeToElement(fallbackNumber),
            _ => JsonSerializer.SerializeToElement(value)
        };
    }

    private static JsonElement CreateStructuredJsonParameter(string value, JsonValueKind expectedKind)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(value);
            return document.RootElement.ValueKind == expectedKind
                ? JsonSerializer.SerializeToElement(document.RootElement)
                : JsonSerializer.SerializeToElement(value);
        }
        catch (JsonException)
        {
            return JsonSerializer.SerializeToElement(value);
        }
    }

    private static JsonElement CreateAnyJsonParameter(string value)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(value);
            return JsonSerializer.SerializeToElement(document.RootElement);
        }
        catch (JsonException)
        {
            return JsonSerializer.SerializeToElement(value);
        }
    }

    private static ComponentDefinition? ResolveComponentDefinition(string? componentId, string? className)
    {
        foreach (string? candidate in new[] { componentId, ClassNameToComponentId(className) })
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            try
            {
                return BuiltInComponentRegistry.Default.Resolve(candidate).Definition;
            }
            catch (ArgumentException)
            {
            }
            catch (UnknownComponentException)
            {
            }
            catch (AmbiguousComponentAliasException)
            {
            }
        }

        return null;
    }

    private static string? ClassNameToComponentId(string? className)
    {
        if (string.IsNullOrWhiteSpace(className))
        {
            return null;
        }

        int lastDot = className.LastIndexOf('.');
        string candidate = lastDot >= 0 && lastDot < className.Length - 1
            ? className[(lastDot + 1)..]
            : className;
        var builder = new System.Text.StringBuilder(candidate.Length + 4);
        for (var index = 0; index < candidate.Length; index++)
        {
            char character = candidate[index];
            if (!char.IsLetterOrDigit(character))
            {
                if (builder.Length > 0 && builder[^1] != '-')
                {
                    builder.Append('-');
                }

                continue;
            }

            if (char.IsUpper(character)
                && index > 0
                && builder.Length > 0
                && builder[^1] != '-'
                && (char.IsLower(candidate[index - 1])
                    || char.IsDigit(candidate[index - 1])
                    || index + 1 < candidate.Length && char.IsLower(candidate[index + 1])))
            {
                builder.Append('-');
            }

            builder.Append(char.ToLowerInvariant(character));
        }

        return builder.ToString().Trim('-');
    }

    private static AutoflowPackage CreateDefaultPackage(string projectName)
    {
        string packageId = SanitizePackageId(projectName);
        return new AutoflowPackage
        {
            PackageId = packageId,
            Metadata = new PackageMetadata { Name = projectName, Version = "1.0.0" },
            Nodes =
            [
                new ProjectNode { NodeId = "root", Kind = ProjectNodeKinds.Folder, Name = projectName },
                new ProjectNode
                {
                    NodeId = "flow",
                    ParentNodeId = "root",
                    Kind = ProjectNodeKinds.Flow,
                    Name = projectName,
                    Steps =
                    [
                        new FlowStep
                        {
                            StepId = "log",
                            Name = "空项目",
                            Action = CreateComponentAction(
                                "log",
                                "AutoTinyClone.Components.Log",
                                new Dictionary<string, JsonElement>
                                {
                                    ["message"] = JsonSerializer.SerializeToElement("Hello AutoTiny")
                                })
                        }
                    ]
                }
            ],
            ExecutionProfile = new ExecutionProfile { EntrypointNodeId = "flow" }
        };
    }

    private static ActionSpec CreateComponentAction(string componentId, string className, IDictionary<string, JsonElement> parameters)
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

    private static string SanitizePackageId(string projectName)
    {
        string id = new string(projectName
            .Trim()
            .ToLowerInvariant()
            .Select(character => char.IsLetterOrDigit(character) ? character : '-')
            .ToArray())
            .Trim('-');
        return string.IsNullOrWhiteSpace(id) ? "untitled-flow" : id;
    }

    private static string InferRiskLevel(IReadOnlyList<DesktopRiskItem> riskItems)
    {
        return riskItems.Any(item => string.Equals(item.Severity, "High", StringComparison.OrdinalIgnoreCase))
            ? "High"
            : "Low";
    }

    private IReadOnlyList<string> CreatePendingActions()
    {
        if (!HasCurrentPlan)
        {
            return [];
        }

        return
        [
            $"核对计划 {LastPlanId} 与哈希 {LastPlanHash}。",
            $"确认影响范围“{_approvalScope ?? "desktop"}”符合预期后再执行。",
            "确认证据采集路径和审计包保留策略。"
        ];
    }

    private static IReadOnlyList<VisionCapabilityViewModel> CreateVisionCapabilities()
    {
        const string approvalBoundary = "高风险桌面视觉/输入能力：需审批；当前登记为安全占位，未接入真实键鼠、窗口消息或 OCR 驱动。";

        return
        [
            new VisionCapabilityViewModel("欧拉窗口插件", "窗口目标绑定、捕获后端选择、目标令牌校验", "已登记", approvalBoundary),
            new VisionCapabilityViewModel("后台窗口绑定", "按窗口选择器绑定目标，支持后续后台截图/OCR/点击计划", "已登记", "需审批；绑定目标必须通过同目标令牌和映射版本校验。"),
            new VisionCapabilityViewModel("截图识别", "按目标引用和识别区域生成截图采集计划", "已登记", "需审批；当前只暴露计划和证据边界，不直接抓屏。"),
            new VisionCapabilityViewModel("OCR 识字", "对目标区域执行文字识别的计划能力", "已登记", "需审批；当前未接真实 OCR 引擎，运行时不会伪造识别结果。"),
            new VisionCapabilityViewModel("找图点击", "按素材图片、阈值和目标引用生成找图点击计划", "已登记", "需审批；找图和点击都属于高风险桌面动作。"),
            new VisionCapabilityViewModel("颜色识别", "按区域与目标颜色生成颜色检测计划", "已登记", "需审批；当前只登记能力和参数架构。")
        ];
    }

    private static string DisplayStatus(string status)
    {
        return status switch
        {
            "ready" or "ok" => "就绪",
            "new" => "已新建",
            "open" => "已打开",
            "saved" => "已保存",
            "preview" => "已预览",
            "validated" => "已校验",
            "approved" => "已审批",
            "queued" => "已入队",
            "completed" => "已完成",
            "failed" => "失败",
            "error" => "错误",
            "dirty" => "有未保存变更",
            "waiting_approval" => "等待审批",
            "missing_plan" => "缺少计划",
            _ when string.IsNullOrWhiteSpace(status) => "未知",
            _ => status
        };
    }

    private static string DisplayOlaProvider(string provider)
    {
        return provider switch
        {
            "Mock" => "模拟",
            "Unavailable" => "未配置",
            "RealCom" => "官方 COM",
            "RealDll" => "官方 DLL",
            _ when string.IsNullOrWhiteSpace(provider) => "未知",
            _ => provider
        };
    }

    private static DesktopFacadeResponse ErrorResponse(string status, string message)
    {
        return new DesktopFacadeResponse(status, message, null, null, null, null, [], [], IsError: true);
    }

    private void RaiseCommandStates()
    {
        NewCommand?.RaiseCanExecuteChanged();
        OpenCommand?.RaiseCanExecuteChanged();
        SaveCommand?.RaiseCanExecuteChanged();
        PreviewCommand?.RaiseCanExecuteChanged();
        ValidatePlanCommand?.RaiseCanExecuteChanged();
        ApproveCommand?.RaiseCanExecuteChanged();
        AddComponentCommand?.RaiseCanExecuteChanged();
        InsertComponentBeforeCommand?.RaiseCanExecuteChanged();
        InsertComponentAfterCommand?.RaiseCanExecuteChanged();
        RemoveStepCommand?.RaiseCanExecuteChanged();
        MoveStepUpCommand?.RaiseCanExecuteChanged();
        MoveStepDownCommand?.RaiseCanExecuteChanged();
        UndoStepCommand?.RaiseCanExecuteChanged();
        CopyStepCommand?.RaiseCanExecuteChanged();
        PasteStepCommand?.RaiseCanExecuteChanged();
        MoveStepToEndCommand?.RaiseCanExecuteChanged();
        WorkspaceActionCommand?.RaiseCanExecuteChanged();
        RunCommand?.RaiseCanExecuteChanged();
        RefreshStatusCommand?.RaiseCanExecuteChanged();
    }
}