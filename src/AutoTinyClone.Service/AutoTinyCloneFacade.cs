using System.Collections.Concurrent;
using System.Text.Json;

using AutoTinyClone.Components;
using AutoTinyClone.Core;
using AutoTinyClone.Persistence;
using AutoTinyClone.Service.Contracts;

using Microsoft.Extensions.Configuration;

using ContractOlaFunctionDescriptor = AutoTinyClone.Service.Contracts.OlaFunctionDescriptor;
using ContractOlaModuleDescriptor = AutoTinyClone.Service.Contracts.OlaModuleDescriptor;
using ContractOlaParameterDescriptor = AutoTinyClone.Service.Contracts.OlaParameterDescriptor;

namespace AutoTinyClone.Service;

public sealed class AutoTinyCloneFacade : IAutoTinyCloneFacade
{
    private readonly PreviewService _previewService;
    private readonly ValidationService _validationService;
    private readonly ApprovalService _approvalService;
    private readonly ExecutionQueue _executionQueue;
    private readonly RunEventStream _eventStream;
    private readonly IAutoflowPackageRepository _packageRepository;
    private readonly ConcurrentQueue<AuditRecord> _auditRecords = new();
    private readonly OlaRuntimeOptions _olaOptions;

    public AutoTinyCloneFacade(
        PreviewService previewService,
        ValidationService validationService,
        ApprovalService approvalService,
        ExecutionQueue executionQueue,
        RunEventStream eventStream,
        IAutoflowPackageRepository packageRepository,
        IConfiguration? configuration = null)
    {
        _previewService = previewService;
        _validationService = validationService;
        _approvalService = approvalService;
        _executionQueue = executionQueue;
        _eventStream = eventStream;
        _packageRepository = packageRepository;
        _olaOptions = CreateOlaOptions(configuration);
    }

    public HealthResponse GetHealth()
    {
        return new HealthResponse("ok");
    }

    public IReadOnlyList<ComponentDescriptor> GetComponents()
    {
        return BuiltInComponentRegistry.Default.Definitions
            .OrderBy(definition => definition.CanonicalName, StringComparer.Ordinal)
            .Select(definition => new ComponentDescriptor(
                definition.CanonicalName,
                ToDisplayName(definition),
                definition.Category,
                definition.Risk.Level.ToString(),
                definition.TargetRequirement.ToString(),
                definition.VerificationStatus.ToString()))
            .ToArray();
    }

    public IReadOnlyList<CapabilityDescriptor> GetCapabilities()
    {
        var baseCapabilities = new[]
        {
            new CapabilityDescriptor("preview", "生成无副作用的执行预览计划。", "none"),
            new CapabilityDescriptor("validate", "将已预览的 planId 锁定到对应 planHash。", "automation.execute"),
            new CapabilityDescriptor("run", "执行已校验的服务流程；高风险动作需要审批。", "automation.execute"),
            new CapabilityDescriptor(
                "ola-native-runtime",
                "欧拉官方函数目录已接入；未配置合法 DLL/COM 时返回 Unavailable，不伪造真实执行。",
                "automation.execute")
        };

        return baseCapabilities
            .Concat(AutoTinyCapabilityCatalog.Default.Capabilities.Select(capability => new CapabilityDescriptor(
                $"autotiny-{capability.Id}",
                capability.Description,
                capability.RiskLevel >= RiskLevel.High ? "automation.execute" : "none")))
            .ToArray();
    }

    public OlaCatalogResponse GetOlaCatalog()
    {
        var catalog = OlaFunctionCatalog.Default;
        return new OlaCatalogResponse(
            catalog.Modules.Select(ToServiceModule).ToArray(),
            catalog.Functions.Select(ToServiceFunction).ToArray());
    }

    public OlaRuntimeHealthResponse GetOlaRuntimeHealth()
    {
        IOlaRuntime runtime = OlaRuntimeFactory.Create(_olaOptions);
        try
        {
            var health = runtime.GetHealth();
            return new OlaRuntimeHealthResponse(
                health.Provider.ToString(),
                health.IsReady,
                health.Message,
                health.RuntimePath);
        }
        finally
        {
            if (runtime is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }

    public FacadeResult<ContractOlaFunctionDescriptor> GetOlaFunction(string apiName)
    {
        try
        {
            return FacadeResult<ContractOlaFunctionDescriptor>.Ok(
                ToServiceFunction(OlaFunctionCatalog.Default.GetByApiName(apiName)));
        }
        catch (UnknownComponentException exception)
        {
            return FacadeResult<ContractOlaFunctionDescriptor>.NotFound(exception.Message);
        }
    }

    public AutoTinyCapabilityResponse GetAutoTinyCapabilities()
    {
        return new AutoTinyCapabilityResponse(AutoTinyCapabilityCatalog.Default.Capabilities
            .Select(capability => new AutoTinyCapabilityDescriptor(
                capability.Id,
                capability.DisplayName,
                capability.Category,
                capability.Description,
                capability.RiskLevel.ToString(),
                capability.TargetRequirement.ToString(),
                capability.RequiresExternalRuntime))
            .ToArray());
    }

    public PreviewResponse Preview(FlowPreviewRequest request)
    {
        var preview = _previewService.Preview(request);
        var flowJson = request.Flow.ValueKind == JsonValueKind.Undefined ? "{}" : request.Flow.GetRawText();
        _validationService.RegisterPreview(preview, flowJson);
        Audit("preview", $"已生成计划 {preview.PlanId} 的预览。");
        return preview;
    }

    public FacadeResult<ValidationResponse> Validate(ValidatePlanRequest request)
    {
        var result = _validationService.Validate(request.PlanId, request.PlanHash);
        return result.Status switch
        {
            ValidationStatus.NotFound => FacadeResult<ValidationResponse>.NotFound("未知计划编号。"),
            ValidationStatus.HashMismatch => FacadeResult<ValidationResponse>.Conflict("计划哈希与已预览计划不一致。"),
            ValidationStatus.Locked => LockResponse(result.Plan!),
            _ => FacadeResult<ValidationResponse>.Conflict("校验失败。")
        };
    }

    public FacadeResult<ApprovalResponse> Approve(ApprovalRequest request)
    {
        var lookup = _validationService.GetLockedPlan(request.PlanId, request.PlanHash);
        if (lookup.Status == PlanLookupStatus.NotFound)
        {
            return FacadeResult<ApprovalResponse>.NotFound("未知计划编号。");
        }

        if (lookup.Status == PlanLookupStatus.HashMismatch)
        {
            return FacadeResult<ApprovalResponse>.Conflict("计划哈希与已锁定计划不一致。");
        }

        if (lookup.Status == PlanLookupStatus.NotValidated)
        {
            return FacadeResult<ApprovalResponse>.Conflict("审批前必须先校验计划。");
        }

        var approval = _approvalService.Approve(lookup.Plan!, request);
        if (approval.Status == ApprovalStatus.ScopeMismatch)
        {
            return FacadeResult<ApprovalResponse>.Conflict("审批范围、风险项或计划哈希与已锁定计划不一致。");
        }

        Audit("approval", $"已记录计划 {request.PlanId} 的审批。");
        return FacadeResult<ApprovalResponse>.Ok(approval.Approval!);
    }

    public FacadeResult<ApprovalResponse> ApproveChallenge(string challengeId, ApprovalRequest request)
    {
        if (!StringComparer.Ordinal.Equals(challengeId, request.PlanId))
        {
            return FacadeResult<ApprovalResponse>.Conflict("审批挑战编号必须与 planId 一致。");
        }

        return Approve(request);
    }

    public FacadeResult<ApprovalDenyResponse> DenyApproval(string challengeId)
    {
        if (string.IsNullOrWhiteSpace(challengeId))
        {
            return FacadeResult<ApprovalDenyResponse>.NotFound("未知审批挑战。");
        }

        Audit("approval.denied", $"审批挑战 {challengeId} 已拒绝。");
        return FacadeResult<ApprovalDenyResponse>.Ok(new ApprovalDenyResponse(challengeId, "denied"));
    }

    public async Task<FacadeResult<RunResponse>> RunAsync(RunRequest request, CancellationToken cancellationToken = default)
    {
        var lookup = _validationService.GetLockedPlan(request.PlanId, request.PlanHash);
        if (lookup.Status == PlanLookupStatus.NotFound)
        {
            return FacadeResult<RunResponse>.NotFound("未知计划编号。");
        }

        if (lookup.Status == PlanLookupStatus.HashMismatch)
        {
            return FacadeResult<RunResponse>.Conflict("计划哈希与已锁定计划不一致。");
        }

        if (lookup.Status == PlanLookupStatus.NotValidated)
        {
            return FacadeResult<RunResponse>.Conflict("运行前必须先校验计划。");
        }

        var requiresApproval = RequiresApproval(lookup.Plan!);
        var hasApproval = _approvalService.HasApproval(lookup.Plan!);
        if (requiresApproval && !hasApproval)
        {
            Audit("run.waiting_approval", $"计划 {request.PlanId} 的运行请求正在等待审批。");
            return FacadeResult<RunResponse>.WaitingApproval(
                new RunResponse(string.Empty, request.PlanId, "waiting_approval"),
                "Approval is required for the locked plan scope and riskIds.");
        }

        var run = await _executionQueue.ExecuteAsync(lookup.Plan!, hasApproval, _olaOptions, cancellationToken);
        Audit("run", $"计划 {request.PlanId} 的运行 {run.RunId} 状态：{run.Status}。");
        return FacadeResult<RunResponse>.Ok(run);
    }

    public FacadeResult<RunResponse> Cancel(string runId)
    {
        var run = _executionQueue.Cancel(runId);
        if (run is null)
        {
            return FacadeResult<RunResponse>.NotFound("未知运行编号。");
        }

        if (!string.Equals(run.Status, "cancelled", StringComparison.OrdinalIgnoreCase))
        {
            return FacadeResult<RunResponse>.Conflict($"运行 {runId} 已是 {run.Status}，不能取消。");
        }

        Audit("cancel", $"运行 {runId} 已取消。");
        return FacadeResult<RunResponse>.Ok(run);
    }

    public IReadOnlyList<RunEvent> GetEvents()
    {
        return _eventStream.GetAllEvents();
    }

    public IReadOnlyList<RunEvent> GetEvents(string runId)
    {
        return _eventStream.GetEvents(runId);
    }

    public FacadeResult<EvidenceResponse> GetEvidence(string runId)
    {
        var evidence = _executionQueue.GetEvidence(runId);
        return evidence is null
            ? FacadeResult<EvidenceResponse>.NotFound("未知运行编号。")
            : FacadeResult<EvidenceResponse>.Ok(evidence);
    }

    public async Task<FacadeResult<PackageSaveResponse>> SavePackageAsync(AutoflowPackage package, CancellationToken cancellationToken = default)
    {
        try
        {
            await _packageRepository.SaveAsync(package, cancellationToken);
            Audit("package.save", $"Package {package.PackageId} saved.");
            return FacadeResult<PackageSaveResponse>.Ok(new PackageSaveResponse(package.PackageId ?? string.Empty, "saved"));
        }
        catch (PackageStorageException exception)
        {
            return FacadeResult<PackageSaveResponse>.Conflict(exception.Message);
        }
        catch (ArgumentException exception)
        {
            return FacadeResult<PackageSaveResponse>.Conflict(exception.Message);
        }
    }

    public async Task<FacadeResult<AutoflowPackage>> LoadPackageAsync(string packageId, CancellationToken cancellationToken = default)
    {
        try
        {
            var package = await _packageRepository.LoadAsync(packageId, cancellationToken);
            return FacadeResult<AutoflowPackage>.Ok(package);
        }
        catch (FileNotFoundException)
        {
            return FacadeResult<AutoflowPackage>.NotFound("未找到包。");
        }
        catch (PackageStorageException exception)
        {
            return FacadeResult<AutoflowPackage>.Conflict(exception.Message);
        }
        catch (ArgumentException exception)
        {
            return FacadeResult<AutoflowPackage>.Conflict(exception.Message);
        }
    }

    public async Task<PackageListResponse> ListPackagesAsync(CancellationToken cancellationToken = default)
    {
        var packages = await _packageRepository.ListAsync(cancellationToken);
        return new PackageListResponse(packages);
    }

    public IReadOnlyList<AuditRecord> GetAuditRecords()
    {
        return _auditRecords.ToArray();
    }

    public CompletionAuditResponse GetCompletionAudit()
    {
        var runs = _executionQueue.GetRunSnapshots();
        var failed = runs.Count(run => string.Equals(run.Status, "failed", StringComparison.OrdinalIgnoreCase));
        var pending = runs.Count(run => string.Equals(run.Status, "queued", StringComparison.OrdinalIgnoreCase)
            || string.Equals(run.Status, "executing", StringComparison.OrdinalIgnoreCase));
        var evidenceItems = runs.Sum(run => run.EvidenceItems.Count);
        var waitingApproval = _auditRecords.Count(record => string.Equals(record.Type, "run.waiting_approval", StringComparison.OrdinalIgnoreCase));
        var notes = new List<string>
        {
            "服务运行时已启用，可执行安全组件、审批后的兼容组件和已配置运行时的欧拉组件。",
            "未配置官方欧拉 DLL/COM 时，欧拉调用会明确失败为 Unavailable，不伪造结果。",
            $"已记录运行：{runs.Count}；证据项：{evidenceItems}。"
        };

        if (runs.Count == 0)
        {
            notes.Add("当前没有运行证据。");
        }

        return new CompletionAuditResponse(
            "service-runtime-enabled",
            Pending: pending,
            Failed: failed,
            WaitingExternal: waitingApproval,
            notes);
    }

    private FacadeResult<ValidationResponse> LockResponse(PlanRecord plan)
    {
        Audit("validate", $"计划 {plan.PlanId} 已锁定到哈希 {plan.PlanHash}。");
        return FacadeResult<ValidationResponse>.Ok(new ValidationResponse(plan.PlanId, plan.PlanHash, IsLocked: true));
    }

    private void Audit(string type, string message)
    {
        _auditRecords.Enqueue(new AuditRecord(type, message, DateTimeOffset.UtcNow));
    }

    private static bool RequiresApproval(PlanRecord plan)
    {
        return plan.RiskIds.Any(riskId => string.Equals(riskId, "automation.execute", StringComparison.OrdinalIgnoreCase));
    }

    private static OlaRuntimeOptions CreateOlaOptions(IConfiguration? configuration)
    {
        if (configuration is null)
        {
            return new OlaRuntimeOptions(EnableRealRuntime: false);
        }

        bool enableRealRuntime = configuration.GetValue<bool>("Ola:EnableRealRuntime");
        bool dangerousMode = configuration.GetValue<bool>("Ola:DangerousMode");
        bool requireBackgroundInput = configuration.GetValue("Automation:RequireBackgroundInput", true);
        bool rejectForegroundMouseSteal = configuration.GetValue("Automation:RejectForegroundMouseSteal", true);
        string? allowedModules = configuration["Ola:AllowedModules"];
        return new OlaRuntimeOptions(
            DllPath: configuration["Ola:DllPath"],
            ComProgId: configuration["Ola:ComProgId"],
            EnableRealRuntime: enableRealRuntime,
            AllowedModules: string.IsNullOrWhiteSpace(allowedModules)
                ? []
                : allowedModules.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            DangerousMode: dangerousMode,
            RequireBackgroundInput: requireBackgroundInput,
            RejectForegroundMouseSteal: rejectForegroundMouseSteal);
    }

    private static ContractOlaModuleDescriptor ToServiceModule(Components.OlaModuleDescriptor module)
    {
        return new ContractOlaModuleDescriptor(module.Id, module.DisplayName, module.SourceName);
    }

    private static ContractOlaFunctionDescriptor ToServiceFunction(Components.OlaFunctionDescriptor function)
    {
        return new ContractOlaFunctionDescriptor(
            function.ModuleId,
            function.ModuleName,
            function.ApiName,
            function.DisplayName,
            function.DocumentationUrl,
            function.RiskLevel.ToString(),
            function.RequiresApproval,
            function.RequiresAdmin,
            function.RequiresExpertMode,
            function.SupportsBackgroundInput,
            function.Parameters.Select(parameter => new ContractOlaParameterDescriptor(
                parameter.Name,
                parameter.Type,
                parameter.Required,
                parameter.Description,
                parameter.ControlKind)).ToArray(),
            function.Aliases);
    }

    private static string ToDisplayName(ComponentDefinition definition)
    {
        if (definition.CanonicalName.StartsWith("ola-", StringComparison.OrdinalIgnoreCase))
        {
            var apiName = definition.Aliases
                .FirstOrDefault(alias => alias.Name.StartsWith("欧拉:", StringComparison.Ordinal))?.Name["欧拉:".Length..];
            return string.IsNullOrWhiteSpace(apiName) ? definition.CanonicalName : $"欧拉 {apiName}";
        }

        if (definition.CanonicalName.StartsWith("autotiny-", StringComparison.OrdinalIgnoreCase))
        {
            var displayName = definition.Aliases
                .FirstOrDefault(alias => alias.Name.StartsWith("AutoTiny:", StringComparison.Ordinal))?.Name["AutoTiny:".Length..];
            return string.IsNullOrWhiteSpace(displayName) ? definition.CanonicalName : displayName;
        }

        return definition.CanonicalName switch
        {
            "euler-window-plugin" => "欧拉窗口插件",
            "screenshot" => "截图识别",
            "ocr" => "OCR 识字/识图",
            "find-image" => "识图找图",
            "color-detect" => "颜色识别",
            "bind-window" => "后台窗口绑定",
            "window-screenshot" => "后台窗口截图",
            "window-click" => "后台窗口点击",
            "click" => "桌面点击",
            "keyboard-input" => "键盘输入",
            _ => string.Join(
                ' ',
                definition.CanonicalName
                    .Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(part => string.Concat(part[..1].ToUpperInvariant(), part[1..])))
        };
    }
}