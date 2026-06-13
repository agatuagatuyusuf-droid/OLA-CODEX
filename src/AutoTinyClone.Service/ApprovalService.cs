using System.Collections.Concurrent;

using AutoTinyClone.Service.Contracts;

namespace AutoTinyClone.Service;

public sealed class ApprovalService
{
    private readonly ConcurrentDictionary<string, ApprovalResponse> _approvalsByPlan = new(StringComparer.Ordinal);

    public ApprovalDecision Approve(PlanRecord plan, ApprovalRequest request)
    {
        var scope = string.IsNullOrWhiteSpace(request.Scope) ? plan.Scope : request.Scope.Trim();
        if (!StringComparer.Ordinal.Equals(plan.PlanHash, request.PlanHash) ||
            !StringComparer.Ordinal.Equals(plan.Scope, scope) ||
            !RiskIdsMatch(plan.RiskIds, request.RiskIds))
        {
            return ApprovalDecision.ScopeMismatch;
        }

        var approval = new ApprovalResponse(
            $"approval_{Guid.NewGuid():N}",
            plan.PlanId,
            plan.PlanHash,
            plan.Scope,
            plan.RiskIds);

        _approvalsByPlan[plan.PlanId] = approval;
        return ApprovalDecision.Approved(approval);
    }

    public bool HasApproval(PlanRecord plan)
    {
        return _approvalsByPlan.TryGetValue(plan.PlanId, out var approval) &&
            StringComparer.Ordinal.Equals(approval.PlanHash, plan.PlanHash) &&
            StringComparer.Ordinal.Equals(approval.Scope, plan.Scope) &&
            RiskIdsMatch(approval.RiskIds, plan.RiskIds);
    }

    private static bool RiskIdsMatch(IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        return left.OrderBy(value => value, StringComparer.Ordinal)
            .SequenceEqual(right.OrderBy(value => value, StringComparer.Ordinal), StringComparer.Ordinal);
    }
}

public sealed record ApprovalDecision(ApprovalStatus Status, ApprovalResponse? Approval)
{
    public static ApprovalDecision ScopeMismatch { get; } = new(ApprovalStatus.ScopeMismatch, null);

    public static ApprovalDecision Approved(ApprovalResponse approval) => new(ApprovalStatus.Approved, approval);
}

public enum ApprovalStatus
{
    ScopeMismatch,
    Approved
}