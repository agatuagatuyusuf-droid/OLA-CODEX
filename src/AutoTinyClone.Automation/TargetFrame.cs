namespace AutoTinyClone.Automation;

public sealed record TargetFrame(string FrameId, TargetToken TargetToken, DateTimeOffset CapturedAt)
{
    public static TargetFrame Create(string frameId, TargetToken targetToken, DateTimeOffset? capturedAt = null)
    {
        if (string.IsNullOrWhiteSpace(frameId))
        {
            throw new ArgumentException("Frame id is required.", nameof(frameId));
        }

        return new TargetFrame(frameId, targetToken, capturedAt ?? DateTimeOffset.UtcNow);
    }
}