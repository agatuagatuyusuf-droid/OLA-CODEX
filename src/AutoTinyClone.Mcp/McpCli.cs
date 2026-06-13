namespace AutoTinyClone.Mcp;

public static class McpCli
{
    public static async Task<int> RunAsync(
        string[] args,
        TextReader input,
        TextWriter output,
        McpToolRegistry? registry = null,
        CancellationToken cancellationToken = default)
    {
        var toolRegistry = registry ?? McpToolRegistry.CreateDefault();

        if (args is ["--list-tools"])
        {
            WriteToolList(toolRegistry, output);
            return 0;
        }

        var server = new McpStdioServer(toolRegistry, input, output);
        await server.RunAsync(cancellationToken);
        return 0;
    }

    public static void WriteToolList(McpToolRegistry registry, TextWriter output)
    {
        foreach (var toolName in registry.ToolNames)
        {
            output.WriteLine(toolName);
        }
    }
}