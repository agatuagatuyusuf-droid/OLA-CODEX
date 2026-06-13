namespace AutoTinyClone.Audit;

public sealed record NoUiSafetyReport(
    bool AllowsRealKeyboardInput,
    bool AllowsRealMouseInput,
    bool AllowsWindowAccess,
    bool AllowsAdb,
    bool AllowsProcessLaunch,
    bool AllowsNetwork,
    bool AllowsBrowser,
    bool AllowsClipboard,
    bool IsApproved,
    IReadOnlyList<string> Findings,
    IReadOnlyList<ExternalResourcePlan> ExternalResourcePlans);

public sealed class NoUiSafetyReportBuilder
{
    private static readonly string[] DefaultDeniedCapabilities =
    [
        "keyboard",
        "mouse",
        "window",
        "ADB",
        "process",
        "network",
        "browser",
        "clipboard"
    ];

    private readonly AuditEventWriter? writer;
    private readonly List<ExternalResourcePlan> externalResourcePlans = [];

    public NoUiSafetyReportBuilder(AuditEventWriter? writer = null)
    {
        this.writer = writer;
    }

    public NoUiSafetyReportBuilder AddExternalResourcePlan(ExternalResourcePlan plan)
    {
        externalResourcePlans.Add(plan);
        return this;
    }

    public NoUiSafetyReport Build()
    {
        var findings = DefaultDeniedCapabilities
            .Select(capability => $"No-UI mode denies real {capability} access by default.")
            .ToList();

        foreach (var plan in externalResourcePlans)
        {
            if (RequiresApproval(plan.RiskLevel) && string.IsNullOrWhiteSpace(plan.ApprovalId))
            {
                findings.Add($"{plan.RiskLevel} {plan.ResourceKind} request is denied because approval is missing.");
                WriteDeniedAuditEvent(plan);
            }
        }

        return new NoUiSafetyReport(
            AllowsRealKeyboardInput: false,
            AllowsRealMouseInput: false,
            AllowsWindowAccess: false,
            AllowsAdb: false,
            AllowsProcessLaunch: false,
            AllowsNetwork: false,
            AllowsBrowser: false,
            AllowsClipboard: false,
            IsApproved: findings.Count == 0,
            Findings: findings,
            ExternalResourcePlans: externalResourcePlans.ToArray());
    }

    private static bool RequiresApproval(string riskLevel)
    {
        return string.Equals(riskLevel, "R3", StringComparison.OrdinalIgnoreCase)
            || string.Equals(riskLevel, "R4", StringComparison.OrdinalIgnoreCase)
            || string.Equals(riskLevel, "R5", StringComparison.OrdinalIgnoreCase);
    }

    private void WriteDeniedAuditEvent(ExternalResourcePlan plan)
    {
        if (writer is null)
        {
            return;
        }

        var targetTokenHash = EvidenceRecordHasher.HashTargetToken(plan.TargetToken);
        var auditEvent = new AuditEvent(
            EventId: Guid.NewGuid().ToString("N"),
            TimestampUtc: DateTimeOffset.UtcNow,
            Category: "noui",
            Action: "external-resource-requested",
            Decision: "denied",
            RiskLevel: plan.RiskLevel,
            TargetTokenHash: targetTokenHash,
            EvidenceRecordHash: EvidenceRecordHasher.HashEvidenceRecord($"{plan.ResourceKind}:{plan.RiskLevel}:{targetTokenHash}"),
            Message: "No-UI safety denied an external resource request.",
            Properties: new Dictionary<string, string>
            {
                ["resourceKind"] = plan.ResourceKind,
                ["targetToken"] = plan.TargetToken
            });

        writer.WriteAsync(auditEvent).GetAwaiter().GetResult();
    }
}