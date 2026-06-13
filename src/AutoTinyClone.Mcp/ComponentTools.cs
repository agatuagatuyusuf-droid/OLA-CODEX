namespace AutoTinyClone.Mcp;

public static class ComponentTools
{
    public static IEnumerable<McpToolDefinition> Create(IMcpFacadeWrapper facadeWrapper)
    {
        yield return new McpToolDefinition("list_components", facadeWrapper.ListComponents);
        yield return new McpToolDefinition("search_components", facadeWrapper.SearchComponents);
        yield return new McpToolDefinition("explain_component", facadeWrapper.ExplainComponent);
        yield return new McpToolDefinition("get_ola_catalog", facadeWrapper.GetOlaCatalog);
        yield return new McpToolDefinition("get_ola_runtime", facadeWrapper.GetOlaRuntime);
        yield return new McpToolDefinition("get_autotiny_capabilities", facadeWrapper.GetAutoTinyCapabilities);
    }
}