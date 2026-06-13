using System.Text.Json;
using System.Text.Json.Nodes;

using AutoTinyClone.Mcp;

namespace AutoTinyClone.Mcp.Tests;

public sealed class McpToolRegistryTests
{
    private static readonly string[] ExpectedToolNames =
    [
        "get_status",
        "list_components",
        "search_components",
        "explain_component",
        "get_ola_catalog",
        "get_ola_runtime",
        "get_autotiny_capabilities",
        "generate_flow_draft",
        "preview_execution_plan",
        "validate_flow",
        "request_run",
        "get_run_status",
        "get_run_events",
        "get_run_evidence",
        "get_completion_audit",
    ];

    private static readonly string[] ForbiddenToolNames =
    [
        "grant_approval",
        "approve_high_risk_action",
        "execute_without_plan",
        "raw_input",
        "raw_process",
        "raw_adb",
        "raw_window",
    ];

    [Fact]
    public void CreateDefault_exposes_only_allowed_tool_names()
    {
        var registry = McpToolRegistry.CreateDefault(new RecordingFacadeWrapper());

        Assert.Equal(ExpectedToolNames, registry.ToolNames);
        Assert.DoesNotContain(registry.ToolNames, ForbiddenToolNames.Contains);
    }

    [Fact]
    public void Dispatch_wraps_success_in_tool_result_envelope()
    {
        var registry = McpToolRegistry.CreateDefault(new RecordingFacadeWrapper());

        var result = registry.Dispatch("get_status");

        Assert.True(result.Ok);
        Assert.Equal("get_status", result.Tool);
        Assert.Equal(ToolResultStatus.Completed, result.Status);
        Assert.Null(result.Error);
        Assert.NotNull(result.Content);
    }

    [Fact]
    public void Tool_result_serializes_to_lowercase_envelope_shape()
    {
        var registry = McpToolRegistry.CreateDefault(new RecordingFacadeWrapper());

        var json = JsonSerializer.SerializeToNode(registry.Dispatch("get_status"))!.AsObject();

        Assert.Contains("ok", json.Select(property => property.Key));
        Assert.Contains("tool", json.Select(property => property.Key));
        Assert.Contains("status", json.Select(property => property.Key));
        Assert.Contains("content", json.Select(property => property.Key));
        Assert.Contains("error", json.Select(property => property.Key));
        Assert.DoesNotContain("Ok", json.Select(property => property.Key));
    }

    [Theory]
    [InlineData("grant_approval")]
    [InlineData("approve_high_risk_action")]
    [InlineData("execute_without_plan")]
    [InlineData("raw_input")]
    [InlineData("raw_process")]
    [InlineData("raw_adb")]
    [InlineData("raw_window")]
    public void Dispatch_rejects_forbidden_tools_without_facade_call(string toolName)
    {
        var facade = new RecordingFacadeWrapper();
        var registry = McpToolRegistry.CreateDefault(facade);

        var result = registry.Dispatch(toolName);

        Assert.False(result.Ok);
        Assert.Equal(toolName, result.Tool);
        Assert.Equal(ToolResultStatus.Rejected, result.Status);
        Assert.Equal("ToolNotRegistered", result.Error?.Code);
        Assert.Empty(facade.Calls);
    }

    [Fact]
    public void Request_run_for_high_risk_input_returns_waiting_approval()
    {
        var registry = McpToolRegistry.CreateDefault(new RecordingFacadeWrapper());

        var result = registry.Dispatch(
            "request_run",
            new Dictionary<string, object?>
            {
                ["flowId"] = "flow-1",
                ["risk"] = "high",
                ["planId"] = "plan-1",
                ["planHash"] = "sha256:test",
            });

        Assert.True(result.Ok);
        Assert.Equal("request_run", result.Tool);
        Assert.Equal(ToolResultStatus.WaitingApproval, result.Status);
    }

    [Fact]
    public void Default_facade_executes_safe_preview_validate_run_pipeline()
    {
        var registry = McpToolRegistry.CreateDefault();

        var preview = registry.Dispatch(
            "preview_execution_plan",
            new Dictionary<string, object?>
            {
                ["scope"] = "local",
                ["flow"] = new Dictionary<string, object?>
                {
                    ["invocations"] = new object[]
                    {
                        new Dictionary<string, object?>
                        {
                            ["name"] = "log",
                            ["parameters"] = new Dictionary<string, object?>
                            {
                                ["message"] = "mcp safe run"
                            }
                        }
                    }
                }
            });

        Assert.True(preview.Ok);
        Assert.Equal(ToolResultStatus.Completed, preview.Status);
        var previewJson = JsonSerializer.SerializeToNode(preview.Content)!.AsObject();
        var planId = previewJson["planId"]!.GetValue<string>();
        var planHash = previewJson["planHash"]!.GetValue<string>();
        Assert.False(previewJson["hasSideEffects"]!.GetValue<bool>());

        var validation = registry.Dispatch(
            "validate_flow",
            new Dictionary<string, object?>
            {
                ["planId"] = planId,
                ["planHash"] = planHash
            });

        Assert.True(validation.Ok);
        Assert.Equal(ToolResultStatus.Completed, validation.Status);

        var run = registry.Dispatch(
            "request_run",
            new Dictionary<string, object?>
            {
                ["planId"] = planId,
                ["planHash"] = planHash
            });

        Assert.True(run.Ok);
        Assert.Equal(ToolResultStatus.Completed, run.Status);
        var runJson = JsonSerializer.SerializeToNode(run.Content)!.AsObject();
        var runId = runJson["runId"]!.GetValue<string>();
        Assert.Equal("completed", runJson["status"]!.GetValue<string>());

        var evidence = registry.Dispatch("get_run_evidence", new Dictionary<string, object?> { ["runId"] = runId });

        Assert.True(evidence.Ok);
        var evidenceJson = JsonSerializer.SerializeToNode(evidence.Content)!.AsObject();
        Assert.NotEmpty(evidenceJson["items"]!.AsArray());
    }

    [Fact]
    public void Default_facade_searches_and_explains_chinese_vision_euler_manifest_components()
    {
        var registry = McpToolRegistry.CreateDefault();

        var search = registry.Dispatch(
            "search_components",
            new Dictionary<string, object?>
            {
                ["query"] = "欧拉"
            });

        Assert.True(search.Ok);
        var searchJson = JsonSerializer.SerializeToNode(search.Content)!.AsObject();
        var results = searchJson["results"]!.AsArray();
        Assert.Contains(results, item => item?["id"]?.GetValue<string>() == "euler-window-plugin");

        var explanation = registry.Dispatch(
            "explain_component",
            new Dictionary<string, object?>
            {
                ["componentId"] = "euler-window-plugin"
            });

        Assert.True(explanation.Ok);
        var explanationJson = JsonSerializer.SerializeToNode(explanation.Content)!.AsObject();
        string text = explanationJson["explanation"]!.GetValue<string>();
        Assert.Contains("ManifestOnly", text, StringComparison.Ordinal);
        Assert.Contains("不会执行真实驱动", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Default_facade_exposes_ola_catalog_runtime_and_autotiny_capabilities()
    {
        var registry = McpToolRegistry.CreateDefault();

        var catalog = registry.Dispatch("get_ola_catalog");
        Assert.True(catalog.Ok);
        var catalogJson = JsonSerializer.SerializeToNode(catalog.Content)!.AsObject();
        Assert.True(catalogJson["functionCount"]!.GetValue<int>() >= 850);
        Assert.Contains(catalogJson["functions"]!.AsArray(), item => item?["apiName"]?.GetValue<string>() == "BindWindow");

        var runtime = registry.Dispatch("get_ola_runtime");
        Assert.True(runtime.Ok);
        var runtimeJson = JsonSerializer.SerializeToNode(runtime.Content)!.AsObject();
        Assert.Equal("Unavailable", runtimeJson["provider"]!.GetValue<string>());

        var capabilities = registry.Dispatch("get_autotiny_capabilities");
        Assert.True(capabilities.Ok);
        var capabilityJson = JsonSerializer.SerializeToNode(capabilities.Content)!.AsObject();
        Assert.True(capabilityJson["capabilityCount"]!.GetValue<int>() >= 80);
        Assert.Contains(capabilityJson["capabilities"]!.AsArray(), item => item?["id"]?.GetValue<string>() == "selenium");

        var searchOla = registry.Dispatch("search_components", new Dictionary<string, object?> { ["query"] = "ola-bind-window" });
        var searchOlaJson = JsonSerializer.SerializeToNode(searchOla.Content)!.AsObject();
        Assert.Contains(searchOlaJson["results"]!.AsArray(), item => item?["id"]?.GetValue<string>() == "ola-bind-window");

        var searchAutoTiny = registry.Dispatch("search_components", new Dictionary<string, object?> { ["query"] = "autotiny-selenium" });
        var searchAutoTinyJson = JsonSerializer.SerializeToNode(searchAutoTiny.Content)!.AsObject();
        Assert.Contains(searchAutoTinyJson["results"]!.AsArray(), item => item?["id"]?.GetValue<string>() == "autotiny-selenium");
    }

    [Fact]
    public void Default_facade_waits_for_approval_for_high_risk_validated_plan()
    {
        var registry = McpToolRegistry.CreateDefault();

        var preview = registry.Dispatch(
            "preview_execution_plan",
            new Dictionary<string, object?>
            {
                ["scope"] = "desktop",
                ["flow"] = new Dictionary<string, object?>
                {
                    ["invocations"] = new object[]
                    {
                        new Dictionary<string, object?>
                        {
                            ["name"] = "click",
                            ["parameters"] = new Dictionary<string, object?>
                            {
                                ["x"] = 10,
                                ["y"] = 20
                            }
                        }
                    }
                }
            });
        var previewJson = JsonSerializer.SerializeToNode(preview.Content)!.AsObject();

        registry.Dispatch(
            "validate_flow",
            new Dictionary<string, object?>
            {
                ["planId"] = previewJson["planId"]!.GetValue<string>(),
                ["planHash"] = previewJson["planHash"]!.GetValue<string>()
            });

        var result = registry.Dispatch(
            "request_run",
            new Dictionary<string, object?>
            {
                ["planId"] = previewJson["planId"]!.GetValue<string>(),
                ["planHash"] = previewJson["planHash"]!.GetValue<string>()
            });

        Assert.True(result.Ok);
        Assert.Equal(ToolResultStatus.WaitingApproval, result.Status);
    }

    [Fact]
    public void Default_request_run_facade_requires_plan_id_and_hash()
    {
        var registry = McpToolRegistry.CreateDefault();
        var arguments = new Dictionary<string, object?>
        {
            ["flowId"] = "flow-1",
            ["risk"] = "low",
        };

        var result = registry.Dispatch("request_run", arguments);

        Assert.True(result.Ok);
        Assert.Equal(ToolResultStatus.PlanRequired, result.Status);
    }

    [Fact]
    public void Default_get_run_status_returns_plan_required_for_missing_run_id()
    {
        var registry = McpToolRegistry.CreateDefault();

        var result = registry.Dispatch(
            "get_run_status",
            new Dictionary<string, object?> { ["runId"] = "run_missing" });

        Assert.True(result.Ok);
        Assert.Equal(ToolResultStatus.PlanRequired, result.Status);
        var content = JsonSerializer.SerializeToNode(result.Content)!.AsObject();
        Assert.Contains("not found", content["reason"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Every_registered_tool_dispatches_through_facade_wrapper()
    {
        var facade = new RecordingFacadeWrapper();
        var registry = McpToolRegistry.CreateDefault(facade);

        foreach (var toolName in ExpectedToolNames)
        {
            registry.Dispatch(toolName, new Dictionary<string, object?> { ["query"] = "button" });
        }

        Assert.Equal(ExpectedToolNames, facade.Calls);
    }

    private sealed class RecordingFacadeWrapper : IMcpFacadeWrapper
    {
        public List<string> Calls { get; } = [];

        public ToolResult GetStatus(IReadOnlyDictionary<string, object?> arguments)
            => Record("get_status", new { service = "AutoTinyClone", status = "ready" });

        public ToolResult ListComponents(IReadOnlyDictionary<string, object?> arguments)
            => Record("list_components", new { components = Array.Empty<object>() });

        public ToolResult SearchComponents(IReadOnlyDictionary<string, object?> arguments)
            => Record("search_components", new { query = arguments.GetValueOrDefault("query"), results = Array.Empty<object>() });

        public ToolResult ExplainComponent(IReadOnlyDictionary<string, object?> arguments)
            => Record("explain_component", new { componentId = arguments.GetValueOrDefault("componentId"), summary = "not implemented" });

        public ToolResult GetOlaCatalog(IReadOnlyDictionary<string, object?> arguments)
            => Record("get_ola_catalog", new { functionCount = 0, functions = Array.Empty<object>() });

        public ToolResult GetOlaRuntime(IReadOnlyDictionary<string, object?> arguments)
            => Record("get_ola_runtime", new { provider = "Unavailable", isReady = false });

        public ToolResult GetAutoTinyCapabilities(IReadOnlyDictionary<string, object?> arguments)
            => Record("get_autotiny_capabilities", new { capabilityCount = 0, capabilities = Array.Empty<object>() });

        public ToolResult GenerateFlowDraft(IReadOnlyDictionary<string, object?> arguments)
            => Record("generate_flow_draft", new { draftId = "draft-1", steps = Array.Empty<object>() });

        public ToolResult PreviewExecutionPlan(IReadOnlyDictionary<string, object?> arguments)
            => Record("preview_execution_plan", new { planId = "plan-1", risk = "low" });

        public ToolResult ValidateFlow(IReadOnlyDictionary<string, object?> arguments)
            => Record("validate_flow", new { valid = true, findings = Array.Empty<object>() });

        public ToolResult RequestRun(IReadOnlyDictionary<string, object?> arguments)
        {
            Calls.Add("request_run");
            return ToolResult.Success("request_run", ToolResultStatus.WaitingApproval, new { reason = "high_risk" });
        }

        public ToolResult GetRunStatus(IReadOnlyDictionary<string, object?> arguments)
            => Record("get_run_status", new { runId = arguments.GetValueOrDefault("runId"), state = "unknown" });

        public ToolResult GetRunEvents(IReadOnlyDictionary<string, object?> arguments)
            => Record("get_run_events", new { runId = arguments.GetValueOrDefault("runId"), events = Array.Empty<object>() });

        public ToolResult GetRunEvidence(IReadOnlyDictionary<string, object?> arguments)
            => Record("get_run_evidence", new { runId = arguments.GetValueOrDefault("runId"), evidence = Array.Empty<object>() });

        public ToolResult GetCompletionAudit(IReadOnlyDictionary<string, object?> arguments)
            => Record("get_completion_audit", new { runId = arguments.GetValueOrDefault("runId"), complete = false });

        private ToolResult Record(string tool, object content)
        {
            Calls.Add(tool);
            return ToolResult.Success(tool, ToolResultStatus.Completed, content);
        }
    }
}