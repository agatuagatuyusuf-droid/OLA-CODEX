namespace AutoTinyClone.Audit;

public sealed record ExternalResourcePlan(
    string ResourceKind,
    string RiskLevel,
    string TargetToken,
    string? ApprovalId);

public sealed class ExternalResourcePlanBuilder
{
    private string resourceKind = "external";
    private string riskLevel = "R5";
    private string targetToken = string.Empty;
    private string? approvalId;

    public ExternalResourcePlanBuilder WithResourceKind(string value)
    {
        resourceKind = value;
        return this;
    }

    public ExternalResourcePlanBuilder WithRiskLevel(string value)
    {
        riskLevel = value;
        return this;
    }

    public ExternalResourcePlanBuilder WithTargetToken(string value)
    {
        targetToken = value;
        return this;
    }

    public ExternalResourcePlanBuilder WithApproval(string value)
    {
        approvalId = value;
        return this;
    }

    public ExternalResourcePlan Build()
    {
        return new ExternalResourcePlan(resourceKind, riskLevel, targetToken, approvalId);
    }
}