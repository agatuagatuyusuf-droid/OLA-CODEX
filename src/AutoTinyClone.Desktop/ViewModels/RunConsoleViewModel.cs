using System.Collections.ObjectModel;

namespace AutoTinyClone.Desktop.ViewModels;

public sealed class RunConsoleViewModel : ObservableObject
{
    private int _executionCount;

    public RunConsoleViewModel()
    {
    }

    public ObservableCollection<ConsoleEntryViewModel> Entries { get; } = [];

    public ObservableCollection<string> Variables { get; } =
    [
        "项目根目录 = %USERPROFILE%\\Documents\\AutoTiny",
        "运行模式 = 服务后端",
        "证据保留天数 = 30"
    ];

    public ObservableCollection<string> Errors { get; } = [];

    public ObservableCollection<string> AuditLines { get; } =
    [
        "工作台已打开",
        "示例项目已加载"
    ];

    public int ExecutionCount
    {
        get => _executionCount;
        private set => SetProperty(ref _executionCount, value);
    }

    public void AppendPreviewRequested()
    {
        Entries.Add(new ConsoleEntryViewModel("审批", "已请求预览；尚未开始执行。"));
        AuditLines.Add("已请求预览；尚未开始执行。");
    }

    public void AppendOperation(string level, string message)
    {
        Entries.Add(new ConsoleEntryViewModel(level, message));
        AuditLines.Add(message);
    }

    public void AppendError(string message)
    {
        Errors.Add(message);
        Entries.Add(new ConsoleEntryViewModel("错误", message));
        AuditLines.Add($"错误：{message}");
    }

    public void AppendRunStarted(string message)
    {
        ExecutionCount++;
        Entries.Add(new ConsoleEntryViewModel("运行", message));
        AuditLines.Add(message);
    }

    public void AppendRunResult(DesktopRunResult result)
    {
        ExecutionCount++;
        string message = result.Status.Equals("failed", StringComparison.OrdinalIgnoreCase)
            ? $"运行 {result.RunId} 于 {result.FinishedAt:u} 失败：{result.ErrorMessage}"
            : $"运行 {result.RunId} 于 {result.FinishedAt:u} 完成。";

        Entries.Add(new ConsoleEntryViewModel("运行", message));
        AuditLines.Add(message);
        AuditLines.Add($"运行 {result.RunId} 的计划哈希：{result.PlanHash}");

        foreach (DesktopRunEvidence evidence in result.Evidence)
        {
            string evidenceLine = $"证据 {evidence.Path} {evidence.Hash} 采集于 {evidence.CapturedAt:u}";
            Entries.Add(new ConsoleEntryViewModel("证据", evidenceLine));
            AuditLines.Add(evidenceLine);
        }

        if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
        {
            Errors.Add(result.ErrorMessage);
        }
    }
}

public sealed class ConsoleEntryViewModel
{
    public ConsoleEntryViewModel(string level, string message)
    {
        Level = level;
        Message = message;
        Timestamp = DateTimeOffset.Now;
    }

    public DateTimeOffset Timestamp { get; }

    public string TimestampText => Timestamp.ToString("yyyy-MM-dd HH:mm:ss zzz", System.Globalization.CultureInfo.InvariantCulture);

    public string Level { get; }

    public string Message { get; }
}