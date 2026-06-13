namespace AutoTinyClone.Mcp;

public static class PlanningTools
{
    public static IEnumerable<McpToolDefinition> Create(IMcpFacadeWrapper facadeWrapper)
    {
        yield return new McpToolDefinition("generate_flow_draft", facadeWrapper.GenerateFlowDraft);
        yield return new McpToolDefinition("preview_execution_plan", facadeWrapper.PreviewExecutionPlan);
    }
}