using AutoTinyClone.Automation;

namespace AutoTinyClone.Vision;

public sealed record VisionResult
{
    public VisionResult(string frameId, TargetToken targetToken, MappedPoint point, double confidence)
    {
        if (string.IsNullOrWhiteSpace(frameId))
        {
            throw new ArgumentException("Frame id is required.", nameof(frameId));
        }

        if (confidence is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(confidence), "Confidence must be between 0 and 1.");
        }

        FrameId = frameId;
        TargetToken = targetToken;
        Point = point;
        Confidence = confidence;
    }

    public string FrameId { get; }

    public TargetToken TargetToken { get; }

    public MappedPoint Point { get; }

    public double Confidence { get; }
}