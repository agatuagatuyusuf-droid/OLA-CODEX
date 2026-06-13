using System.Collections.Concurrent;

using AutoTinyClone.Service.Contracts;

namespace AutoTinyClone.Service;

public sealed class ValidationService
{
    private readonly ConcurrentDictionary<string, PlanRecord> _plans = new(StringComparer.Ordinal);

    public void RegisterPreview(PreviewResponse preview, string flowJson)
    {
        var record = new PlanRecord(
            preview.PlanId,
            preview.PlanHash,
            preview.Scope,
            preview.RiskIds,
            flowJson,
            IsLocked: false);

        _plans.TryAdd(preview.PlanId, record);
    }

    public ValidationResult Validate(string planId, string planHash)
    {
        if (!_plans.TryGetValue(planId, out var plan))
        {
            return ValidationResult.NotFound;
        }

        if (!StringComparer.Ordinal.Equals(plan.PlanHash, planHash))
        {
            return ValidationResult.HashMismatch;
        }

        var locked = plan with { IsLocked = true };
        _plans[planId] = locked;
        return ValidationResult.Locked(locked);
    }

    public PlanLookupResult GetLockedPlan(string planId, string planHash)
    {
        if (!_plans.TryGetValue(planId, out var plan))
        {
            return PlanLookupResult.NotFound;
        }

        if (!StringComparer.Ordinal.Equals(plan.PlanHash, planHash))
        {
            return PlanLookupResult.HashMismatch;
        }

        if (!plan.IsLocked)
        {
            return PlanLookupResult.NotValidated;
        }

        return PlanLookupResult.Found(plan);
    }

    public PlanRecord? GetPlan(string planId)
    {
        return _plans.GetValueOrDefault(planId);
    }
}

public sealed record ValidationResult(ValidationStatus Status, PlanRecord? Plan)
{
    public static ValidationResult NotFound { get; } = new(ValidationStatus.NotFound, null);

    public static ValidationResult HashMismatch { get; } = new(ValidationStatus.HashMismatch, null);

    public static ValidationResult Locked(PlanRecord plan) => new(ValidationStatus.Locked, plan);
}

public enum ValidationStatus
{
    NotFound,
    HashMismatch,
    Locked
}

public sealed record PlanLookupResult(PlanLookupStatus Status, PlanRecord? Plan)
{
    public static PlanLookupResult NotFound { get; } = new(PlanLookupStatus.NotFound, null);

    public static PlanLookupResult HashMismatch { get; } = new(PlanLookupStatus.HashMismatch, null);

    public static PlanLookupResult NotValidated { get; } = new(PlanLookupStatus.NotValidated, null);

    public static PlanLookupResult Found(PlanRecord plan) => new(PlanLookupStatus.Found, plan);
}

public enum PlanLookupStatus
{
    NotFound,
    HashMismatch,
    NotValidated,
    Found
}