using System.Text.Json;

using AutoTinyClone.Components;

namespace AutoTinyClone.Service;

internal static class FlowInvocationParser
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public static ParsedFlow Parse(string flowJson)
    {
        if (string.IsNullOrWhiteSpace(flowJson))
        {
            return ParsedFlow.Unknown;
        }

        using var document = JsonDocument.Parse(flowJson);
        var root = document.RootElement;
        var invocations = ReadInvocationArray(root, "invocations")
            ?? ReadStepInvocations(root);

        return invocations is null
            ? ParsedFlow.Unknown
            : new ParsedFlow(invocations, IsKnownShape: true);
    }

    public static bool IsPureSafe(ParsedFlow flow, IComponentRegistry registry)
    {
        if (!flow.IsKnownShape || flow.Invocations.Count == 0)
        {
            return false;
        }

        var runtime = new FlowRuntime(registry);
        try
        {
            return flow.Invocations.All(invocation => runtime.CalculateRisk(invocation) < RiskLevel.High);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static IReadOnlyList<ComponentInvocation>? ReadInvocationArray(JsonElement root, string propertyName)
    {
        if (!TryGetProperty(root, propertyName, out var element) || element.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var invocations = new List<ComponentInvocation>();
        foreach (var item in element.EnumerateArray())
        {
            var invocation = ReadInvocation(item);
            if (invocation is not null)
            {
                invocations.Add(invocation);
            }
        }

        return invocations;
    }

    private static IReadOnlyList<ComponentInvocation>? ReadStepInvocations(JsonElement root)
    {
        if (!TryGetProperty(root, "steps", out var steps))
        {
            return null;
        }

        if (steps.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var invocations = new List<ComponentInvocation>();
        foreach (var step in steps.EnumerateArray())
        {
            if (step.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!TryGetProperty(step, "component", out var component))
            {
                return null;
            }

            var name = ReadString(component, "className") ?? ReadString(component, "name");
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            var parameters = ReadParameters(component);
            var disabled = TryGetProperty(step, "enabled", out var enabled) && enabled.ValueKind == JsonValueKind.False;
            invocations.Add(new ComponentInvocation(name, parameters, Disabled: disabled));
        }

        return invocations;
    }

    private static ComponentInvocation? ReadInvocation(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var name = ReadString(element, "name");
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return new ComponentInvocation(
            name,
            ReadParameters(element),
            ReadBool(element, "disabled"),
            ReadNested(element, "children"),
            ReadNested(element, "then"),
            ReadNested(element, "else"));
    }

    private static IReadOnlyDictionary<string, object?>? ReadParameters(JsonElement element)
    {
        if (!TryGetProperty(element, "parameters", out var parameters))
        {
            return null;
        }

        if (parameters.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return parameters.EnumerateObject().ToDictionary(
            property => property.Name,
            property => ConvertValue(property.Value),
            StringComparer.Ordinal);
    }

    private static IReadOnlyList<ComponentInvocation>? ReadNested(JsonElement element, string propertyName)
    {
        if (!TryGetProperty(element, propertyName, out var nested))
        {
            return null;
        }

        if (nested.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        return nested.EnumerateArray()
            .Select(ReadInvocation)
            .Where(invocation => invocation is not null)
            .Cast<ComponentInvocation>()
            .ToArray();
    }

    private static object? ConvertValue(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number when value.TryGetInt32(out var intValue) => intValue,
            JsonValueKind.Number when value.TryGetInt64(out var longValue) => longValue,
            JsonValueKind.Number when value.TryGetDouble(out var doubleValue) => doubleValue,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            _ => JsonSerializer.Deserialize<object?>(value.GetRawText(), Options)
        };
    }

    private static string? ReadString(JsonElement element, string propertyName)
    {
        return TryGetProperty(element, propertyName, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;
    }

    private static bool ReadBool(JsonElement element, string propertyName)
    {
        return TryGetProperty(element, propertyName, out var property) && property.ValueKind == JsonValueKind.True;
    }

    private static bool TryGetProperty(JsonElement element, string propertyName, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }
}

internal sealed record ParsedFlow(IReadOnlyList<ComponentInvocation> Invocations, bool IsKnownShape)
{
    public static ParsedFlow Unknown { get; } = new([], IsKnownShape: false);
}