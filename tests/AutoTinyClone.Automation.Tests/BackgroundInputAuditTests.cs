using AutoTinyClone.Automation;

namespace AutoTinyClone.Automation.Tests;

public sealed class BackgroundInputAuditTests
{
    [Fact]
    public async Task Mock_window_click_preserves_cursor_and_foreground_window()
    {
        var token = TargetToken.Window("audit-target", generation: 1, mapperRevision: 1);
        var frame = TargetFrame.Create("frame-audit", token);
        var input = new MockInputDriver();
        var auditor = new BackgroundInputAuditor(new Win32DesktopInteractionProbe());

        BackgroundInputAuditResult audit = await auditor.CaptureAsync(cancellationToken =>
            input.ClickAsync(token, frame, new MappedPoint(32, 48), WindowBinding.Bound(token), cancellationToken));

        Assert.True(audit.Passed);
        Assert.False(audit.CursorMoved);
        Assert.False(audit.ForegroundChanged);
        Assert.Single(input.Clicks);
    }

    [Fact]
    public async Task Audit_flags_cursor_or_foreground_changes()
    {
        var probe = new SequenceProbe(
            new DesktopInteractionSnapshot(10, 10, new IntPtr(100)),
            new DesktopInteractionSnapshot(11, 10, new IntPtr(200)));
        var auditor = new BackgroundInputAuditor(probe);

        BackgroundInputAuditResult audit = await auditor.CaptureAsync(_ => ValueTask.CompletedTask);

        Assert.False(audit.Passed);
        Assert.True(audit.CursorMoved);
        Assert.True(audit.ForegroundChanged);
    }

    private sealed class SequenceProbe : IDesktopInteractionProbe
    {
        private readonly Queue<DesktopInteractionSnapshot> _snapshots;

        public SequenceProbe(params DesktopInteractionSnapshot[] snapshots)
        {
            _snapshots = new Queue<DesktopInteractionSnapshot>(snapshots);
        }

        public DesktopInteractionSnapshot Capture()
        {
            return _snapshots.Count > 0
                ? _snapshots.Dequeue()
                : new DesktopInteractionSnapshot(0, 0, IntPtr.Zero);
        }
    }
}