using System.Collections.ObjectModel;
using System.Text.Json;

using AutoTinyClone.Core;

namespace AutoTinyClone.Desktop.ViewModels;

public sealed class FlowEditorViewModel : ObservableObject
{
    private FlowNodeViewModel? _selectedNode;
    private FlowNodeViewModel? _clipboardNode;
    private readonly Stack<FlowEditorSnapshot> _undo = new();
    private bool _hasValidatedPlan;
    private string _parameterSummary = "消息内容=AutoTinyClone 桌面工作台启动";

    public FlowEditorViewModel()
    {
        Nodes.Add(new FlowNodeViewModel("start", "触发器", "手动启动", "就绪"));
        Nodes.Add(new FlowNodeViewModel(
            "log",
            "组件",
            "记录启动日志",
            "已配置",
            "log",
            "AutoTinyClone.Components.Log",
            "1.0.0",
            componentId: "log",
            parameters: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["message"] = "AutoTinyClone 桌面工作台启动"
            }));
        Nodes.Add(new FlowNodeViewModel(
            "write-evidence",
            "组件",
            "写入结果文件",
            "已配置",
            "write-evidence",
            "AutoTinyClone.Components.FileWrite",
            "1.0.0",
            componentId: "file-write",
            parameters: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["path"] = "outputs/desktop-workbench/result.txt",
                ["content"] = "自动化运行已完成"
            }));
        Nodes.Add(new FlowNodeViewModel("approve", "审批", "运行前预览", "需要校验"));
        Nodes.Add(new FlowNodeViewModel("evidence", "证据", "采集审计包", "等待中"));

        Links.Add("手动启动 -> 记录启动日志");
        Links.Add("记录启动日志 -> 写入结果文件");
        Links.Add("写入结果文件 -> 运行前预览");
        Links.Add("运行前预览 -> 采集审计包");

        SelectedNode = Nodes[1];
    }

    public ObservableCollection<FlowNodeViewModel> Nodes { get; } = [];

    public ObservableCollection<string> Links { get; } = [];

    public FlowNodeViewModel? SelectedNode
    {
        get => _selectedNode;
        set => SetProperty(ref _selectedNode, value);
    }

    public bool HasValidatedPlan
    {
        get => _hasValidatedPlan;
        set
        {
            if (SetProperty(ref _hasValidatedPlan, value))
            {
                OnPropertyChanged(nameof(PlanSummary));
            }
        }
    }

    public string ParameterSummary
    {
        get => _parameterSummary;
        private set
        {
            if (SetProperty(ref _parameterSummary, value))
            {
                OnPropertyChanged(nameof(PlanSummary));
            }
        }
    }

    public string PlanSummary => HasValidatedPlan
        ? $"已校验的服务后端桌面计划（{ParameterSummary}）"
        : $"未校验的服务后端桌面计划（{ParameterSummary}）";

    public IEnumerable<FlowNodeViewModel> EditableNodes => Nodes.Where(node => node.IsEditableStep);

    public bool CanRemoveSelectedStep => SelectedNode?.IsEditableStep == true && EditableNodes.Count() > 1;

    public bool CanRemoveStep(FlowNodeViewModel? node)
    {
        FlowNodeViewModel? target = ResolveEditableStep(node);
        return target is not null && EditableNodes.Count() > 1;
    }

    public bool CanMoveSelectedStepUp => SelectedNode?.IsEditableStep == true
        && Nodes.IndexOf(SelectedNode) > 0
        && Nodes[Nodes.IndexOf(SelectedNode) - 1].IsEditableStep;

    public bool CanMoveStepUp(FlowNodeViewModel? node)
    {
        FlowNodeViewModel? target = ResolveEditableStep(node);
        return target is not null
            && Nodes.IndexOf(target) > 0
            && Nodes[Nodes.IndexOf(target) - 1].IsEditableStep;
    }

    public bool CanMoveSelectedStepDown => SelectedNode?.IsEditableStep == true
        && Nodes.IndexOf(SelectedNode) >= 0
        && Nodes.IndexOf(SelectedNode) < Nodes.Count - 1
            && Nodes[Nodes.IndexOf(SelectedNode) + 1].IsEditableStep;

    public bool CanUndo => _undo.Count > 0;

    public bool CanCopy => SelectedNode?.IsEditableStep == true;

    public bool CanPaste => _clipboardNode is not null;

    public bool CanMoveStepDown(FlowNodeViewModel? node)
    {
        FlowNodeViewModel? target = ResolveEditableStep(node);
        return target is not null
            && Nodes.IndexOf(target) >= 0
            && Nodes.IndexOf(target) < Nodes.Count - 1
            && Nodes[Nodes.IndexOf(target) + 1].IsEditableStep;
    }

    public void SetParameterSummary(string parameterSummary)
    {
        ParameterSummary = parameterSummary;
    }

    public void ResetStatus()
    {
        HasValidatedPlan = false;
        SetNodeStatus("approve", "需要校验");
        SetNodeStatus("evidence", "等待中");
    }

    public void MarkPreviewed()
    {
        SetNodeStatus("approve", "已预览");
        SetNodeStatus("evidence", "就绪");
    }

    public void MarkValidated()
    {
        HasValidatedPlan = true;
        SetNodeStatus("approve", "已校验");
    }

    public void MarkApproved()
    {
        SetNodeStatus("approve", "已审批");
    }

    public void MarkQueued()
    {
        SetNodeStatus("evidence", "已入队");
    }

    public void MarkCompleted()
    {
        SetNodeStatus("evidence", "已完成");
    }

    public void MarkFailed()
    {
        SetNodeStatus("evidence", "失败");
    }

    public void LoadPackage(AutoflowPackage package)
    {
        Nodes.Clear();
        Links.Clear();

        ProjectNode? flow = FindEntrypointFlow(package);
        IList<FlowStep> steps = flow?.Steps ?? [];
        foreach (FlowStep step in steps)
        {
            string stepId = string.IsNullOrWhiteSpace(step.StepId)
                ? $"step-{Nodes.Count + 1}"
                : step.StepId!;
            string title = string.IsNullOrWhiteSpace(step.Name)
                ? ShortActionName(step.Action?.ClassName) ?? stepId
                : step.Name!;

            Nodes.Add(new FlowNodeViewModel(
                stepId,
                "组件",
                title,
                "已配置",
                stepId,
                step.Action?.ClassName,
                step.Action?.ComponentVersion,
                ComponentIdFromAction(step.Action),
                ToStringParameters(step.Action?.Parameters),
                step.ExtensionData.ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal)));
        }

        if (Nodes.Count == 0)
        {
            Nodes.Add(new FlowNodeViewModel("start", "触发器", flow?.Name ?? "手动启动", "就绪"));
        }

        Nodes.Add(new FlowNodeViewModel("approve", "审批", "运行前预览", "需要校验"));
        Nodes.Add(new FlowNodeViewModel("evidence", "证据", "采集审计包", "等待中"));
        RebuildLinks();
        SelectedNode = EditableNodes.FirstOrDefault() ?? Nodes.FirstOrDefault();
        ResetStatus();
    }

    public FlowNodeViewModel AddComponent(ComponentTemplateViewModel template)
    {
        return AddComponent(template, anchorNode: null, FlowInsertPosition.End);
    }

    public FlowNodeViewModel AddComponent(
        ComponentTemplateViewModel template,
        FlowNodeViewModel? anchorNode,
        FlowInsertPosition position)
    {
        RecordHistory();
        string stepId = CreateUniqueStepId(template.ComponentId);
        var node = new FlowNodeViewModel(
            stepId,
            "组件",
            template.DisplayName,
            "已配置",
            stepId,
            template.ActionClassName,
            "1.0.0",
            template.ComponentId,
            template.DefaultParameters);

        int insertIndex = ResolveInsertIndex(anchorNode, position);
        Nodes.Insert(insertIndex, node);
        RebuildLinks();
        SelectedNode = node;
        return node;
    }

    private int ResolveInsertIndex(FlowNodeViewModel? anchorNode, FlowInsertPosition position)
    {
        if (anchorNode?.IsEditableStep == true && Nodes.Contains(anchorNode) && position is FlowInsertPosition.Before or FlowInsertPosition.After)
        {
            int anchorIndex = Nodes.IndexOf(anchorNode);
            return position is FlowInsertPosition.Before ? anchorIndex : anchorIndex + 1;
        }

        int insertIndex = Nodes.ToList().FindIndex(item => string.Equals(item.Id, "approve", StringComparison.Ordinal));
        if (insertIndex < 0)
        {
            insertIndex = Nodes.Count;
        }

        return insertIndex;
    }

    public bool RemoveSelectedStep()
    {
        return RemoveStep(SelectedNode);
    }

    public bool RemoveStep(FlowNodeViewModel? node)
    {
        FlowNodeViewModel? target = ResolveEditableStep(node);
        if (target is null || !CanRemoveStep(target))
        {
            return false;
        }

        RecordHistory();
        SelectedNode = target;
        int index = Nodes.IndexOf(target);
        Nodes.RemoveAt(index);
        RebuildLinks();

        SelectedNode = Nodes
            .Take(index)
            .Reverse()
            .Concat(Nodes.Skip(index))
            .FirstOrDefault(node => node.IsEditableStep)
            ?? Nodes.FirstOrDefault();
        return true;
    }

    public bool MoveSelectedStepUp()
    {
        return MoveStep(SelectedNode, -1);
    }

    public bool MoveStepUp(FlowNodeViewModel? node)
    {
        return MoveStep(node, -1);
    }

    public bool MoveSelectedStepDown()
    {
        return MoveStep(SelectedNode, 1);
    }

    public bool MoveStepDown(FlowNodeViewModel? node)
    {
        return MoveStep(node, 1);
    }

    public void ApplyParametersToSelectedNode(IReadOnlyDictionary<string, string> parameters)
    {
        if (SelectedNode is null || string.IsNullOrWhiteSpace(SelectedNode.StepId))
        {
            return;
        }

        RecordHistory();
        SelectedNode.ReplaceParameters(parameters);
        SetParameterSummary(string.Join(", ", parameters.Select(parameter => $"{DisplayParameterName(parameter.Key)}={parameter.Value}")));
    }

    public bool Undo()
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        Restore(_undo.Pop());
        return true;
    }

    public bool CopySelectedStep()
    {
        FlowNodeViewModel? target = ResolveEditableStep(SelectedNode);
        if (target is null)
        {
            return false;
        }

        _clipboardNode = CloneNode(target);
        return true;
    }

    public bool PasteStep()
    {
        if (_clipboardNode is null)
        {
            return false;
        }

        RecordHistory();
        FlowNodeViewModel node = CloneNode(_clipboardNode, CreateUniqueStepId(_clipboardNode.ComponentId ?? "step"));
        int insertIndex = ResolveInsertIndex(SelectedNode, FlowInsertPosition.After);
        Nodes.Insert(insertIndex, node);
        SelectedNode = node;
        RebuildLinks();
        return true;
    }

    public bool MoveSelectedStepToEnd()
    {
        FlowNodeViewModel? target = ResolveEditableStep(SelectedNode);
        if (target is null)
        {
            return false;
        }

        int current = Nodes.IndexOf(target);
        int end = Nodes.ToList().FindIndex(node => string.Equals(node.Id, "approve", StringComparison.Ordinal));
        end = end < 0 ? Nodes.Count - 1 : end - 1;
        if (current < 0 || current == end)
        {
            return false;
        }

        RecordHistory();
        Nodes.RemoveAt(current);
        int approveIndex = Nodes.ToList().FindIndex(node => string.Equals(node.Id, "approve", StringComparison.Ordinal));
        Nodes.Insert(approveIndex < 0 ? Nodes.Count : approveIndex, target);
        SelectedNode = target;
        RebuildLinks();
        return true;
    }

    private void SetNodeStatus(string id, string status)
    {
        FlowNodeViewModel? node = Nodes.FirstOrDefault(candidate => StringComparer.Ordinal.Equals(candidate.Id, id));
        if (node is not null)
        {
            node.Status = status;
        }
    }

    private void RebuildLinks()
    {
        Links.Clear();
        for (int index = 0; index < Nodes.Count - 1; index++)
        {
            Links.Add($"{Nodes[index].Title} -> {Nodes[index + 1].Title}");
        }

        OnPropertyChanged(nameof(EditableNodes));
    }

    private bool MoveStep(FlowNodeViewModel? node, int delta)
    {
        FlowNodeViewModel? target = ResolveEditableStep(node);
        if (target is null)
        {
            return false;
        }

        int index = Nodes.IndexOf(target);
        int targetIndex = index + delta;
        if (index < 0 || targetIndex < 0 || targetIndex >= Nodes.Count || !Nodes[targetIndex].IsEditableStep)
        {
            return false;
        }

        RecordHistory();
        Nodes.RemoveAt(index);
        Nodes.Insert(targetIndex, target);
        SelectedNode = target;
        RebuildLinks();
        return true;
    }

    private void RecordHistory()
    {
        _undo.Push(new FlowEditorSnapshot([.. Nodes.Select(node => CloneNode(node))], SelectedNode?.Id));
        while (_undo.Count > 100)
        {
            _undo.TrimExcess();
            break;
        }

        OnPropertyChanged(nameof(CanUndo));
    }

    private void Restore(FlowEditorSnapshot snapshot)
    {
        Nodes.Clear();
        foreach (FlowNodeViewModel node in snapshot.Nodes)
        {
            Nodes.Add(CloneNode(node));
        }

        RebuildLinks();
        SelectedNode = Nodes.FirstOrDefault(node => string.Equals(node.Id, snapshot.SelectedId, StringComparison.Ordinal))
            ?? EditableNodes.FirstOrDefault()
            ?? Nodes.FirstOrDefault();
        OnPropertyChanged(nameof(CanUndo));
    }

    private static FlowNodeViewModel CloneNode(FlowNodeViewModel source, string? replacementStepId = null)
    {
        string id = replacementStepId ?? source.Id;
        string? stepId = replacementStepId ?? source.StepId;
        return new FlowNodeViewModel(
            id,
            source.Kind,
            source.Title,
            source.Status,
            stepId,
            source.ClassName,
            source.ComponentVersion,
            source.ComponentId,
            source.Parameters,
            source.ExtensionData);
    }

    private FlowNodeViewModel? ResolveEditableStep(FlowNodeViewModel? node)
    {
        if (node?.IsEditableStep == true && Nodes.Contains(node))
        {
            return node;
        }

        return SelectedNode?.IsEditableStep == true && Nodes.Contains(SelectedNode)
            ? SelectedNode
            : null;
    }

    private string CreateUniqueStepId(string componentId)
    {
        string prefix = SanitizeStepId(componentId);
        for (var index = 1; index < 10_000; index++)
        {
            string candidate = $"{prefix}-{index:000}";
            if (!EditableNodes.Any(node => string.Equals(node.StepId, candidate, StringComparison.Ordinal)))
            {
                return candidate;
            }
        }

        return $"{prefix}-{Guid.NewGuid():N}";
    }

    private static string SanitizeStepId(string value)
    {
        string id = new string(value
            .Trim()
            .ToLowerInvariant()
            .Select(character => char.IsLetterOrDigit(character) ? character : '-')
            .ToArray())
            .Trim('-');
        return string.IsNullOrWhiteSpace(id) ? "step" : id;
    }

    private static ProjectNode? FindEntrypointFlow(AutoflowPackage package)
    {
        string? entrypointNodeId = package.ExecutionProfile?.EntrypointNodeId;
        return package.Nodes.FirstOrDefault(node => StringComparer.Ordinal.Equals(node.NodeId, entrypointNodeId))
            ?? package.Nodes.FirstOrDefault(node => string.Equals(node.Kind, ProjectNodeKinds.Flow, StringComparison.OrdinalIgnoreCase));
    }

    private static IReadOnlyDictionary<string, string> ToStringParameters(IEnumerable<KeyValuePair<string, JsonElement>>? parameters)
    {
        if (parameters is null)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        return parameters.ToDictionary(
            parameter => parameter.Key,
            parameter => ToStringValue(parameter.Value),
            StringComparer.Ordinal);
    }

    private static string ToStringValue(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => value.GetRawText()
        };
    }

    private static string? ShortActionName(string? className)
    {
        if (string.IsNullOrWhiteSpace(className))
        {
            return null;
        }

        int lastDot = className.LastIndexOf('.');
        return lastDot >= 0 && lastDot < className.Length - 1
            ? className[(lastDot + 1)..]
            : className;
    }

    private static string? ComponentIdFromAction(ActionSpec? action)
    {
        if (action?.ExtensionData.TryGetValue("component", out JsonElement component) == true
            && component.ValueKind == JsonValueKind.String)
        {
            return component.GetString();
        }

        return null;
    }

    private static string DisplayParameterName(string name)
    {
        return name switch
        {
            "retryDelaySeconds" => "重试延迟（秒）",
            "maxAttempts" => "最大尝试次数",
            "downloadFolder" => "下载目录",
            "apiToken" => "密钥引用",
            "message" => "消息内容",
            "folder" => "归档目录",
            _ => name
        };
    }
}

internal sealed record FlowEditorSnapshot(IReadOnlyList<FlowNodeViewModel> Nodes, string? SelectedId);

public enum FlowInsertPosition
{
    End,
    Before,
    After
}

public sealed class FlowNodeViewModel : ObservableObject
{
    private string _status;
    private readonly Dictionary<string, string> _parameters;

    public FlowNodeViewModel(
        string id,
        string kind,
        string title,
        string status,
        string? stepId = null,
        string? className = null,
        string? componentVersion = null,
        string? componentId = null,
        IReadOnlyDictionary<string, string>? parameters = null,
        IReadOnlyDictionary<string, JsonElement>? extensionData = null)
    {
        Id = id;
        Kind = kind;
        Title = title;
        _status = status;
        StepId = stepId;
        ClassName = className;
        ComponentVersion = componentVersion;
        ComponentId = componentId;
        _parameters = new Dictionary<string, string>(parameters ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        ExtensionData = new Dictionary<string, JsonElement>(extensionData ?? new Dictionary<string, JsonElement>(), StringComparer.Ordinal);
    }

    public string Id { get; }

    public string Kind { get; }

    public string Title { get; }

    public string? StepId { get; }

    public string? ClassName { get; }

    public string? ComponentVersion { get; }

    public string? ComponentId { get; }

    public bool IsEditableStep => !string.IsNullOrWhiteSpace(StepId);

    public IReadOnlyDictionary<string, string> Parameters => _parameters;

    public IReadOnlyDictionary<string, JsonElement> ExtensionData { get; }

    public string Status
    {
        get => _status;
        set => SetProperty(ref _status, value);
    }

    public void ReplaceParameters(IReadOnlyDictionary<string, string> parameters)
    {
        _parameters.Clear();
        foreach ((string key, string value) in parameters)
        {
            _parameters[key] = value;
        }
    }
}