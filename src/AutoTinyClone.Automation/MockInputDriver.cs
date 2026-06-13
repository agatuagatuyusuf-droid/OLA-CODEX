namespace AutoTinyClone.Automation;

public sealed class MockInputDriver : IInputDriver
{
    private readonly TargetSafetyGuard _guard;
    private readonly List<InputClick> _clicks = new();

    public MockInputDriver(TargetSafetyGuard? guard = null)
    {
        _guard = guard ?? new TargetSafetyGuard();
    }

    public IReadOnlyList<InputClick> Clicks => _clicks;

    public ValueTask ClickAsync(
        TargetToken targetToken,
        TargetFrame frame,
        MappedPoint point,
        WindowBinding? windowBinding = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _guard.EnsureInputAllowed(targetToken, frame, windowBinding);
        _clicks.Add(new InputClick(targetToken, frame, point));
        return ValueTask.CompletedTask;
    }
}