namespace AutoTinyClone.Audit;

public sealed record CompletionAudit(
    string Status,
    IReadOnlyList<string> EvidenceRecordHashes,
    bool HasHighRiskNoUiTests)
{
    public static CompletionAuditResult Evaluate(CompletionAudit audit)
    {
        ArgumentNullException.ThrowIfNull(audit);

        var findings = new List<string>();

        if (!string.Equals(audit.Status, "completed", StringComparison.OrdinalIgnoreCase))
        {
            findings.Add($"Completion status is {audit.Status}.");
        }

        if (audit.EvidenceRecordHashes.Count == 0)
        {
            findings.Add("Completion evidence is missing.");
        }

        if (!audit.HasHighRiskNoUiTests)
        {
            findings.Add("Required high-risk No-UI safety tests are missing.");
        }

        return new CompletionAuditResult(findings.Count == 0, findings);
    }
}