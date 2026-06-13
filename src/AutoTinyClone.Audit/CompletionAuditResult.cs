namespace AutoTinyClone.Audit;

public sealed record CompletionAuditResult(
    bool CanComplete,
    IReadOnlyList<string> Findings);