using System.Collections;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using AutoTinyClone.Core;

namespace AutoTinyClone.Components;

public enum RiskLevel
{
    None = 0,
    Low = 1,
    Medium = 2,
    High = 3,
    Critical = 4
}

public enum TargetRequirement
{
    None,
    FileSystem,
    Network,
    Process,
    Desktop,
    ScriptHost,
    Mobile,
    Browser
}

public enum VerificationStatus
{
    VerifiedPure,
    VerifiedRuntime,
    ManifestOnly
}

public enum ComponentResultStatus
{
    Success,
    Failed,
    ApprovalRequired,
    Skipped,
    Break,
    Continue
}

public sealed record RiskMetadata
{
    public RiskMetadata(RiskLevel level, string? reason = null, bool? requiresApproval = null)
    {
        Level = level;
        Reason = reason ?? string.Empty;
        RequiresApproval = requiresApproval ?? level >= RiskLevel.High;
    }

    public RiskLevel Level { get; }

    public string Reason { get; }

    public bool RequiresApproval { get; }
}

public sealed record ComponentAlias(string Name, bool IsDeprecated = false, string? Replacement = null);

public sealed record ComponentParameter(
    string Type,
    bool Required = false,
    string? Description = null,
    string ControlKind = "text");

public sealed record ComponentSchema(IReadOnlyDictionary<string, ComponentParameter> Parameters)
{
    public static ComponentSchema Empty { get; } = new(new Dictionary<string, ComponentParameter>());
}

public sealed record ComponentDefinition(
    string CanonicalName,
    string Version,
    string Category,
    RiskMetadata Risk,
    IReadOnlyList<string> Dependencies,
    TargetRequirement TargetRequirement,
    VerificationStatus VerificationStatus,
    ComponentSchema Schema,
    IReadOnlyList<ComponentAlias> Aliases,
    IComponent Component);

public sealed record ComponentResolution(ComponentDefinition Definition, IReadOnlyList<string> Warnings);

public sealed record ComponentInvocation(
    string Name,
    IReadOnlyDictionary<string, object?>? Parameters = null,
    bool Disabled = false,
    IReadOnlyList<ComponentInvocation>? Children = null,
    IReadOnlyList<ComponentInvocation>? Then = null,
    IReadOnlyList<ComponentInvocation>? Else = null);

public sealed record ComponentExecutionContext(
    IDictionary<string, object?> Variables,
    IEvidenceWriter EvidenceWriter,
    ApprovalPolicy ApprovalPolicy,
    string WorkingDirectory,
    IOlaRuntime? OlaRuntime = null,
    OlaExecutionPolicy? OlaPolicy = null);

public sealed record ComponentResult(
    bool IsSuccess,
    ComponentResultStatus Status,
    string Reason = "",
    bool ShouldStopFlow = false,
    bool ShouldBreakLoop = false,
    bool ShouldContinueLoop = false)
{
    public static ComponentResult Success(string reason = "") => new(true, ComponentResultStatus.Success, reason);

    public static ComponentResult Failed(string reason) => new(false, ComponentResultStatus.Failed, reason);

    public static ComponentResult StopFlow(string reason = "Flow stopped") => new(true, ComponentResultStatus.Success, reason, ShouldStopFlow: true);

    public static ComponentResult BreakLoop(string reason = "Break loop") => new(true, ComponentResultStatus.Break, reason, ShouldBreakLoop: true);

    public static ComponentResult ContinueLoop(string reason = "Continue loop") => new(true, ComponentResultStatus.Continue, reason, ShouldContinueLoop: true);

    public static ComponentResult ApprovalRequired(string reason) => new(false, ComponentResultStatus.ApprovalRequired, reason);

    public static ComponentResult Skipped(string reason = "Skipped") => new(true, ComponentResultStatus.Skipped, reason);
}

public interface IComponent
{
    Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default);
}

public interface IComponentRegistry
{
    IReadOnlyList<ComponentDefinition> Definitions { get; }

    ComponentResolution Resolve(string name);
}

public sealed class ApprovalPolicy
{
    private ApprovalPolicy(bool approveHighRisk)
    {
        _approveHighRisk = approveHighRisk;
    }

    private readonly bool _approveHighRisk;

    public static ApprovalPolicy AllowAll { get; } = new(approveHighRisk: true);

    public static ApprovalPolicy RequireExplicitApproval { get; } = new(approveHighRisk: false);

    public bool IsApproved(ComponentDefinition definition, ComponentInvocation invocation, RiskLevel effectiveRisk)
    {
        return effectiveRisk < RiskLevel.High || _approveHighRisk;
    }
}

public sealed class DuplicateComponentDefinitionException : InvalidOperationException
{
    public DuplicateComponentDefinitionException(string message)
        : base(message)
    {
    }
}

public sealed class AmbiguousComponentAliasException : InvalidOperationException
{
    public AmbiguousComponentAliasException(string message)
        : base(message)
    {
    }
}

public sealed class UnknownComponentException : InvalidOperationException
{
    public UnknownComponentException(string message)
        : base(message)
    {
    }
}

public sealed record EvidenceEntry(
    string Kind,
    string Content,
    string RelativePath,
    string Sha256,
    string Reason = "");

public interface IEvidenceWriter
{
    Task<EvidenceEntry> WriteAsync(
        string relativePath,
        string content,
        string kind = "evidence",
        string? reason = null,
        CancellationToken cancellationToken = default);
}

public sealed class InMemoryEvidenceWriter : IEvidenceWriter
{
    private readonly List<EvidenceEntry> _entries = [];

    public IReadOnlyList<EvidenceEntry> Entries => _entries;

    public Task<EvidenceEntry> WriteAsync(
        string relativePath,
        string content,
        string kind = "evidence",
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedPath = NormalizeRelativePath(relativePath);
        var entry = new EvidenceEntry(kind, content, normalizedPath, ComputeSha256(content), reason ?? string.Empty);
        _entries.Add(entry);
        return Task.FromResult(entry);
    }

    internal static string NormalizeRelativePath(string relativePath)
    {
        return SafeRelativePath.Require(relativePath, nameof(relativePath));
    }

    internal static string ComputeSha256(string content)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(content));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}

public sealed class FileEvidenceWriter : IEvidenceWriter
{
    private readonly string _rootDirectory;

    public FileEvidenceWriter(string rootDirectory)
    {
        _rootDirectory = Path.GetFullPath(rootDirectory);
    }

    public async Task<EvidenceEntry> WriteAsync(
        string relativePath,
        string content,
        string kind = "evidence",
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedPath = InMemoryEvidenceWriter.NormalizeRelativePath(relativePath);
        var fullPath = Path.GetFullPath(Path.Combine(_rootDirectory, normalizedPath));
        if (!fullPath.StartsWith(_rootDirectory, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Evidence path escapes the evidence root.", nameof(relativePath));
        }

        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await File.WriteAllTextAsync(fullPath, content, Encoding.UTF8, cancellationToken);
        return new EvidenceEntry(kind, content, normalizedPath, InMemoryEvidenceWriter.ComputeSha256(content), reason ?? string.Empty);
    }
}

public sealed class BuiltInComponentRegistry : IComponentRegistry
{
    private readonly Dictionary<string, ComponentDefinition> _canonical = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ComponentDefinition> _activeAliases = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<(ComponentDefinition Definition, ComponentAlias Alias)>> _deprecatedAliases = new(StringComparer.OrdinalIgnoreCase);

    public BuiltInComponentRegistry(IEnumerable<ComponentDefinition> definitions)
    {
        Definitions = definitions.ToArray();
        BuildIndexes(Definitions);
    }

    public static BuiltInComponentRegistry Default { get; } = new(CreateBuiltIns());

    public IReadOnlyList<ComponentDefinition> Definitions { get; }

    public ComponentResolution Resolve(string name)
    {
        var key = NormalizeName(name);

        if (_canonical.TryGetValue(key, out var canonicalDefinition))
        {
            return new ComponentResolution(canonicalDefinition, []);
        }

        if (_activeAliases.TryGetValue(key, out var aliasedDefinition))
        {
            return new ComponentResolution(aliasedDefinition, []);
        }

        if (_deprecatedAliases.TryGetValue(key, out var deprecatedMatches))
        {
            if (deprecatedMatches.Count > 1)
            {
                throw new AmbiguousComponentAliasException($"Alias '{name}' resolves to multiple components.");
            }

            var match = deprecatedMatches[0];
            var replacement = match.Alias.Replacement ?? match.Definition.CanonicalName;
            return new ComponentResolution(
                match.Definition,
                [$"Alias '{name}' is deprecated; use '{replacement}' instead."]);
        }

        throw new UnknownComponentException($"Unknown component '{name}'.");
    }

    private void BuildIndexes(IReadOnlyList<ComponentDefinition> definitions)
    {
        foreach (var definition in definitions)
        {
            var canonicalName = NormalizeName(definition.CanonicalName);
            if (!_canonical.TryAdd(canonicalName, definition))
            {
                throw new DuplicateComponentDefinitionException($"Duplicate component canonical name '{definition.CanonicalName}'.");
            }
        }

        foreach (var definition in definitions)
        {
            foreach (var alias in definition.Aliases)
            {
                var aliasName = NormalizeName(alias.Name);
                if (_canonical.ContainsKey(aliasName) && !_canonical[aliasName].CanonicalName.Equals(definition.CanonicalName, StringComparison.OrdinalIgnoreCase))
                {
                    throw new DuplicateComponentDefinitionException($"Alias '{alias.Name}' conflicts with a canonical component name.");
                }

                if (alias.IsDeprecated)
                {
                    if (!_deprecatedAliases.TryGetValue(aliasName, out var matches))
                    {
                        matches = [];
                        _deprecatedAliases[aliasName] = matches;
                    }

                    matches.Add((definition, alias));
                    continue;
                }

                if (!_activeAliases.TryAdd(aliasName, definition))
                {
                    throw new DuplicateComponentDefinitionException($"Duplicate component alias '{alias.Name}'.");
                }
            }
        }
    }

    private static string NormalizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Component name is required.", nameof(name));
        }

        return name.Trim().ToLowerInvariant();
    }

    private static IEnumerable<ComponentDefinition> CreateBuiltIns()
    {
        yield return Safe("log", "diagnostics", Schema(("message", "string", true)), new LogComponent(), [new ComponentAlias("print", IsDeprecated: true, Replacement: "log")]);
        yield return Safe("start", "control", ComponentSchema.Empty, new ContainerComponent());
        yield return Safe("delay", "timing", Schema(("milliseconds", "integer", false)), new DelayComponent());
        yield return Safe("set-variable", "state", Schema(("name", "string", true), ("value", "any", false)), new SetVariableComponent());
        yield return Safe("if", "control", Schema(("variable", "string", false), ("condition", "boolean", false)), new ContainerComponent());
        yield return Safe("else", "control", ComponentSchema.Empty, new ContainerComponent());
        yield return Safe("loop", "control", Schema(("count", "integer", false)), new ContainerComponent());
        yield return Safe("break", "control", ComponentSchema.Empty, new BreakComponent());
        yield return Safe("continue", "control", ComponentSchema.Empty, new ContinueComponent());
        yield return Safe("stop-flow", "control", ComponentSchema.Empty, new StopFlowComponent());
        yield return Safe("step-group", "control", ComponentSchema.Empty, new ContainerComponent());
        yield return Safe("transform-text", "data", Schema(("input", "string", true), ("mode", "string", false), ("output", "string", false)), new TransformTextComponent());
        yield return Safe("json-query", "data", Schema(("json", "string", true), ("path", "string", true), ("output", "string", false)), new JsonQueryComponent());
        yield return Safe("table-loop", "data", Schema(("rows", "array", true), ("itemVariable", "string", false), ("indexVariable", "string", false)), new ContainerComponent());

        yield return HighRisk("file-read", "filesystem", TargetRequirement.FileSystem, Schema(("path", "string", true), ("output", "string", false)), new FileReadComponent(), VerificationStatus.VerifiedRuntime, "High-risk filesystem runtime component.");
        yield return HighRisk("file-write", "filesystem", TargetRequirement.FileSystem, Schema(("path", "string", true), ("content", "string", false)), new FileWriteComponent(), VerificationStatus.VerifiedRuntime, "High-risk filesystem runtime component.");
        yield return HighRisk("file-delete", "filesystem", TargetRequirement.FileSystem, Schema(("path", "string", true)), new FileDeleteComponent(), VerificationStatus.VerifiedRuntime, "High-risk filesystem runtime component.");
        yield return HighRisk("http-request", "network", TargetRequirement.Network, Schema(("url", "string", true), ("method", "string", false)));
        yield return HighRisk("run-process", "process", TargetRequirement.Process, Schema(("fileName", "string", true), ("arguments", "string", false)));
        yield return HighRisk(
            "euler-window-plugin",
            "desktop-vision",
            TargetRequirement.Desktop,
            Schema(("targetRef", "string", true), ("bindingProfile", "string", false), ("captureBackend", "string", false)),
            reason: "欧拉窗口视觉插件是高风险桌面目标绑定占位，需要审批后才能进入真实驱动阶段。",
            aliases: [new ComponentAlias("ou-la"), new ComponentAlias("euler-plugin"), new ComponentAlias("欧拉")]);
        yield return HighRisk(
            "screenshot",
            "desktop-vision",
            TargetRequirement.Desktop,
            Schema(("targetRef", "string", false), ("roi", "string", false)),
            aliases: [new ComponentAlias("截图")]);
        yield return HighRisk(
            "ocr",
            "desktop-vision",
            TargetRequirement.Desktop,
            Schema(("targetRef", "string", false), ("roi", "string", false), ("language", "string", false)),
            aliases: [new ComponentAlias("文字识别"), new ComponentAlias("识图")]);
        yield return HighRisk(
            "find-image",
            "desktop-vision",
            TargetRequirement.Desktop,
            Schema(("targetRef", "string", false), ("imageRef", "string", true), ("threshold", "number", false)),
            aliases: [new ComponentAlias("识图找图"), new ComponentAlias("image-recognition")]);
        yield return HighRisk(
            "color-detect",
            "desktop-vision",
            TargetRequirement.Desktop,
            Schema(("targetRef", "string", false), ("roi", "string", false), ("color", "string", true)),
            reason: "颜色识别是高风险桌面视觉占位，需要审批后才能进入真实驱动阶段。",
            aliases: [new ComponentAlias("color-recognition"), new ComponentAlias("颜色识别")]);
        yield return HighRisk("click", "desktop-input", TargetRequirement.Desktop, Schema(("x", "number", true), ("y", "number", true)));
        yield return HighRisk("keyboard-input", "desktop-input", TargetRequirement.Desktop, Schema(("text", "string", true)));
        yield return HighRisk("script", "scripting", TargetRequirement.ScriptHost, Schema(("language", "string", true), ("code", "string", true)));
        yield return HighRisk("window", "desktop-window", TargetRequirement.Desktop, Schema(("title", "string", false)));
        yield return HighRisk("find-window", "desktop-window", TargetRequirement.Desktop, Schema(("title", "string", false), ("className", "string", false), ("process", "string", false)));
        yield return HighRisk("bind-window", "desktop-window", TargetRequirement.Desktop, Schema(("windowSelector", "string", true), ("bindMode", "string", false)));
        yield return HighRisk("window-screenshot", "desktop-window", TargetRequirement.Desktop, Schema(("targetRef", "string", true), ("captureBackend", "string", false)));
        yield return HighRisk("window-click", "desktop-window", TargetRequirement.Desktop, Schema(("targetRef", "string", true), ("x", "number", true), ("y", "number", true)));
        yield return HighRisk("mobile", "mobile", TargetRequirement.Mobile, Schema(("device", "string", false), ("action", "string", true)));
        yield return HighRisk("browser", "browser", TargetRequirement.Browser, Schema(("url", "string", false), ("action", "string", true)));

        foreach (ComponentDefinition olaDefinition in OlaFunctionCatalog.Default.CreateComponentDefinitions())
        {
            yield return olaDefinition;
        }

        foreach (ComponentDefinition autoTinyDefinition in AutoTinyCapabilityCatalog.Default.CreateComponentDefinitions())
        {
            yield return autoTinyDefinition;
        }
    }

    private static ComponentDefinition Safe(
        string canonicalName,
        string category,
        ComponentSchema schema,
        IComponent component,
        IReadOnlyList<ComponentAlias>? aliases = null)
    {
        return new ComponentDefinition(
            canonicalName,
            "1.0.0",
            category,
            new RiskMetadata(RiskLevel.Low),
            [],
            TargetRequirement.None,
            VerificationStatus.VerifiedPure,
            schema,
            aliases ?? [],
            component);
    }

    private static ComponentDefinition HighRisk(
        string canonicalName,
        string category,
        TargetRequirement targetRequirement,
        ComponentSchema schema,
        IComponent? component = null,
        VerificationStatus verificationStatus = VerificationStatus.ManifestOnly,
        string reason = "High-risk manifest placeholder.",
        IReadOnlyList<ComponentAlias>? aliases = null)
    {
        return new ComponentDefinition(
            canonicalName,
            "1.0.0",
            category,
            new RiskMetadata(RiskLevel.High, reason),
            [],
            targetRequirement,
            verificationStatus,
            schema,
            aliases ?? [],
            component ?? new PlaceholderComponent(canonicalName));
    }

    private static ComponentSchema Schema(params (string Name, string Type, bool Required)[] parameters)
    {
        return new ComponentSchema(parameters.ToDictionary(
            parameter => parameter.Name,
            parameter => new ComponentParameter(parameter.Type, parameter.Required)));
    }
}

public sealed class FlowRuntime
{
    private readonly IComponentRegistry _registry;

    public FlowRuntime(IComponentRegistry registry)
    {
        _registry = registry;
    }

    public RiskLevel CalculateRisk(ComponentInvocation invocation)
    {
        if (invocation.Disabled)
        {
            return RiskLevel.None;
        }

        var definition = _registry.Resolve(invocation.Name).Definition;
        var risk = definition.Risk.Level;

        foreach (var child in EnumerateChildren(invocation))
        {
            var childRisk = CalculateRisk(child);
            if (childRisk > risk)
            {
                risk = childRisk;
            }
        }

        return risk;
    }

    public async Task<ComponentResult> ExecuteAsync(
        IReadOnlyList<ComponentInvocation> invocations,
        ComponentExecutionContext context,
        CancellationToken cancellationToken = default)
    {
        foreach (var invocation in invocations)
        {
            var result = await ExecuteInvocationAsync(invocation, context, cancellationToken);
            if (!result.IsSuccess || result.ShouldStopFlow || result.ShouldBreakLoop || result.ShouldContinueLoop)
            {
                return result;
            }
        }

        return ComponentResult.Success();
    }

    private async Task<ComponentResult> ExecuteInvocationAsync(
        ComponentInvocation invocation,
        ComponentExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (invocation.Disabled)
        {
            return ComponentResult.Skipped();
        }

        var resolution = _registry.Resolve(invocation.Name);
        var definition = resolution.Definition;
        var effectiveRisk = CalculateRisk(invocation);
        if (definition.Risk.RequiresApproval && !context.ApprovalPolicy.IsApproved(definition, invocation, effectiveRisk)
            || effectiveRisk >= RiskLevel.High && !context.ApprovalPolicy.IsApproved(definition, invocation, effectiveRisk))
        {
            return ComponentResult.ApprovalRequired($"Component '{definition.CanonicalName}' requires approval for risk '{effectiveRisk}'.");
        }

        var result = definition.CanonicalName switch
        {
            "if" => await ExecuteIfAsync(invocation, context, cancellationToken),
            "loop" => await ExecuteLoopAsync(invocation, context, cancellationToken),
            "start" or "else" or "step-group" => await ExecuteAsync(invocation.Children ?? [], context, cancellationToken),
            "table-loop" => await ExecuteTableLoopAsync(invocation, context, cancellationToken),
            _ => await definition.Component.ExecuteAsync(context, invocation, cancellationToken)
        };

        if (!result.IsSuccess && result.Status == ComponentResultStatus.Failed)
        {
            await context.EvidenceWriter.WriteAsync(
                $"failures/{Guid.NewGuid():N}.txt",
                result.Reason,
                "component.failed",
                result.Reason,
                cancellationToken);
        }

        return result;
    }

    private async Task<ComponentResult> ExecuteIfAsync(
        ComponentInvocation invocation,
        ComponentExecutionContext context,
        CancellationToken cancellationToken)
    {
        var condition = ResolveCondition(invocation, context);
        return await ExecuteAsync(condition ? invocation.Then ?? [] : invocation.Else ?? [], context, cancellationToken);
    }

    private async Task<ComponentResult> ExecuteLoopAsync(
        ComponentInvocation invocation,
        ComponentExecutionContext context,
        CancellationToken cancellationToken)
    {
        var count = GetInt(invocation, "count", defaultValue: 0);
        for (var i = 0; i < count; i++)
        {
            var result = await ExecuteAsync(invocation.Children ?? [], context, cancellationToken);
            if (result.ShouldBreakLoop)
            {
                return ComponentResult.Success();
            }

            if (result.ShouldContinueLoop)
            {
                continue;
            }

            if (!result.IsSuccess || result.ShouldStopFlow)
            {
                return result;
            }
        }

        return ComponentResult.Success();
    }

    private async Task<ComponentResult> ExecuteTableLoopAsync(
        ComponentInvocation invocation,
        ComponentExecutionContext context,
        CancellationToken cancellationToken)
    {
        var rows = GetRows(invocation);
        var itemVariable = GetString(invocation, "itemVariable", "row");
        var indexVariable = GetString(invocation, "indexVariable", "rowIndex");

        for (var i = 0; i < rows.Count; i++)
        {
            context.Variables[itemVariable] = rows[i];
            context.Variables[indexVariable] = i;

            var result = await ExecuteAsync(invocation.Children ?? [], context, cancellationToken);
            if (result.ShouldBreakLoop)
            {
                return ComponentResult.Success();
            }

            if (result.ShouldContinueLoop)
            {
                continue;
            }

            if (!result.IsSuccess || result.ShouldStopFlow)
            {
                return result;
            }
        }

        return ComponentResult.Success();
    }

    private static bool ResolveCondition(ComponentInvocation invocation, ComponentExecutionContext context)
    {
        if (invocation.Parameters is null)
        {
            return false;
        }

        if (invocation.Parameters.TryGetValue("condition", out var directCondition))
        {
            return ConvertToBool(directCondition);
        }

        if (invocation.Parameters.TryGetValue("variable", out var variableName) && variableName is string name
            && context.Variables.TryGetValue(name, out var variableValue))
        {
            return ConvertToBool(variableValue);
        }

        return false;
    }

    private static bool ConvertToBool(object? value)
    {
        return value switch
        {
            bool boolValue => boolValue,
            string stringValue when bool.TryParse(stringValue, out var parsed) => parsed,
            int intValue => intValue != 0,
            long longValue => longValue != 0,
            _ => false
        };
    }

    private static int GetInt(ComponentInvocation invocation, string key, int defaultValue)
    {
        if (invocation.Parameters is null || !invocation.Parameters.TryGetValue(key, out var value))
        {
            return defaultValue;
        }

        return value switch
        {
            int intValue => intValue,
            long longValue => checked((int)longValue),
            string stringValue when int.TryParse(stringValue, out var parsed) => parsed,
            _ => defaultValue
        };
    }

    private static string GetString(ComponentInvocation invocation, string key, string defaultValue)
    {
        if (invocation.Parameters is null || !invocation.Parameters.TryGetValue(key, out var value) || value is null)
        {
            return defaultValue;
        }

        var text = value.ToString();
        return string.IsNullOrWhiteSpace(text) ? defaultValue : text;
    }

    private static IReadOnlyList<object?> GetRows(ComponentInvocation invocation)
    {
        if (invocation.Parameters is null || !invocation.Parameters.TryGetValue("rows", out var value) || value is null)
        {
            return [];
        }

        if (value is JsonElement jsonElement)
        {
            return jsonElement.ValueKind == JsonValueKind.Array
                ? jsonElement.EnumerateArray().Select(JsonQueryComponent.ToValue).ToArray()
                : [];
        }

        if (value is string json)
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Array
                ? document.RootElement.EnumerateArray().Select(JsonQueryComponent.ToValue).ToArray()
                : [];
        }

        if (value is IEnumerable enumerable && value is not string)
        {
            return enumerable.Cast<object?>().ToArray();
        }

        return [];
    }

    private static IEnumerable<ComponentInvocation> EnumerateChildren(ComponentInvocation invocation)
    {
        foreach (var child in invocation.Children ?? [])
        {
            yield return child;
        }

        foreach (var child in invocation.Then ?? [])
        {
            yield return child;
        }

        foreach (var child in invocation.Else ?? [])
        {
            yield return child;
        }
    }
}

internal sealed class LogComponent : IComponent
{
    public async Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        if (invocation.Parameters is null || !invocation.Parameters.TryGetValue("message", out var rawMessage) || rawMessage is null)
        {
            return ComponentResult.Failed("Log component requires a 'message' parameter.");
        }

        var message = rawMessage.ToString() ?? string.Empty;
        await context.EvidenceWriter.WriteAsync($"logs/{Guid.NewGuid():N}.txt", message, "log", cancellationToken: cancellationToken);
        return ComponentResult.Success();
    }
}

internal sealed class DelayComponent : IComponent
{
    public async Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        var milliseconds = Math.Max(0, Math.Min(FlowRuntimePrivate.GetInt(invocation, "milliseconds", 0), 30_000));
        if (milliseconds > 0)
        {
            await Task.Delay(milliseconds, cancellationToken);
        }

        return ComponentResult.Success();
    }
}

internal sealed class SetVariableComponent : IComponent
{
    public Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        if (invocation.Parameters is null || !invocation.Parameters.TryGetValue("name", out var rawName) || rawName is not string name || string.IsNullOrWhiteSpace(name))
        {
            return Task.FromResult(ComponentResult.Failed("SetVariable component requires a 'name' parameter."));
        }

        invocation.Parameters.TryGetValue("value", out var value);
        context.Variables[name] = value;
        return Task.FromResult(ComponentResult.Success());
    }
}

internal sealed class StopFlowComponent : IComponent
{
    public Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(ComponentResult.StopFlow());
    }
}

internal sealed class BreakComponent : IComponent
{
    public Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(ComponentResult.BreakLoop());
    }
}

internal sealed class ContinueComponent : IComponent
{
    public Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(ComponentResult.ContinueLoop());
    }
}

internal sealed class ContainerComponent : IComponent
{
    public Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(ComponentResult.Success());
    }
}

internal sealed class TransformTextComponent : IComponent
{
    public Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetRequiredString(invocation, "input", out var input, out var error))
        {
            return Task.FromResult(ComponentResult.Failed(error));
        }

        var mode = GetOptionalString(invocation, "mode", "none").ToLowerInvariant();
        var output = GetOptionalString(invocation, "output", "result");
        var transformed = mode switch
        {
            "none" or "identity" => input,
            "trim" => input.Trim(),
            "upper" or "uppercase" => input.ToUpperInvariant(),
            "lower" or "lowercase" => input.ToLowerInvariant(),
            _ => null
        };

        if (transformed is null)
        {
            return Task.FromResult(ComponentResult.Failed($"Unsupported transform-text mode '{mode}'."));
        }

        context.Variables[output] = transformed;
        return Task.FromResult(ComponentResult.Success());
    }

    internal static bool TryGetRequiredString(ComponentInvocation invocation, string key, out string value, out string error)
    {
        if (invocation.Parameters is not null
            && invocation.Parameters.TryGetValue(key, out var rawValue)
            && rawValue is not null)
        {
            value = rawValue.ToString() ?? string.Empty;
            error = string.Empty;
            return true;
        }

        value = string.Empty;
        error = $"Component requires a '{key}' parameter.";
        return false;
    }

    internal static string GetOptionalString(ComponentInvocation invocation, string key, string defaultValue)
    {
        if (invocation.Parameters is null || !invocation.Parameters.TryGetValue(key, out var value) || value is null)
        {
            return defaultValue;
        }

        var text = value.ToString();
        return string.IsNullOrWhiteSpace(text) ? defaultValue : text;
    }
}

internal sealed class JsonQueryComponent : IComponent
{
    public Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        if (!TransformTextComponent.TryGetRequiredString(invocation, "json", out var json, out var error))
        {
            return Task.FromResult(ComponentResult.Failed(error));
        }

        if (!TransformTextComponent.TryGetRequiredString(invocation, "path", out var path, out error))
        {
            return Task.FromResult(ComponentResult.Failed(error));
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (!TrySelect(document.RootElement, path, out var selected))
            {
                return Task.FromResult(ComponentResult.Failed($"JSON path '{path}' was not found."));
            }

            var output = TransformTextComponent.GetOptionalString(invocation, "output", "result");
            context.Variables[output] = ToValue(selected);
            return Task.FromResult(ComponentResult.Success());
        }
        catch (JsonException exception)
        {
            return Task.FromResult(ComponentResult.Failed($"Invalid JSON: {exception.Message}"));
        }
    }

    internal static object? ToValue(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number when element.TryGetInt64(out var integer) => integer,
            JsonValueKind.Number when element.TryGetDouble(out var number) => number,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            JsonValueKind.Array => element.EnumerateArray().Select(ToValue).ToArray(),
            JsonValueKind.Object => element.EnumerateObject().ToDictionary(property => property.Name, property => ToValue(property.Value), StringComparer.OrdinalIgnoreCase),
            _ => element.GetRawText()
        };
    }

    private static bool TrySelect(JsonElement root, string path, out JsonElement selected)
    {
        selected = root;
        var normalized = path.Trim();
        if (normalized == "$")
        {
            return true;
        }

        if (normalized.StartsWith("$.", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        if (normalized.StartsWith('$'))
        {
            normalized = normalized[1..];
        }

        normalized = normalized.TrimStart('.');
        foreach (var segment in normalized.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryApplySegment(ref selected, segment))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryApplySegment(ref JsonElement current, string segment)
    {
        var bracketStart = segment.IndexOf('[');
        var propertyName = bracketStart < 0 ? segment : segment[..bracketStart];
        if (!string.IsNullOrEmpty(propertyName))
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(propertyName, out current))
            {
                return false;
            }
        }

        var index = bracketStart;
        while (index >= 0 && index < segment.Length)
        {
            var close = segment.IndexOf(']', index);
            if (close < 0
                || !int.TryParse(segment[(index + 1)..close], out var arrayIndex)
                || current.ValueKind != JsonValueKind.Array
                || arrayIndex < 0
                || arrayIndex >= current.GetArrayLength())
            {
                return false;
            }

            current = current.EnumerateArray().ElementAt(arrayIndex);
            index = segment.IndexOf('[', close);
        }

        return true;
    }
}

internal abstract class FileComponentBase : IComponent
{
    public abstract Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default);

    protected static bool TryResolvePath(ComponentExecutionContext context, ComponentInvocation invocation, out string fullPath, out string error)
    {
        fullPath = string.Empty;
        if (!TransformTextComponent.TryGetRequiredString(invocation, "path", out var relativePath, out error))
        {
            return false;
        }

        try
        {
            var normalizedPath = SafeRelativePath.Require(relativePath, "path");
            var root = Path.GetFullPath(context.WorkingDirectory);
            fullPath = Path.GetFullPath(Path.Combine(root, normalizedPath));
            var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                error = "Path must stay within the working directory.";
                return false;
            }

            error = string.Empty;
            return true;
        }
        catch (ArgumentException exception)
        {
            error = exception.Message;
            return false;
        }
    }
}

internal sealed class FileReadComponent : FileComponentBase
{
    public override async Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolvePath(context, invocation, out var fullPath, out var error))
        {
            return ComponentResult.Failed(error);
        }

        if (!File.Exists(fullPath))
        {
            return ComponentResult.Failed("File does not exist.");
        }

        var output = TransformTextComponent.GetOptionalString(invocation, "output", "content");
        context.Variables[output] = await File.ReadAllTextAsync(fullPath, Encoding.UTF8, cancellationToken);
        return ComponentResult.Success();
    }
}

internal sealed class FileWriteComponent : FileComponentBase
{
    public override async Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolvePath(context, invocation, out var fullPath, out var error))
        {
            return ComponentResult.Failed(error);
        }

        var content = TransformTextComponent.GetOptionalString(invocation, "content", string.Empty);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await File.WriteAllTextAsync(fullPath, content, Encoding.UTF8, cancellationToken);
        return ComponentResult.Success();
    }
}

internal sealed class FileDeleteComponent : FileComponentBase
{
    public override Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolvePath(context, invocation, out var fullPath, out var error))
        {
            return Task.FromResult(ComponentResult.Failed(error));
        }

        if (Directory.Exists(fullPath))
        {
            return Task.FromResult(ComponentResult.Failed("File-delete only deletes files."));
        }

        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.FromResult(ComponentResult.Success());
    }
}

internal sealed class PlaceholderComponent : IComponent
{
    private readonly string _canonicalName;

    public PlaceholderComponent(string canonicalName)
    {
        _canonicalName = canonicalName;
    }

    public Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(ComponentResult.Failed($"Component '{_canonicalName}' is a manifest-only placeholder and does not perform real side effects."));
    }
}

internal static class FlowRuntimePrivate
{
    public static int GetInt(ComponentInvocation invocation, string key, int defaultValue)
    {
        if (invocation.Parameters is null || !invocation.Parameters.TryGetValue(key, out var value))
        {
            return defaultValue;
        }

        return value switch
        {
            int intValue => intValue,
            long longValue => checked((int)longValue),
            string stringValue when int.TryParse(stringValue, out var parsed) => parsed,
            _ => defaultValue
        };
    }
}