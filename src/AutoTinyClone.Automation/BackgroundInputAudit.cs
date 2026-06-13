using System.Runtime.InteropServices;

namespace AutoTinyClone.Automation;

public sealed record DesktopInteractionSnapshot(int CursorX, int CursorY, IntPtr ForegroundWindow);

public sealed record BackgroundInputAuditResult(
    DesktopInteractionSnapshot Before,
    DesktopInteractionSnapshot After,
    bool CursorMoved,
    bool ForegroundChanged)
{
    public bool Passed => !CursorMoved && !ForegroundChanged;
}

public interface IDesktopInteractionProbe
{
    DesktopInteractionSnapshot Capture();
}

public sealed class BackgroundInputAuditor
{
    private readonly IDesktopInteractionProbe _probe;

    public BackgroundInputAuditor(IDesktopInteractionProbe probe)
    {
        _probe = probe;
    }

    public async ValueTask<BackgroundInputAuditResult> CaptureAsync(
        Func<CancellationToken, ValueTask> action,
        CancellationToken cancellationToken = default)
    {
        DesktopInteractionSnapshot before = _probe.Capture();
        await action(cancellationToken);
        DesktopInteractionSnapshot after = _probe.Capture();

        return new BackgroundInputAuditResult(
            before,
            after,
            CursorMoved: before.CursorX != after.CursorX || before.CursorY != after.CursorY,
            ForegroundChanged: before.ForegroundWindow != after.ForegroundWindow);
    }
}

public sealed class Win32DesktopInteractionProbe : IDesktopInteractionProbe
{
    public DesktopInteractionSnapshot Capture()
    {
        if (!OperatingSystem.IsWindows())
        {
            return new DesktopInteractionSnapshot(0, 0, IntPtr.Zero);
        }

        _ = GetCursorPos(out POINT point);
        return new DesktopInteractionSnapshot(point.X, point.Y, GetForegroundWindow());
    }

    public bool RestoreForegroundWindow(IntPtr window)
    {
        if (!OperatingSystem.IsWindows() || window == IntPtr.Zero || !IsWindow(window))
        {
            return false;
        }

        IntPtr current = GetForegroundWindow();
        uint currentThread = GetWindowThreadProcessId(current, IntPtr.Zero);
        uint targetThread = GetWindowThreadProcessId(window, IntPtr.Zero);
        uint callerThread = GetCurrentThreadId();

        bool attachedCurrent = currentThread != 0 && currentThread != callerThread
            && AttachThreadInput(callerThread, currentThread, true);
        bool attachedTarget = targetThread != 0 && targetThread != callerThread
            && targetThread != currentThread
            && AttachThreadInput(callerThread, targetThread, true);
        try
        {
            _ = ShowWindow(window, SwRestore);
            if (SetForegroundWindow(window) || GetForegroundWindow() == window)
            {
                return true;
            }

            _ = BringWindowToTop(window);
            if (SetForegroundWindow(window) || GetForegroundWindow() == window)
            {
                return true;
            }

            SwitchToThisWindow(window, fAltTab: true);
            return GetForegroundWindow() == window;
        }
        finally
        {
            if (attachedTarget)
            {
                AttachThreadInput(callerThread, targetThread, false);
            }

            if (attachedCurrent)
            {
                AttachThreadInput(callerThread, currentThread, false);
            }
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int commandShow);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr window);

    [DllImport("user32.dll")]
    private static extern void SwitchToThisWindow(IntPtr window, bool fAltTab);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr processId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);

    private const int SwRestore = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;

        public int Y;
    }
}