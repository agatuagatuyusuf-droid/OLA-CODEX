using System.Text.Json.Nodes;

using AutoTinyClone.Mcp;

namespace AutoTinyClone.Mcp.Tests;

public sealed class McpStdioServerTests
{
    [Fact]
    public async Task RunAsync_dispatches_json_line_and_writes_id_result_response()
    {
        var registry = McpToolRegistry.CreateDefault(new RecordingFacadeWrapper());
        using var input = new StringReader("""{"id":"1","tool":"get_status","arguments":{}}""" + Environment.NewLine);
        using var output = new StringWriter();
        var server = new McpStdioServer(registry, input, output);

        await server.RunAsync();

        var response = JsonNode.Parse(output.ToString())!.AsObject();
        Assert.Equal("1", response["id"]!.GetValue<string>());
        Assert.NotNull(response["result"]);
        Assert.Null(response["error"]);
        Assert.Equal("get_status", response["result"]!["tool"]!.GetValue<string>());
    }

    [Fact]
    public async Task RunAsync_accepts_json_line_with_utf8_bom_prefix()
    {
        var registry = McpToolRegistry.CreateDefault(new RecordingFacadeWrapper());
        using var input = new StringReader("\uFEFF" + """{"id":"bom","tool":"get_status","arguments":{}}""" + Environment.NewLine);
        using var output = new StringWriter();
        var server = new McpStdioServer(registry, input, output);

        await server.RunAsync();

        var response = JsonNode.Parse(output.ToString())!.AsObject();
        Assert.Equal("bom", response["id"]!.GetValue<string>());
        Assert.NotNull(response["result"]);
        Assert.Null(response["error"]);
    }

    [Fact]
    public async Task RunAsync_writes_structured_error_for_invalid_json()
    {
        var registry = McpToolRegistry.CreateDefault(new RecordingFacadeWrapper());
        using var input = new StringReader("{bad json" + Environment.NewLine);
        using var output = new StringWriter();
        var server = new McpStdioServer(registry, input, output);

        await server.RunAsync();

        var response = JsonNode.Parse(output.ToString())!.AsObject();
        Assert.Null(response["id"]);
        Assert.Null(response["result"]);
        Assert.Equal("InvalidJson", response["error"]!["code"]!.GetValue<string>());
        Assert.NotEmpty(response["error"]!["message"]!.GetValue<string>());
    }

    [Fact]
    public async Task RunAsync_writes_structured_error_for_rejected_tool()
    {
        var facade = new RecordingFacadeWrapper();
        var registry = McpToolRegistry.CreateDefault(facade);
        using var input = new StringReader("""{"id":"2","tool":"raw_process","arguments":{}}""" + Environment.NewLine);
        using var output = new StringWriter();
        var server = new McpStdioServer(registry, input, output);

        await server.RunAsync();

        var response = JsonNode.Parse(output.ToString())!.AsObject();
        Assert.Equal("2", response["id"]!.GetValue<string>());
        Assert.Null(response["result"]);
        Assert.Equal("ToolNotRegistered", response["error"]!["code"]!.GetValue<string>());
        Assert.Equal("raw_process", response["error"]!["data"]!["tool"]!.GetValue<string>());
        Assert.Empty(facade.Calls);
    }

    [Fact]
    public async Task RunAsync_request_run_dispatches_through_facade_wrapper()
    {
        var facade = new RecordingFacadeWrapper();
        var registry = McpToolRegistry.CreateDefault(facade);
        using var input = new StringReader("""{"id":"3","tool":"request_run","arguments":{"planId":"p1","planHash":"h1"}}""" + Environment.NewLine);
        using var output = new StringWriter();
        var server = new McpStdioServer(registry, input, output);

        await server.RunAsync();

        var response = JsonNode.Parse(output.ToString())!.AsObject();
        Assert.Equal("3", response["id"]!.GetValue<string>());
        Assert.NotNull(response["result"]);
        Assert.Equal("request_run", response["result"]!["tool"]!.GetValue<string>());
        Assert.Equal(["request_run"], facade.Calls);
    }

    [Fact]
    public void WriteToolList_writes_registered_tools_one_per_line()
    {
        var registry = McpToolRegistry.CreateDefault(new RecordingFacadeWrapper());
        using var output = new StringWriter();

        McpCli.WriteToolList(registry, output);

        var toolNames = output.ToString()
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(registry.ToolNames, toolNames);
        Assert.DoesNotContain("grant_approval", toolNames);
        Assert.DoesNotContain("raw_process", toolNames);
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
            => Record("request_run", new { accepted = true, runId = "run-1" });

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