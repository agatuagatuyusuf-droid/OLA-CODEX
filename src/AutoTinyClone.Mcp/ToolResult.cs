using System.Text.Json.Serialization;

namespace AutoTinyClone.Mcp;

public static class ToolResultStatus
{
    public const string Completed = "Completed";
    public const string Failed = "Failed";
    public const string PlanRequired = "PlanRequired";
    public const string Rejected = "Rejected";
    public const string WaitingApproval = "WaitingApproval";
}

public sealed record ToolError(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message);

public sealed record ToolResult(
    [property: JsonPropertyName("ok")]
    bool Ok,
    [property: JsonPropertyName("tool")]
    string Tool,
    [property: JsonPropertyName("status")]
    string Status,
    [property: JsonPropertyName("content")]
    object? Content,
    [property: JsonPropertyName("error")]
    ToolError? Error)
{
    public static ToolResult Success(string tool, string status, object? content)
        => new(true, tool, status, content, null);

    public static ToolResult Failure(string tool, string status, string code, string message, object? content = null)
        => new(false, tool, status, content, new ToolError(code, message));
}