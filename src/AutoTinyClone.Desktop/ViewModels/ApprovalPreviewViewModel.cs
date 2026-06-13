namespace AutoTinyClone.Desktop.ViewModels;

public sealed class ApprovalPreviewViewModel : ObservableObject
{
    private ApprovalPreviewRequestViewModel? _currentRequest;
    private string _state = "未请求";

    public ApprovalPreviewRequestViewModel? CurrentRequest
    {
        get => _currentRequest;
        private set => SetProperty(ref _currentRequest, value);
    }

    public string State
    {
        get => _state;
        private set => SetProperty(ref _state, value);
    }

    public void RequestPreview(
        string planSummary,
        string planId,
        string planHash,
        string riskLevel,
        IReadOnlyList<DesktopRiskItem> riskItems,
        IReadOnlyList<string> pendingActions,
        string? scope)
    {
        CurrentRequest = new ApprovalPreviewRequestViewModel(
            "执行前必须先校验计划，并确认高风险动作的影响范围。",
            planSummary,
            DateTimeOffset.Now,
            planId,
            planHash,
            riskLevel,
            riskItems,
            pendingActions,
            scope);
        State = "等待审批";
    }

    public void MarkApproved(
        string planSummary,
        string planId,
        string planHash,
        string riskLevel,
        IReadOnlyList<DesktopRiskItem> riskItems,
        string? scope)
    {
        CurrentRequest = new ApprovalPreviewRequestViewModel(
            "计划已审批，可以交给服务后端运行。",
            planSummary,
            DateTimeOffset.Now,
            planId,
            planHash,
            riskLevel,
            riskItems,
            [],
            scope);
        State = "已审批";
    }

    public void Clear()
    {
        CurrentRequest = null;
        State = "未请求";
    }
}

public sealed class ApprovalPreviewRequestViewModel
{
    public ApprovalPreviewRequestViewModel(
        string reason,
        string planSummary,
        DateTimeOffset requestedAt,
        string planId,
        string planHash,
        string riskLevel,
        IReadOnlyList<DesktopRiskItem> riskItems,
        IReadOnlyList<string> pendingActions,
        string? scope)
    {
        Reason = reason;
        PlanSummary = planSummary;
        RequestedAt = requestedAt;
        PlanId = planId;
        PlanHash = planHash;
        RiskLevel = riskLevel;
        RiskItems = riskItems;
        PendingActions = pendingActions;
        Scope = scope ?? string.Empty;
    }

    public string Reason { get; }

    public string PlanSummary { get; }

    public DateTimeOffset RequestedAt { get; }

    public string PlanId { get; }

    public string PlanHash { get; }

    public string RiskLevel { get; }

    public string RiskLevelDisplay => RiskLevel switch
    {
        "High" => "高",
        "Medium" => "中",
        "Low" => "低",
        "Critical" => "严重",
        _ => RiskLevel
    };

    public IReadOnlyList<DesktopRiskItem> RiskItems { get; }

    public IReadOnlyList<string> PendingActions { get; }

    public string Scope { get; }
}