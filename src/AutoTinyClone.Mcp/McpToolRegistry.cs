namespace AutoTinyClone.Mcp;

public sealed class McpToolRegistry
{
    private static readonly IReadOnlyDictionary<string, object?> EmptyArguments =
        new Dictionary<string, object?>();

    private readonly IReadOnlyDictionary<string, Func<IReadOnlyDictionary<string, object?>, ToolResult>> _dispatchers;

    private McpToolRegistry(IEnumerable<McpToolDefinition> tools)
    {
        var dispatchers = new Dictionary<string, Func<IReadOnlyDictionary<string, object?>, ToolResult>>(StringComparer.Ordinal);

        foreach (var tool in tools)
        {
            dispatchers.Add(tool.Name, tool.Dispatch);
        }

        _dispatchers = dispatchers;
        ToolNames = dispatchers.Keys.ToArray();
    }

    public IReadOnlyList<string> ToolNames { get; }

    public static McpToolRegistry CreateDefault(IMcpFacadeWrapper? facadeWrapper = null)
    {
        var facade = facadeWrapper ?? new DefaultMcpFacadeWrapper();
        return new McpToolRegistry(
            StatusTools.Create(facade)
                .Concat(ComponentTools.Create(facade))
                .Concat(PlanningTools.Create(facade))
                .Concat(FlowTools.Create(facade))
                .Concat(RunTools.Create(facade))
                .Concat(AuditTools.Create(facade)));
    }

    public ToolResult Dispatch(string toolName, IReadOnlyDictionary<string, object?>? arguments = null)
    {
        if (!_dispatchers.TryGetValue(toolName, out var dispatcher))
        {
            return ToolResult.Failure(
                toolName,
                ToolResultStatus.Rejected,
                "ToolNotRegistered",
                $"MCP tool '{toolName}' is not registered.");
        }

        try
        {
            return dispatcher(arguments ?? EmptyArguments);
        }
        catch (Exception exception)
        {
            return ToolResult.Failure(
                toolName,
                ToolResultStatus.Failed,
                "ToolDispatchFailed",
                exception.Message);
        }
    }
}

public sealed record McpToolDefinition(
    string Name,
    Func<IReadOnlyDictionary<string, object?>, ToolResult> Dispatch);