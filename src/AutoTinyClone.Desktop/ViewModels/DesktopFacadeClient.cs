using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using AutoTinyClone.Components;
using AutoTinyClone.Core;
using AutoTinyClone.Persistence;
using AutoTinyClone.Service;
using AutoTinyClone.Service.Contracts;

using Microsoft.Extensions.Configuration;

namespace AutoTinyClone.Desktop.ViewModels;

public interface IDesktopFacadeClient
{
    DesktopFacadeResponse GetStatus();

    DesktopIntegrationStatus GetIntegrationStatus()
    {
        return DesktopIntegrationStatus.Unavailable();
    }

    DesktopFacadeResponse NewProject(string projectName);

    DesktopFacadeResponse OpenProject(string projectName);

    DesktopFacadeResponse Save(DesktopPackageSnapshot snapshot);

    DesktopFacadeResponse Preview(DesktopPackageSnapshot snapshot);

    DesktopFacadeResponse Validate(string planId, string planHash);

    DesktopFacadeResponse Approve(string planId, string planHash, IReadOnlyList<string> riskIds, string? scope);

    DesktopFacadeResponse QueueRun(string planId, string planHash);
}

public sealed record DesktopPackageSnapshot(string ProjectName, AutoflowPackage Package)
{
    public string FlowName => FindEntrypointFlow(Package)?.Name ?? ProjectName;

    public string ParameterSummary
    {
        get
        {
            ProjectNode? flow = FindEntrypointFlow(Package);
            if (flow is null || flow.Steps.Count == 0)
            {
                return "没有流程步骤";
            }

            return string.Join("; ", flow.Steps.Select(CreateStepSummary));
        }
    }

    private static string CreateStepSummary(FlowStep step)
    {
        string stepId = string.IsNullOrWhiteSpace(step.StepId) ? "unnamed-step" : step.StepId!;
        string parameters = step.Action?.Parameters.Count > 0
            ? string.Join(", ", step.Action.Parameters.Select(parameter => $"{parameter.Key}={ToDisplayValue(parameter.Value)}"))
            : "无参数";
        string enabled = IsStepEnabled(step) ? "已启用" : "已停用";
        return $"{stepId} {enabled} ({parameters})";
    }

    private static string ToDisplayValue(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "是",
            JsonValueKind.False => "否",
            _ => value.GetRawText()
        };
    }

    private static bool IsStepEnabled(FlowStep step)
    {
        if (step.ExtensionData.TryGetValue("enabled", out JsonElement enabled)
            && enabled.ValueKind == JsonValueKind.False)
        {
            return false;
        }

        if (step.ExtensionData.TryGetValue("disabled", out JsonElement disabled)
            && disabled.ValueKind == JsonValueKind.True)
        {
            return false;
        }

        return true;
    }

    private static ProjectNode? FindEntrypointFlow(AutoflowPackage package)
    {
        string? entrypointNodeId = package.ExecutionProfile?.EntrypointNodeId;
        return package.Nodes.FirstOrDefault(node => StringComparer.Ordinal.Equals(node.NodeId, entrypointNodeId))
            ?? package.Nodes.FirstOrDefault(node => string.Equals(node.Kind, ProjectNodeKinds.Flow, StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record DesktopFacadeResponse(
    string Status,
    string Message,
    string? PlanId,
    string? PlanHash,
    string? RunId,
    string? Scope,
    IReadOnlyList<string> RiskIds,
    IReadOnlyList<string> Evidence,
    bool IsError)
{
    public string RiskLevel { get; init; } = "Low";

    public IReadOnlyList<DesktopRiskItem> RiskItems { get; init; } = [];

    public IReadOnlyList<string> PendingActions { get; init; } = [];

    public DesktopRunResult? RunResult { get; init; }
}

public sealed record DesktopRiskItem(string Id, string Severity, string Description)
{
    public string SeverityDisplay => Severity switch
    {
        "High" => "高",
        "Medium" => "中",
        "Low" => "低",
        "Critical" => "严重",
        _ => Severity
    };
}

public sealed record DesktopRunEvidence(string Path, string Hash, DateTimeOffset CapturedAt);

public sealed record DesktopRunResult(
    string RunId,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    string PlanHash,
    IReadOnlyList<DesktopRunEvidence> Evidence,
    string? ErrorMessage);

public sealed record DesktopIntegrationStatus(
    string OlaProvider,
    bool OlaReady,
    string OlaMessage,
    string? OlaRuntimePath,
    int OlaFunctionCount,
    int OlaModuleCount,
    int AutoTinyCapabilityCount,
    bool RequireBackgroundInput,
    bool RejectForegroundMouseSteal)
{
    public static DesktopIntegrationStatus Unavailable()
    {
        return new DesktopIntegrationStatus(
            "Unavailable",
            false,
            "未配置官方欧拉 DLL/COM",
            null,
            OlaFunctionCatalog.Default.Functions.Count,
            OlaFunctionCatalog.Default.Modules.Count,
            AutoTinyCapabilityCatalog.Default.Capabilities.Count,
            RequireBackgroundInput: true,
            RejectForegroundMouseSteal: true);
    }
}

public sealed class ServiceBackedDesktopFacadeClient : IDesktopFacadeClient
{
    private readonly IAutoTinyCloneFacade _facade;
    private readonly Dictionary<string, DesktopPlanState> _plans = new(StringComparer.Ordinal);

    public ServiceBackedDesktopFacadeClient()
        : this(CreateFacade())
    {
    }

    public ServiceBackedDesktopFacadeClient(IAutoTinyCloneFacade facade)
    {
        _facade = facade;
    }

    public DesktopFacadeResponse GetStatus()
    {
        var health = _facade.GetHealth();
        var componentCount = _facade.GetComponents().Count;
        return Response(
            health.Status,
            $"服务门面已就绪；已注册 {componentCount} 个运行组件。");
    }

    public DesktopIntegrationStatus GetIntegrationStatus()
    {
        OlaRuntimeHealthResponse runtime = _facade.GetOlaRuntimeHealth();
        OlaCatalogResponse catalog = _facade.GetOlaCatalog();
        AutoTinyCapabilityResponse autoTiny = _facade.GetAutoTinyCapabilities();

        return new DesktopIntegrationStatus(
            runtime.Provider,
            runtime.IsReady,
            runtime.Message,
            runtime.RuntimePath,
            catalog.Functions.Count,
            catalog.Modules.Count,
            autoTiny.Capabilities.Count,
            RequireBackgroundInput: true,
            RejectForegroundMouseSteal: true);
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
        FacadeResult<PackageSaveResponse> result = Task.Run(
                () => _facade.SavePackageAsync(snapshot.Package))
            .GetAwaiter()
            .GetResult();
        if (result.Status != FacadeStatus.Ok)
        {
            return Response(
                "error",
                $"保存失败：{TranslateFacadeMessage(result.Message)}",
                isError: true);
        }

        return Response(
            "saved",
            $"已保存“{snapshot.ProjectName}”，服务包仓库已同步，参数摘要：{snapshot.ParameterSummary}。");
    }

    public DesktopFacadeResponse Preview(DesktopPackageSnapshot snapshot)
    {
        var request = new FlowPreviewRequest(CreateExecutableFlow(snapshot), "desktop.workbench");
        PreviewResponse preview = _facade.Preview(request);
        var riskItems = CreateRiskItems(preview.RiskIds, preview.HasSideEffects);
        var pendingActions = preview.HasSideEffects
            ? CreatePendingActions(preview.PlanId, preview.PlanHash, preview.Scope)
            : Array.Empty<string>();
        _plans[preview.PlanId] = new DesktopPlanState(
            preview.PlanId,
            preview.PlanHash,
            preview.Scope,
            preview.RiskIds,
            preview.HasSideEffects,
            riskItems,
            pendingActions);

        return Response(
            "preview",
            $"服务已生成预览计划 {preview.PlanId}：{snapshot.ParameterSummary}。",
            planId: preview.PlanId,
            planHash: preview.PlanHash,
            scope: preview.Scope,
            riskIds: preview.RiskIds,
            evidence: [$"服务计划哈希：{preview.PlanHash}"],
            riskLevel: preview.HasSideEffects ? "High" : "Low",
            riskItems: riskItems,
            pendingActions: pendingActions);
    }

    public DesktopFacadeResponse Validate(string planId, string planHash)
    {
        FacadeResult<ValidationResponse> result = _facade.Validate(new ValidatePlanRequest(planId, planHash));
        if (result.Status != FacadeStatus.Ok)
        {
            return Response("error", $"校验失败：{TranslateFacadeMessage(result.Message)}", isError: true);
        }

        DesktopPlanState plan = GetPlan(planId, planHash);
        return Response(
            "validated",
            $"计划 {result.Value!.PlanId} 已锁定到哈希 {result.Value.PlanHash}。",
            planId: result.Value.PlanId,
            planHash: result.Value.PlanHash,
            scope: plan.Scope,
            riskIds: plan.RiskIds,
            evidence: [$"已记录计划 {result.Value.PlanId} 的校验锁。"],
            riskLevel: plan.RequiresApproval ? "High" : "Low",
            riskItems: plan.RiskItems,
            pendingActions: plan.PendingActions);
    }

    public DesktopFacadeResponse Approve(string planId, string planHash, IReadOnlyList<string> riskIds, string? scope)
    {
        FacadeResult<ApprovalResponse> result = _facade.Approve(new ApprovalRequest(
            planId,
            planHash,
            riskIds,
            scope));
        if (result.Status != FacadeStatus.Ok)
        {
            return Response("error", $"审批失败：{TranslateFacadeMessage(result.Message)}", isError: true);
        }

        DesktopPlanState plan = GetPlan(planId, planHash);
        return Response(
            "approved",
            $"计划 {result.Value!.PlanId} 已审批通过。",
            planId: result.Value.PlanId,
            planHash: result.Value.PlanHash,
            scope: result.Value.Scope,
            riskIds: result.Value.RiskIds,
            evidence: [$"已记录审批单 {result.Value.ApprovalId}。"],
            riskLevel: plan.RequiresApproval ? "High" : "Low",
            riskItems: plan.RiskItems,
            pendingActions: []);
    }

    public DesktopFacadeResponse QueueRun(string planId, string planHash)
    {
        DateTimeOffset startedAt = DateTimeOffset.UtcNow;
        FacadeResult<RunResponse> result = Task.Run(
                () => _facade.RunAsync(new RunRequest(planId, planHash)))
            .GetAwaiter()
            .GetResult();
        DateTimeOffset finishedAt = DateTimeOffset.UtcNow;
        DesktopPlanState plan = GetPlan(planId, planHash);

        if (result.Status == FacadeStatus.WaitingApproval)
        {
            return Response(
                "waiting_approval",
                $"运行等待审批：{TranslateFacadeMessage(result.Message)}",
                planId: planId,
                planHash: planHash,
                scope: plan.Scope,
                riskIds: plan.RiskIds,
                riskLevel: "High",
                riskItems: plan.RiskItems,
                pendingActions: plan.PendingActions);
        }

        if (result.Status != FacadeStatus.Ok)
        {
            return Response("error", $"运行被拒绝：{TranslateFacadeMessage(result.Message)}", planId: planId, planHash: planHash, isError: true);
        }

        EvidenceResponse? evidenceResponse = _facade.GetEvidence(result.Value!.RunId).Value;
        IReadOnlyList<DesktopRunEvidence> evidence = evidenceResponse?.Items
            .Select(item => ToRunEvidence(item, finishedAt))
            .ToArray() ?? [];
        string? failureReason = result.Value.Status.Equals("failed", StringComparison.OrdinalIgnoreCase)
            ? GetFailureReason(result.Value.RunId, evidence)
            : null;
        var runResult = new DesktopRunResult(
            result.Value.RunId,
            result.Value.Status,
            startedAt,
            finishedAt,
            planHash,
            evidence,
            failureReason);
        IReadOnlyList<string> responseEvidence = CreateRunEvidenceLines(evidence, failureReason);

        return Response(
            result.Value.Status,
            failureReason is null
                ? $"运行 {result.Value.RunId} 已通过服务运行时完成。"
                : $"运行 {result.Value.RunId} 失败：{failureReason}",
            planId: result.Value.PlanId,
            planHash: planHash,
            runId: result.Value.RunId,
            scope: plan.Scope,
            riskIds: plan.RiskIds,
            evidence: responseEvidence,
            riskLevel: plan.RequiresApproval ? "High" : "Low",
            riskItems: plan.RiskItems,
            runResult: runResult);
    }

    private static IAutoTinyCloneFacade CreateFacade()
    {
        var eventStream = new RunEventStream();
        var storageRoot = Path.Combine(
            Path.GetTempPath(),
            "AutoTinyClone",
            "DesktopPackageStorage",
            Guid.NewGuid().ToString("N"));

        return new AutoTinyCloneFacade(
            new PreviewService(),
            new ValidationService(),
            new ApprovalService(),
            new ExecutionQueue(eventStream),
            eventStream,
            new FileAutoflowPackageRepository(storageRoot),
            CreateConfiguration());
    }

    private static IConfiguration CreateConfiguration()
    {
        return new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.local.json", optional: true)
            .AddEnvironmentVariables()
            .Build();
    }

    private static JsonElement CreateExecutableFlow(DesktopPackageSnapshot snapshot)
    {
        ProjectNode? flow = FindEntrypointFlow(snapshot.Package);
        var packageMetadata = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["schemaVersion"] = snapshot.Package.SchemaVersion,
            ["packageId"] = snapshot.Package.PackageId,
            ["name"] = snapshot.Package.Metadata?.Name ?? snapshot.ProjectName,
            ["version"] = snapshot.Package.Metadata?.Version,
            ["flowName"] = snapshot.FlowName,
            ["entrypointNodeId"] = snapshot.Package.ExecutionProfile?.EntrypointNodeId
        };
        var executable = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["package"] = packageMetadata,
            ["invocations"] = (flow?.Steps ?? [])
                .Select(CreateInvocation)
                .ToArray()
        };

        return JsonSerializer.SerializeToElement(executable);
    }

    private static Dictionary<string, object?> CreateInvocation(FlowStep step)
    {
        var invocation = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["name"] = ResolveComponentName(step),
            ["disabled"] = !IsStepEnabled(step),
            ["parameters"] = step.Action?.Parameters ?? new Dictionary<string, JsonElement>()
        };

        if (!string.IsNullOrWhiteSpace(step.StepId))
        {
            invocation["stepId"] = step.StepId;
        }

        if (!string.IsNullOrWhiteSpace(step.Name))
        {
            invocation["title"] = step.Name;
        }

        if (!string.IsNullOrWhiteSpace(step.Action?.ClassName))
        {
            invocation["actionClassName"] = step.Action.ClassName;
        }

        if (!string.IsNullOrWhiteSpace(step.Action?.ComponentVersion))
        {
            invocation["componentVersion"] = step.Action.ComponentVersion;
        }

        if (step.Children.Count > 0)
        {
            invocation["children"] = step.Children
                .Select(CreateInvocation)
                .ToArray();
        }

        return invocation;
    }

    private static string ResolveComponentName(FlowStep step)
    {
        return ReadComponentName(step.Action?.ExtensionData)
            ?? ReadComponentName(step.ExtensionData)
            ?? ResolveClassName(step.Action?.ClassName)
            ?? "unknown";
    }

    private static string? ReadComponentName(IDictionary<string, JsonElement>? extensionData)
    {
        if (extensionData?.TryGetValue("component", out JsonElement component) != true)
        {
            return null;
        }

        return component.ValueKind switch
        {
            JsonValueKind.String => component.GetString(),
            JsonValueKind.Object when TryGetJsonString(component, "name", out string? name) => name,
            JsonValueKind.Object when TryGetJsonString(component, "className", out string? className) => ResolveClassName(className),
            _ => null
        };
    }

    private static string? ResolveClassName(string? className)
    {
        if (string.IsNullOrWhiteSpace(className))
        {
            return null;
        }

        string trimmed = className.Trim();
        if (TryResolveRegistryName(trimmed, out string? canonicalName))
        {
            return canonicalName;
        }

        int lastDot = trimmed.LastIndexOf('.');
        string candidate = lastDot >= 0 && lastDot < trimmed.Length - 1
            ? trimmed[(lastDot + 1)..]
            : trimmed;
        string kebabCandidate = ToKebabIdentifier(candidate);
        return TryResolveRegistryName(kebabCandidate, out canonicalName)
            ? canonicalName
            : kebabCandidate;
    }

    private static bool TryResolveRegistryName(string name, out string? canonicalName)
    {
        try
        {
            canonicalName = BuiltInComponentRegistry.Default.Resolve(name).Definition.CanonicalName;
            return true;
        }
        catch (ArgumentException)
        {
            canonicalName = null;
            return false;
        }
        catch (UnknownComponentException)
        {
            canonicalName = null;
            return false;
        }
        catch (AmbiguousComponentAliasException)
        {
            canonicalName = null;
            return false;
        }
    }

    private static string ToKebabIdentifier(string value)
    {
        var builder = new StringBuilder(value.Length + 4);
        for (var index = 0; index < value.Length; index++)
        {
            char character = value[index];
            if (character is '-' or '_')
            {
                if (builder.Length > 0 && builder[^1] != '-')
                {
                    builder.Append('-');
                }

                continue;
            }

            if (!char.IsLetterOrDigit(character))
            {
                continue;
            }

            if (char.IsUpper(character)
                && index > 0
                && builder.Length > 0
                && builder[^1] != '-'
                && (char.IsLower(value[index - 1])
                    || char.IsDigit(value[index - 1])
                    || index + 1 < value.Length && char.IsLower(value[index + 1])))
            {
                builder.Append('-');
            }

            builder.Append(char.ToLowerInvariant(character));
        }

        return builder.ToString().Trim('-');
    }

    private static bool TryGetJsonString(JsonElement element, string propertyName, out string? value)
    {
        if (element.TryGetProperty(propertyName, out JsonElement property)
            && property.ValueKind == JsonValueKind.String)
        {
            value = property.GetString();
            return !string.IsNullOrWhiteSpace(value);
        }

        value = null;
        return false;
    }

    private string GetFailureReason(string runId, IReadOnlyList<DesktopRunEvidence> evidence)
    {
        RunEvent? failedEvent = _facade.GetEvents(runId)
            .Where(runEvent => string.Equals(runEvent.Type, "failed", StringComparison.OrdinalIgnoreCase)
                || string.Equals(runEvent.Type, "error", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(runEvent => runEvent.Timestamp)
            .FirstOrDefault();
        if (failedEvent is not null && !string.IsNullOrWhiteSpace(failedEvent.Message))
        {
            return TranslateFacadeMessage(failedEvent.Message);
        }

        DesktopRunEvidence? failureEvidence = evidence.FirstOrDefault(item =>
            item.Path.Contains("failure", StringComparison.OrdinalIgnoreCase)
            || item.Path.Contains("error", StringComparison.OrdinalIgnoreCase));
        return failureEvidence is null
            ? $"运行 {runId} 失败；服务没有返回详细失败事件。"
            : $"失败证据已采集到 {failureEvidence.Path}。";
    }

    private static IReadOnlyList<string> CreateRunEvidenceLines(
        IReadOnlyList<DesktopRunEvidence> evidence,
        string? failureReason)
    {
        var lines = evidence
            .Select(item => $"证据包：{item.Path} {item.Hash}")
            .ToList();
        if (!string.IsNullOrWhiteSpace(failureReason))
        {
            lines.Add($"失败原因：{failureReason}");
        }

        return lines;
    }

    private static ProjectNode? FindEntrypointFlow(AutoflowPackage package)
    {
        string? entrypointNodeId = package.ExecutionProfile?.EntrypointNodeId;
        return package.Nodes.FirstOrDefault(node => StringComparer.Ordinal.Equals(node.NodeId, entrypointNodeId))
            ?? package.Nodes.FirstOrDefault(node => string.Equals(node.Kind, ProjectNodeKinds.Flow, StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<FlowStep> EnumerateSteps(IEnumerable<FlowStep> steps)
    {
        foreach (FlowStep step in steps)
        {
            yield return step;
            foreach (FlowStep child in EnumerateSteps(step.Children))
            {
                yield return child;
            }
        }
    }

    private static bool IsStepEnabled(FlowStep step)
    {
        if (step.ExtensionData.TryGetValue("enabled", out JsonElement enabled)
            && enabled.ValueKind == JsonValueKind.False)
        {
            return false;
        }

        if (step.ExtensionData.TryGetValue("disabled", out JsonElement disabled)
            && disabled.ValueKind == JsonValueKind.True)
        {
            return false;
        }

        return true;
    }

    private static string CreateStepExecutionSummary(DesktopPackageSnapshot snapshot, FlowStep step, bool enabled)
    {
        var canonical = new
        {
            snapshot.ProjectName,
            FlowName = snapshot.FlowName,
            StepId = step.StepId,
            step.ParentStepId,
            step.Name,
            Enabled = enabled,
            ActionClassName = step.Action?.ClassName,
            ActionComponentVersion = step.Action?.ComponentVersion,
            Parameters = step.Action?.Parameters ?? new Dictionary<string, JsonElement>()
        };
        return JsonSerializer.Serialize(canonical);
    }

    private DesktopPlanState GetPlan(string planId, string planHash)
    {
        return _plans.TryGetValue(planId, out DesktopPlanState? plan)
            && StringComparer.Ordinal.Equals(plan.PlanHash, planHash)
            ? plan
            : new DesktopPlanState(
                planId,
                planHash,
                "desktop.workbench",
                ["automation.execute"],
                RequiresApproval: true,
                CreateRiskItems(["automation.execute"], hasSideEffects: true),
                CreatePendingActions(planId, planHash, "desktop.workbench"));
    }

    private static IReadOnlyList<DesktopRiskItem> CreateRiskItems(IReadOnlyList<string> riskIds, bool hasSideEffects)
    {
        if (riskIds.Count == 0)
        {
            return hasSideEffects
                ? [new DesktopRiskItem("side-effects", "High", "服务预览报告该计划存在副作用。")]
                : [];
        }

        return riskIds.Select(riskId =>
            new DesktopRiskItem(
                riskId,
                riskId.Contains("execute", StringComparison.OrdinalIgnoreCase) ? "High" : "Medium",
                riskId switch
                {
                    "automation.execute" => "执行会写入服务沙箱，需要操作员明确审批。",
                    _ => $"服务门面返回的风险标记：{riskId}。"
                })).ToArray();
    }

    private static DesktopRunEvidence ToRunEvidence(string item, DateTimeOffset capturedAt)
    {
        string[] parts = item.Split(':', 3);
        if (parts.Length == 3)
        {
            return new DesktopRunEvidence(parts[1], PrefixSha256(parts[2]), capturedAt);
        }

        return new DesktopRunEvidence(item, PrefixSha256(ComputeHash(item)), capturedAt);
    }

    private static string PrefixSha256(string hash)
    {
        return hash.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
            ? hash
            : $"sha256:{hash}";
    }

    private static string ComputeHash(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    private static string SanitizePathPart(string value)
    {
        string candidate = string.IsNullOrWhiteSpace(value) ? "untitled-flow" : value.Trim();
        var builder = new StringBuilder(candidate.Length);
        foreach (char character in candidate)
        {
            builder.Append(char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '-');
        }

        return builder.ToString().Trim('-').ToLowerInvariant();
    }

    private static IReadOnlyList<string> CreatePendingActions(string planId, string planHash, string? scope)
    {
        return
        [
            $"核对计划 {planId} 与哈希 {planHash}。",
            $"确认影响范围“{scope ?? "desktop.workbench"}”符合预期后再执行。",
            "确认服务沙箱写入和证据包保留策略。"
        ];
    }

    private static string TranslateFacadeMessage(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return "服务没有返回详细原因。";
        }

        return message switch
        {
            "Unknown planId." => "未知计划编号。",
            "planHash does not match the locked plan." => "计划哈希与已锁定计划不一致。",
            "Plan must be validated before run." => "运行前必须先校验计划。",
            _ when message.Contains("Click selector", StringComparison.OrdinalIgnoreCase)
                && message.Contains("was not found", StringComparison.OrdinalIgnoreCase)
                => message.Replace("Click selector", "点击选择器", StringComparison.OrdinalIgnoreCase)
                    .Replace("was not found.", "未找到。", StringComparison.OrdinalIgnoreCase),
            _ => message
        };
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

    private sealed record DesktopPlanState(
        string PlanId,
        string PlanHash,
        string Scope,
        IReadOnlyList<string> RiskIds,
        bool RequiresApproval,
        IReadOnlyList<DesktopRiskItem> RiskItems,
        IReadOnlyList<string> PendingActions);
}

public sealed class DesktopSimulatorFacadeClient : IDesktopFacadeClient
{
    private int _previewCount;
    private string? _planId;
    private string? _planHash;
    private bool _validated;
    private bool _approved;
    private IReadOnlyList<string> _riskIds = [];
    private string? _scope;

    public DesktopFacadeResponse GetStatus()
    {
        return Response(
            "ready",
            "内部桌面模拟器已就绪；服务门面可访问；真实运行驱动未连接。");
    }

    public DesktopFacadeResponse NewProject(string projectName)
    {
        ClearPlan();
        return Response("new", $"已新建项目“{projectName}”。");
    }

    public DesktopFacadeResponse OpenProject(string projectName)
    {
        ClearPlan();
        return Response("open", $"已在模拟器中打开项目“{projectName}”。");
    }

    public DesktopFacadeResponse Save(DesktopPackageSnapshot snapshot)
    {
        return Response("saved", $"已保存“{snapshot.ProjectName}”，参数摘要：{snapshot.ParameterSummary}。");
    }

    public DesktopFacadeResponse Preview(DesktopPackageSnapshot snapshot)
    {
        _previewCount++;
        _planId = $"desktop-plan-{_previewCount:000}";
        _planHash = $"sha256:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(PackageJsonSerializer.Serialize(snapshot.Package)))).ToLowerInvariant()}";
        _scope = "desktop.simulator.internal";
        _riskIds = ["desktop-simulator", "approval-required"];
        _validated = false;
        _approved = false;
        var riskItems = CreateRiskItems(_riskIds);

        return Response(
            "preview",
            $"已生成预览计划 {_planId}：{snapshot.ParameterSummary}。",
            planId: _planId,
            planHash: _planHash,
            scope: _scope,
            riskIds: _riskIds,
            evidence: [$"已采集流程“{snapshot.FlowName}”的模拟器包快照。"],
            riskLevel: "High",
            riskItems: riskItems,
            pendingActions: CreatePendingActions(_planId, _planHash, _scope));
    }

    public DesktopFacadeResponse Validate(string planId, string planHash)
    {
        if (!MatchesPlan(planId, planHash))
        {
            return Response("error", "校验失败：预览计划缺失或已过期。", isError: true);
        }

        _validated = true;
        _approved = false;
        return Response(
            "validated",
            $"计划 {planId} 已锁定到哈希 {planHash}。",
            planId: _planId,
            planHash: _planHash,
            scope: _scope,
            riskIds: _riskIds,
            evidence: [$"已记录计划 {planId} 的校验锁。"],
            riskLevel: "High",
            riskItems: CreateRiskItems(_riskIds),
            pendingActions: CreatePendingActions(planId, planHash, _scope));
    }

    public DesktopFacadeResponse Approve(string planId, string planHash, IReadOnlyList<string> riskIds, string? scope)
    {
        if (!MatchesPlan(planId, planHash) || !_validated)
        {
            return Response("error", "审批失败：请先校验当前预览计划。", isError: true);
        }

        _approved = true;
        return Response(
            "approved",
            $"计划 {planId} 已审批通过。",
            planId: _planId,
            planHash: _planHash,
            scope: scope ?? _scope,
            riskIds: riskIds,
            evidence: [$"已接受计划 {planId} 的审批挑战。"],
            riskLevel: "High",
            riskItems: CreateRiskItems(riskIds),
            pendingActions: []);
    }

    public DesktopFacadeResponse QueueRun(string planId, string planHash)
    {
        if (!MatchesPlan(planId, planHash) || !_validated)
        {
            return Response("error", "运行被拒绝：请先校验当前预览计划。", isError: true);
        }

        if (!_approved)
        {
            return Response("waiting_approval", "运行正在等待审批。", planId: _planId, planHash: _planHash);
        }

        string runId = $"desktop-run-{_previewCount:000}";
        DateTimeOffset startedAt = DateTimeOffset.UtcNow.AddMilliseconds(-250);
        DateTimeOffset finishedAt = DateTimeOffset.UtcNow;
        string evidencePath = $"evidence/{runId}/summary.json";
        string evidenceHash = $"sha256:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{runId}:{planHash}:{evidencePath}"))).ToLowerInvariant()}";
        var runResult = new DesktopRunResult(
            runId,
            "completed",
            startedAt,
            finishedAt,
            planHash,
            [new DesktopRunEvidence(evidencePath, evidenceHash, finishedAt)],
            ErrorMessage: null);

        return Response(
            "completed",
            $"运行 {runId} 已通过内部桌面模拟器完成。",
            planId: _planId,
            planHash: _planHash,
            runId: runId,
            scope: _scope,
            riskIds: _riskIds,
            evidence: [$"证据包：{evidencePath}", $"证据哈希：{evidenceHash}"],
            riskLevel: "High",
            riskItems: CreateRiskItems(_riskIds),
            runResult: runResult);
    }

    private bool MatchesPlan(string planId, string planHash)
    {
        return StringComparer.Ordinal.Equals(_planId, planId)
            && StringComparer.Ordinal.Equals(_planHash, planHash);
    }

    private void ClearPlan()
    {
        _planId = null;
        _planHash = null;
        _validated = false;
        _approved = false;
        _riskIds = [];
        _scope = null;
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

    private static IReadOnlyList<DesktopRiskItem> CreateRiskItems(IReadOnlyList<string> riskIds)
    {
        if (riskIds.Count == 0)
        {
            return [];
        }

        return riskIds.Select(riskId =>
            new DesktopRiskItem(
                riskId,
                riskId.Contains("approval", StringComparison.OrdinalIgnoreCase) ? "High" : "Medium",
                riskId switch
                {
                    "approval-required" => "执行可能影响桌面状态，需要操作员明确审批。",
                    "desktop-simulator" => "内部模拟器不能证明真实运行驱动会执行同一计划。",
                    _ => $"门面返回的风险标记：{riskId}。"
                })).ToArray();
    }

    private static IReadOnlyList<string> CreatePendingActions(string planId, string planHash, string? scope)
    {
        return
        [
            $"核对计划 {planId} 与哈希 {planHash}。",
            $"确认影响范围“{scope ?? "desktop"}”符合预期后再执行。",
            "确认证据采集路径和审计包保留策略。"
        ];
    }
}