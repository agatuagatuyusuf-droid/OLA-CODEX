using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoTinyClone.Core;

public sealed class AutoflowPackage
{
    public int SchemaVersion { get; set; } = PackageJsonSerializer.CurrentSchemaVersion;

    public string? PackageId { get; set; }

    public PackageMetadata? Metadata { get; set; }

    public IList<PackageAsset> Assets { get; set; } = [];

    public IList<KnowledgeRef> Knowledge { get; set; } = [];

    public IList<ProjectNode> Nodes { get; set; } = [];

    public ExecutionProfile? ExecutionProfile { get; set; }

    public IList<RunRecord> Runs { get; set; } = [];

    [JsonExtensionData]
    public IDictionary<string, JsonElement> ExtensionData { get; set; } = new Dictionary<string, JsonElement>();
}

public sealed class PackageMetadata
{
    public string? Name { get; set; }

    public string? Version { get; set; }

    public string? Description { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JsonElement> ExtensionData { get; set; } = new Dictionary<string, JsonElement>();
}

public sealed class PackageAsset
{
    public string? AssetId { get; set; }

    public string? Path { get; set; }

    public string? MediaType { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JsonElement> ExtensionData { get; set; } = new Dictionary<string, JsonElement>();
}

public sealed class KnowledgeRef
{
    public string? RefId { get; set; }

    public string? Uri { get; set; }

    public string? Title { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JsonElement> ExtensionData { get; set; } = new Dictionary<string, JsonElement>();
}

public sealed class ProjectNode
{
    public string? NodeId { get; set; }

    public string? ParentNodeId { get; set; }

    public string? Kind { get; set; }

    public string? Name { get; set; }

    public string? ClassName { get; set; }

    public string? ComponentVersion { get; set; }

    public IList<FlowStep> Steps { get; set; } = [];

    [JsonExtensionData]
    public IDictionary<string, JsonElement> ExtensionData { get; set; } = new Dictionary<string, JsonElement>();
}

public static class ProjectNodeKinds
{
    public const string Folder = "folder";

    public const string Flow = "flow";
}

public sealed class ExecutionProfile
{
    public string? EntrypointNodeId { get; set; }

    public IDictionary<string, string> Environment { get; set; } = new Dictionary<string, string>();

    [JsonExtensionData]
    public IDictionary<string, JsonElement> ExtensionData { get; set; } = new Dictionary<string, JsonElement>();
}

public sealed class FlowStep
{
    public string? StepId { get; set; }

    public string? ParentStepId { get; set; }

    public string? Name { get; set; }

    public ActionSpec? Action { get; set; }

    public IList<VariableSpec> Variables { get; set; } = [];

    public TargetSpec? Target { get; set; }

    public IList<FlowStep> Children { get; set; } = [];

    [JsonExtensionData]
    public IDictionary<string, JsonElement> ExtensionData { get; set; } = new Dictionary<string, JsonElement>();
}

public sealed class ActionSpec
{
    public string? ClassName { get; set; }

    public string? ComponentVersion { get; set; }

    public IDictionary<string, JsonElement> Parameters { get; set; } = new Dictionary<string, JsonElement>();

    [JsonExtensionData]
    public IDictionary<string, JsonElement> ExtensionData { get; set; } = new Dictionary<string, JsonElement>();
}

public sealed class VariableSpec
{
    public string? Name { get; set; }

    public string? Type { get; set; }

    public string? Value { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JsonElement> ExtensionData { get; set; } = new Dictionary<string, JsonElement>();
}

public sealed class TargetSpec
{
    public string? Selector { get; set; }

    public string? Description { get; set; }

    public EvidenceRecord? Evidence { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JsonElement> ExtensionData { get; set; } = new Dictionary<string, JsonElement>();
}

public sealed class RunRecord
{
    public string? RunId { get; set; }

    public string? PlanHash { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public IList<EvidenceRecord> Evidence { get; set; } = [];

    [JsonExtensionData]
    public IDictionary<string, JsonElement> ExtensionData { get; set; } = new Dictionary<string, JsonElement>();
}

public sealed class EvidenceRecord
{
    public string? EvidenceId { get; set; }

    public string? Path { get; set; }

    public string? MediaType { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JsonElement> ExtensionData { get; set; } = new Dictionary<string, JsonElement>();
}

public sealed class ValidationIssue
{
    public ValidationIssue(string code, string message, string path, string severity = "Error")
    {
        Code = code;
        Message = message;
        Path = path;
        Severity = severity;
    }

    public string Code { get; }

    public string Message { get; }

    public string Path { get; }

    public string Severity { get; }
}