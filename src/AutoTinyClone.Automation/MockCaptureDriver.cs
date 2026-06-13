namespace AutoTinyClone.Automation;

public sealed class MockCaptureDriver : ICaptureDriver
{
    private long _nextFrame;
    private readonly List<TargetFrame> _frames = new();

    public IReadOnlyList<TargetFrame> Frames => _frames;

    public ValueTask<TargetFrame> CaptureAsync(TargetToken targetToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var frameId = $"mock-frame-{Interlocked.Increment(ref _nextFrame)}";
        var frame = TargetFrame.Create(frameId, targetToken);
        _frames.Add(frame);

        return ValueTask.FromResult(frame);
    }
}