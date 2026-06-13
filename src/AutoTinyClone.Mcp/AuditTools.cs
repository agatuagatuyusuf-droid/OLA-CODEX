namespace AutoTinyClone.Mcp;

public static class AuditTools
{
    public static IEnumerable<McpToolDefinition> Create(IMcpFacadeWrapper facadeWrapper)
    {
        yield return new McpToolDefinition("get_completion_audit", facadeWrapper.GetCompletionAudit);
    }
}