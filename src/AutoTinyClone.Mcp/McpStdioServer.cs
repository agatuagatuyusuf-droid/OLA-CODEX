using System.Text.Json;

namespace AutoTinyClone.Mcp;

public sealed class McpStdioServer
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly McpToolRegistry _registry;
    private readonly TextReader _input;
    private readonly TextWriter _output;

    public McpStdioServer(McpToolRegistry registry, TextReader input, TextWriter output)
    {
        _registry = registry;
        _input = input;
        _output = output;
    }

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await _input.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            await WriteResponseAsync(HandleLine(line.TrimStart('\uFEFF')), cancellationToken);
        }
    }

    private object HandleLine(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind is not JsonValueKind.Object)
            {
                return Error(null, "InvalidRequest", "Request must be a JSON object.");
            }

            var id = ReadId(root);
            if (!root.TryGetProperty("tool", out var toolElement) || toolElement.ValueKind is not JsonValueKind.String)
            {
                return Error(id, "InvalidRequest", "Request must include a string tool property.");
            }

            var toolName = toolElement.GetString();
            if (string.IsNullOrWhiteSpace(toolName))
            {
                return Error(id, "InvalidRequest", "Request tool must not be empty.");
            }

            var argumentsResult = ReadArguments(root);
            if (argumentsResult.Error is not null)
            {
                return Error(id, "InvalidArguments", argumentsResult.Error);
            }

            var result = _registry.Dispatch(toolName, argumentsResult.Arguments);
            return result.Ok
                ? Success(id, result)
                : Error(
                    id,
                    result.Error?.Code ?? "ToolDispatchFailed",
                    result.Error?.Message ?? $"MCP tool '{toolName}' failed.",
                    new
                    {
                        tool = result.Tool,
                        status = result.Status,
                        content = result.Content
                    });
        }
        catch (JsonException exception)
        {
            return Error(null, "InvalidJson", exception.Message);
        }
    }

    private async Task WriteResponseAsync(object response, CancellationToken cancellationToken)
    {
        var line = JsonSerializer.Serialize(response, JsonOptions);
        await _output.WriteLineAsync(line.AsMemory(), cancellationToken);
        await _output.FlushAsync(cancellationToken);
    }

    private static object? ReadId(JsonElement root)
    {
        if (!root.TryGetProperty("id", out var idElement))
        {
            return null;
        }

        return idElement.ValueKind switch
        {
            JsonValueKind.String => idElement.GetString(),
            JsonValueKind.Number when idElement.TryGetInt64(out var value) => value,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            _ => idElement.GetRawText()
        };
    }

    private static ArgumentsReadResult ReadArguments(JsonElement root)
    {
        if (!root.TryGetProperty("arguments", out var argumentsElement) || argumentsElement.ValueKind is JsonValueKind.Null)
        {
            return new(new Dictionary<string, object?>(), null);
        }

        if (argumentsElement.ValueKind is not JsonValueKind.Object)
        {
            return new(null, "Request arguments must be a JSON object when provided.");
        }

        return new(ReadObject(argumentsElement), null);
    }

    private static Dictionary<string, object?> ReadObject(JsonElement element)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            result[property.Name] = ReadValue(property.Value);
        }

        return result;
    }

    private static object? ReadValue(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Object => ReadObject(element),
            JsonValueKind.Array => element.EnumerateArray().Select(ReadValue).ToArray(),
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number when element.TryGetInt64(out var integer) => integer,
            JsonValueKind.Number when element.TryGetDouble(out var number) => number,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            _ => element.GetRawText()
        };
    }

    private static object Success(object? id, ToolResult result)
        => new
        {
            id,
            result,
            error = (object?)null
        };

    private static object Error(object? id, string code, string message, object? data = null)
        => new
        {
            id,
            result = (object?)null,
            error = new
            {
                code,
                message,
                data
            }
        };

    private sealed record ArgumentsReadResult(
        IReadOnlyDictionary<string, object?>? Arguments,
        string? Error);
}