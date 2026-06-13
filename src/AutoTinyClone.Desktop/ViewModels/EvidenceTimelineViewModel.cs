using System.Collections.ObjectModel;

namespace AutoTinyClone.Desktop.ViewModels;

public sealed class EvidenceTimelineViewModel : ObservableObject
{
    public EvidenceTimelineViewModel()
    {
        Events.Add(new EvidenceEventViewModel("工作区", "证据时间线已就绪", "待处理"));
        Events.Add(new EvidenceEventViewModel("计划", "执行前需要完成预览和审批", "打开"));
    }

    public ObservableCollection<EvidenceEventViewModel> Events { get; } = [];

    public void Add(string source, string title, string state)
    {
        Events.Add(new EvidenceEventViewModel(source, title, state));
    }
}

public sealed class EvidenceEventViewModel
{
    public EvidenceEventViewModel(string source, string title, string state)
    {
        Source = source;
        Title = title;
        State = state;
        Timestamp = DateTimeOffset.Now;
    }

    public DateTimeOffset Timestamp { get; }

    public string Source { get; }

    public string Title { get; }

    public string State { get; }
}