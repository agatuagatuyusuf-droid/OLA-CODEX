namespace AutoTinyClone.Mcp;

public static class StatusTools
{
    public static IEnumerable<McpToolDefinition> Create(IMcpFacadeWrapper facadeWrapper)
    {
        yield return new McpToolDefinition("get_status", facadeWrapper.GetStatus);
    }
}