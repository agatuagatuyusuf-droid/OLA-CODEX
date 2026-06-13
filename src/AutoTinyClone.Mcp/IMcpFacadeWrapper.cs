namespace AutoTinyClone.Mcp;

public interface IMcpFacadeWrapper
{
    ToolResult GetStatus(IReadOnlyDictionary<string, object?> arguments);

    ToolResult ListComponents(IReadOnlyDictionary<string, object?> arguments);

    ToolResult SearchComponents(IReadOnlyDictionary<string, object?> arguments);

    ToolResult ExplainComponent(IReadOnlyDictionary<string, object?> arguments);

    ToolResult GetOlaCatalog(IReadOnlyDictionary<string, object?> arguments);

    ToolResult GetOlaRuntime(IReadOnlyDictionary<string, object?> arguments);

    ToolResult GetAutoTinyCapabilities(IReadOnlyDictionary<string, object?> arguments);

    ToolResult GenerateFlowDraft(IReadOnlyDictionary<string, object?> arguments);

    ToolResult PreviewExecutionPlan(IReadOnlyDictionary<string, object?> arguments);

    ToolResult ValidateFlow(IReadOnlyDictionary<string, object?> arguments);

    ToolResult RequestRun(IReadOnlyDictionary<string, object?> arguments);

    ToolResult GetRunStatus(IReadOnlyDictionary<string, object?> arguments);

    ToolResult GetRunEvents(IReadOnlyDictionary<string, object?> arguments);

    ToolResult GetRunEvidence(IReadOnlyDictionary<string, object?> arguments);

    ToolResult GetCompletionAudit(IReadOnlyDictionary<string, object?> arguments);
}