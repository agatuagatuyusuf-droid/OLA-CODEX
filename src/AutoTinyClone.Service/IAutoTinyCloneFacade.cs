using AutoTinyClone.Core;
using AutoTinyClone.Service.Contracts;

namespace AutoTinyClone.Service;

public interface IAutoTinyCloneFacade
{
    HealthResponse GetHealth();

    IReadOnlyList<ComponentDescriptor> GetComponents();

    IReadOnlyList<CapabilityDescriptor> GetCapabilities();

    OlaCatalogResponse GetOlaCatalog();

    OlaRuntimeHealthResponse GetOlaRuntimeHealth();

    FacadeResult<OlaFunctionDescriptor> GetOlaFunction(string apiName);

    AutoTinyCapabilityResponse GetAutoTinyCapabilities();

    PreviewResponse Preview(FlowPreviewRequest request);

    FacadeResult<ValidationResponse> Validate(ValidatePlanRequest request);

    FacadeResult<ApprovalResponse> Approve(ApprovalRequest request);

    FacadeResult<ApprovalResponse> ApproveChallenge(string challengeId, ApprovalRequest request);

    FacadeResult<ApprovalDenyResponse> DenyApproval(string challengeId);

    Task<FacadeResult<RunResponse>> RunAsync(RunRequest request, CancellationToken cancellationToken = default);

    FacadeResult<RunResponse> Cancel(string runId);

    IReadOnlyList<RunEvent> GetEvents();

    IReadOnlyList<RunEvent> GetEvents(string runId);

    FacadeResult<EvidenceResponse> GetEvidence(string runId);

    Task<FacadeResult<PackageSaveResponse>> SavePackageAsync(AutoflowPackage package, CancellationToken cancellationToken = default);

    Task<FacadeResult<AutoflowPackage>> LoadPackageAsync(string packageId, CancellationToken cancellationToken = default);

    Task<PackageListResponse> ListPackagesAsync(CancellationToken cancellationToken = default);

    IReadOnlyList<AuditRecord> GetAuditRecords();

    CompletionAuditResponse GetCompletionAudit();
}

public sealed record FacadeResult<T>(FacadeStatus Status, T? Value, string Message)
{
    public static FacadeResult<T> Ok(T value) => new(FacadeStatus.Ok, value, string.Empty);

    public static FacadeResult<T> NotFound(string message) => new(FacadeStatus.NotFound, default, message);

    public static FacadeResult<T> Conflict(string message) => new(FacadeStatus.Conflict, default, message);

    public static FacadeResult<T> Forbidden(string message) => new(FacadeStatus.Forbidden, default, message);

    public static FacadeResult<T> WaitingApproval(T value, string message) => new(FacadeStatus.WaitingApproval, value, message);
}

public enum FacadeStatus
{
    Ok,
    NotFound,
    Conflict,
    Forbidden,
    WaitingApproval
}