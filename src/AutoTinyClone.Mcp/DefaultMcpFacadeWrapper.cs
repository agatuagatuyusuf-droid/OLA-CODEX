using System.Text.Json;

using AutoTinyClone.Persistence;
using AutoTinyClone.Service;
using AutoTinyClone.Service.Contracts;

namespace AutoTinyClone.Mcp;

public sealed class DefaultMcpFacadeWrapper : IMcpFacadeWrapper
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IAutoTinyCloneFacade _facade;

    public DefaultMcpFacadeWrapper()
        : this(CreateInProcessFacade())
    {
    }

    internal DefaultMcpFacadeWrapper(IAutoTinyCloneFacade facade)
    {
        _facade = facade;
    }

    public ToolResult GetStatus(IReadOnlyDictionary<string, object?> arguments)
    {
        var health = _facade.GetHealth();
        return Completed("get_status", new
        {
            service = "AutoTinyClone.Mcp",
            protocol = "stdio-json-lines",
            facade = "in-process-service",
            ready = health.Status
        });
    }

    public ToolResult ListComponents(IReadOnlyDictionary<string, object?> arguments)
    {
        return Completed("list_components", new
        {
            components = _facade.GetComponents().Select(ToComponentContent).ToArray()
        });
    }

    public ToolResult SearchComponents(IReadOnlyDictionary<string, object?> arguments)
    {
        var query = GetString(arguments, "query");
        var components = _facade.GetComponents();
        var results = string.IsNullOrWhiteSpace(query)
            ? components
            : components
                .Where(component =>
                    component.Id.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || component.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || component.Kind.Contains(query, StringComparison.OrdinalIgnoreCase))
                .ToArray();

        return Completed("search_components", new
        {
            query,
            results = results.Select(ToComponentContent).ToArray()
        });
    }

    public ToolResult ExplainComponent(IReadOnlyDictionary<string, object?> arguments)
    {
        var componentId = GetString(arguments, "componentId") ?? GetString(arguments, "id");
        if (string.IsNullOrWhiteSpace(componentId))
        {
            return ToolResult.Success(
                "explain_component",
                ToolResultStatus.PlanRequired,
                new { reason = "需要提供 componentId。" });
        }

        var component = _facade.GetComponents()
            .FirstOrDefault(item => string.Equals(item.Id, componentId, StringComparison.OrdinalIgnoreCase));
        if (component is null)
        {
            return ToolResult.Failure(
                "explain_component",
                ToolResultStatus.Failed,
                "ComponentNotFound",
                $"未找到组件“{componentId}”。");
        }

        return Completed("explain_component", new
        {
            component = ToComponentContent(component),
            explanation = CreateComponentExplanation(component)
        });
    }

    public ToolResult GetOlaCatalog(IReadOnlyDictionary<string, object?> arguments)
    {
        var catalog = _facade.GetOlaCatalog();
        return Completed("get_ola_catalog", new
        {
            modules = catalog.Modules.Select(module => new
            {
                id = module.Id,
                displayName = module.DisplayName,
                sourceName = module.SourceName
            }).ToArray(),
            functions = catalog.Functions.Select(function => new
            {
                moduleId = function.ModuleId,
                moduleName = function.ModuleName,
                apiName = function.ApiName,
                displayName = function.DisplayName,
                documentationUrl = function.DocumentationUrl,
                riskLevel = function.RiskLevel,
                requiresApproval = function.RequiresApproval,
                requiresAdmin = function.RequiresAdmin,
                requiresExpertMode = function.RequiresExpertMode,
                supportsBackgroundInput = function.SupportsBackgroundInput,
                parameters = function.Parameters.Select(parameter => new
                {
                    name = parameter.Name,
                    type = parameter.Type,
                    required = parameter.Required,
                    description = parameter.Description,
                    controlKind = parameter.ControlKind
                }).ToArray(),
                aliases = function.Aliases
            }).ToArray(),
            functionCount = catalog.Functions.Count
        });
    }

    public ToolResult GetOlaRuntime(IReadOnlyDictionary<string, object?> arguments)
    {
        var health = _facade.GetOlaRuntimeHealth();
        return Completed("get_ola_runtime", new
        {
            provider = health.Provider,
            isReady = health.IsReady,
            message = health.Message,
            runtimePath = health.RuntimePath
        });
    }

    public ToolResult GetAutoTinyCapabilities(IReadOnlyDictionary<string, object?> arguments)
    {
        var capabilities = _facade.GetAutoTinyCapabilities();
        return Completed("get_autotiny_capabilities", new
        {
            capabilities = capabilities.Capabilities.Select(capability => new
            {
                id = capability.Id,
                displayName = capability.DisplayName,
                category = capability.Category,
                description = capability.Description,
                riskLevel = capability.RiskLevel,
                target = capability.Target,
                requiresExternalRuntime = capability.RequiresExternalRuntime
            }).ToArray(),
            capabilityCount = capabilities.Capabilities.Count
        });
    }

    public ToolResult GenerateFlowDraft(IReadOnlyDictionary<string, object?> arguments)
    {
        var request = GetString(arguments, "request") ?? GetString(arguments, "query") ?? "MCP generated draft";
        return Completed("generate_flow_draft", new
        {
            draftId = $"draft_{Guid.NewGuid():N}",
            request,
            flow = new
            {
                invocations = new object[]
                {
                    new
                    {
                        name = "log",
                        parameters = new { message = request }
                    }
                }
            },
            executable = true
        });
    }

    public ToolResult PreviewExecutionPlan(IReadOnlyDictionary<string, object?> arguments)
    {
        var scope = GetString(arguments, "scope") ?? "mcp";
        var preview = _facade.Preview(new FlowPreviewRequest(CreateFlowElement(arguments), scope));
        return Completed("preview_execution_plan", new
        {
            planId = preview.PlanId,
            planHash = preview.PlanHash,
            hasSideEffects = preview.HasSideEffects,
            scope = preview.Scope,
            riskIds = preview.RiskIds,
            executable = !preview.HasSideEffects
        });
    }

    public ToolResult ValidateFlow(IReadOnlyDictionary<string, object?> arguments)
    {
        var planId = GetString(arguments, "planId");
        var planHash = GetString(arguments, "planHash");
        if (string.IsNullOrWhiteSpace(planId) || string.IsNullOrWhiteSpace(planHash))
        {
            return ToolResult.Success(
                "validate_flow",
                ToolResultStatus.PlanRequired,
                new { valid = false, reason = "planId and planHash are required." });
        }

        var result = _facade.Validate(new ValidatePlanRequest(planId, planHash));
        return result.Status == FacadeStatus.Ok
            ? Completed("validate_flow", new
            {
                planId = result.Value!.PlanId,
                planHash = result.Value.PlanHash,
                valid = true,
                locked = result.Value.IsLocked
            })
            : ToolResult.Success(
                "validate_flow",
                ToolResultStatus.PlanRequired,
                new { valid = false, reason = result.Message });
    }

    public ToolResult RequestRun(IReadOnlyDictionary<string, object?> arguments)
    {
        var planId = GetString(arguments, "planId");
        var planHash = GetString(arguments, "planHash");
        if (string.IsNullOrWhiteSpace(planId) || string.IsNullOrWhiteSpace(planHash))
        {
            return ToolResult.Success(
                "request_run",
                ToolResultStatus.PlanRequired,
                new
                {
                    accepted = false,
                    reason = "A reviewed execution plan with planId and planHash is required before requesting a run."
                });
        }

        var result = _facade.RunAsync(new RunRequest(planId, planHash)).GetAwaiter().GetResult();
        return result.Status switch
        {
            FacadeStatus.Ok => Completed("request_run", new
            {
                accepted = true,
                runId = result.Value!.RunId,
                planId = result.Value.PlanId,
                status = result.Value.Status
            }),
            FacadeStatus.WaitingApproval => ToolResult.Success(
                "request_run",
                ToolResultStatus.WaitingApproval,
                new
                {
                    accepted = false,
                    planId,
                    status = result.Value?.Status ?? "waiting_approval",
                    reason = result.Message
                }),
            _ => ToolResult.Success(
                "request_run",
                ToolResultStatus.PlanRequired,
                new
                {
                    accepted = false,
                    planId,
                    reason = result.Message
                })
        };
    }

    public ToolResult GetRunStatus(IReadOnlyDictionary<string, object?> arguments)
    {
        var runId = GetString(arguments, "runId");
        if (string.IsNullOrWhiteSpace(runId))
        {
            return ToolResult.Success(
                "get_run_status",
                ToolResultStatus.PlanRequired,
                new { reason = "runId is required." });
        }

        var events = _facade.GetEvents(runId);
        var lastEvent = events.LastOrDefault();
        if (lastEvent is null)
        {
            return ToolResult.Success(
                "get_run_status",
                ToolResultStatus.PlanRequired,
                new { runId, reason = "Run was not found." });
        }

        return Completed("get_run_status", new
        {
            runId,
            state = lastEvent.Type,
            message = lastEvent.Message,
            timestamp = lastEvent.Timestamp
        });
    }

    public ToolResult GetRunEvents(IReadOnlyDictionary<string, object?> arguments)
    {
        var runId = GetString(arguments, "runId");
        var events = string.IsNullOrWhiteSpace(runId)
            ? _facade.GetEvents()
            : _facade.GetEvents(runId);

        return Completed("get_run_events", new
        {
            runId,
            events = events.Select(ToRunEventContent).ToArray()
        });
    }

    public ToolResult GetRunEvidence(IReadOnlyDictionary<string, object?> arguments)
    {
        var runId = GetString(arguments, "runId");
        if (string.IsNullOrWhiteSpace(runId))
        {
            return ToolResult.Success(
                "get_run_evidence",
                ToolResultStatus.PlanRequired,
                new { reason = "runId is required." });
        }

        var result = _facade.GetEvidence(runId);
        return result.Status == FacadeStatus.Ok
            ? Completed("get_run_evidence", new { runId, items = result.Value!.Items })
            : ToolResult.Success(
                "get_run_evidence",
                ToolResultStatus.PlanRequired,
                new { runId, reason = result.Message });
    }

    public ToolResult GetCompletionAudit(IReadOnlyDictionary<string, object?> arguments)
    {
        var audit = _facade.GetCompletionAudit();
        return Completed("get_completion_audit", new
        {
            status = audit.Status,
            pending = audit.Pending,
            failed = audit.Failed,
            waitingExternal = audit.WaitingExternal,
            notes = audit.Notes
        });
    }

    private static IAutoTinyCloneFacade CreateInProcessFacade()
    {
        var eventStream = new RunEventStream();
        var storageRoot = Path.Combine(
            Path.GetTempPath(),
            "AutoTinyClone",
            "McpPackageStorage",
            Guid.NewGuid().ToString("N"));

        return new AutoTinyCloneFacade(
            new PreviewService(),
            new ValidationService(),
            new ApprovalService(),
            new ExecutionQueue(eventStream),
            eventStream,
            new FileAutoflowPackageRepository(storageRoot));
    }

    private static JsonElement CreateFlowElement(IReadOnlyDictionary<string, object?> arguments)
    {
        if (arguments.TryGetValue("flow", out var flow) && flow is not null)
        {
            return ToJsonElement(flow);
        }

        if (arguments.TryGetValue("invocations", out var invocations) && invocations is not null)
        {
            return ToJsonElement(new Dictionary<string, object?> { ["invocations"] = invocations });
        }

        return ToJsonElement(new Dictionary<string, object?> { ["invocations"] = Array.Empty<object>() });
    }

    private static JsonElement ToJsonElement(object value)
    {
        if (value is JsonElement element)
        {
            return element.Clone();
        }

        if (value is string text)
        {
            var trimmed = text.TrimStart();
            if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
            {
                using var document = JsonDocument.Parse(text);
                return document.RootElement.Clone();
            }
        }

        return JsonSerializer.SerializeToElement(value, JsonOptions);
    }

    private static object ToComponentContent(ComponentDescriptor component)
    {
        return new
        {
            id = component.Id,
            name = component.Name,
            kind = component.Kind,
            riskLevel = component.RiskLevel,
            target = component.Target,
            verification = component.Verification
        };
    }

    private static string CreateComponentExplanation(ComponentDescriptor component)
    {
        var boundary = string.Equals(component.Verification, "ManifestOnly", StringComparison.OrdinalIgnoreCase)
            ? "ManifestOnly：当前只登记计划、审批和证据边界，不会执行真实驱动。"
            : $"验证状态：{component.Verification}。";
        return $"{component.Name} 是 {component.Kind} 组件，风险级别 {component.RiskLevel}，目标类型 {component.Target}。{boundary}";
    }

    private static object ToRunEventContent(RunEvent runEvent)
    {
        return new
        {
            runId = runEvent.RunId,
            type = runEvent.Type,
            message = runEvent.Message,
            timestamp = runEvent.Timestamp
        };
    }

    private static ToolResult Completed(string tool, object content)
        => ToolResult.Success(tool, ToolResultStatus.Completed, content);

    private static string? GetString(IReadOnlyDictionary<string, object?> arguments, string key)
        => arguments.TryGetValue(key, out var value) ? value?.ToString() : null;
}