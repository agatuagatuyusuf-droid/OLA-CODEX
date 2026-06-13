using System.Text.Json;

using AutoTinyClone.Persistence;

namespace AutoTinyClone.Service.Contracts;

public sealed record HealthResponse(string Status);

public sealed record ComponentDescriptor(
    string Id,
    string Name,
    string Kind,
    string RiskLevel = "Low",
    string Target = "None",
    string Verification = "VerifiedPure");

public sealed record CapabilityDescriptor(string Id, string Description, string RiskId);

public sealed record OlaCatalogResponse(
    IReadOnlyList<OlaModuleDescriptor> Modules,
    IReadOnlyList<OlaFunctionDescriptor> Functions);

public sealed record OlaModuleDescriptor(string Id, string DisplayName, string SourceName);

public sealed record OlaFunctionDescriptor(
    string ModuleId,
    string ModuleName,
    string ApiName,
    string DisplayName,
    string DocumentationUrl,
    string RiskLevel,
    bool RequiresApproval,
    bool RequiresAdmin,
    bool RequiresExpertMode,
    bool SupportsBackgroundInput,
    IReadOnlyList<OlaParameterDescriptor> Parameters,
    IReadOnlyList<string> Aliases);

public sealed record OlaParameterDescriptor(
    string Name,
    string Type,
    bool Required,
    string Description,
    string ControlKind);

public sealed record OlaRuntimeHealthResponse(
    string Provider,
    bool IsReady,
    string Message,
    string? RuntimePath);

public sealed record AutoTinyCapabilityResponse(IReadOnlyList<AutoTinyCapabilityDescriptor> Capabilities);

public sealed record AutoTinyCapabilityDescriptor(
    string Id,
    string DisplayName,
    string Category,
    string Description,
    string RiskLevel,
    string Target,
    bool RequiresExternalRuntime);

public sealed record FlowPreviewRequest(JsonElement Flow, string? Scope);

public sealed record PreviewResponse(
    string PlanId,
    string PlanHash,
    bool HasSideEffects,
    string Scope,
    IReadOnlyList<string> RiskIds);

public sealed record ValidatePlanRequest(string PlanId, string PlanHash);

public sealed record ValidationResponse(string PlanId, string PlanHash, bool IsLocked);

public sealed record RunRequest(string PlanId, string PlanHash);

public sealed record RunResponse(string RunId, string PlanId, string Status);

public sealed record RunEvent(string RunId, string Type, string Message, DateTimeOffset Timestamp);

public sealed record EvidenceResponse(string RunId, IReadOnlyList<string> Items);

public sealed record PackageSaveResponse(string PackageId, string Status);

public sealed record PackageListResponse(IReadOnlyList<PackageSummary> Packages);

public sealed record ApprovalRequest(string PlanId, string PlanHash, IReadOnlyList<string> RiskIds, string? Scope);

public sealed record ApprovalResponse(string ApprovalId, string PlanId, string PlanHash, string Scope, IReadOnlyList<string> RiskIds);

public sealed record ApprovalDenyResponse(string ChallengeId, string Status);

public sealed record AuditRecord(string Type, string Message, DateTimeOffset Timestamp);

public sealed record CompletionAuditResponse(
    string Status,
    int Pending,
    int Failed,
    int WaitingExternal,
    IReadOnlyList<string> Notes);

public sealed record ErrorResponse(string Error, string Message);

public sealed record PlanRecord(
    string PlanId,
    string PlanHash,
    string Scope,
    IReadOnlyList<string> RiskIds,
    string FlowJson,
    bool IsLocked);