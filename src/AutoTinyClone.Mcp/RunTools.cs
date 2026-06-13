namespace AutoTinyClone.Mcp;

public static class RunTools
{
    public static IEnumerable<McpToolDefinition> Create(IMcpFacadeWrapper facadeWrapper)
    {
        yield return new McpToolDefinition("request_run", facadeWrapper.RequestRun);
        yield return new McpToolDefinition("get_run_status", facadeWrapper.GetRunStatus);
        yield return new McpToolDefinition("get_run_events", facadeWrapper.GetRunEvents);
        yield return new McpToolDefinition("get_run_evidence", facadeWrapper.GetRunEvidence);
    }
}