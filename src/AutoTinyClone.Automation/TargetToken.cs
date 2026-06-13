namespace AutoTinyClone.Automation;

public sealed record TargetToken
{
    public TargetToken(
        string targetId,
        TargetType targetType,
        long generation,
        int mapperRevision,
        string? bindingObjectId = null,
        string? captureProfileId = null,
        DateTimeOffset? createdAt = null)
    {
        if (string.IsNullOrWhiteSpace(targetId))
        {
            throw new ArgumentException("Target id is required.", nameof(targetId));
        }

        if (generation < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(generation), "Generation cannot be negative.");
        }

        if (mapperRevision < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(mapperRevision), "Mapper revision cannot be negative.");
        }

        TargetId = targetId;
        TargetType = targetType;
        Generation = generation;
        MapperRevision = mapperRevision;
        BindingObjectId = string.IsNullOrWhiteSpace(bindingObjectId) ? null : bindingObjectId;
        CaptureProfileId = string.IsNullOrWhiteSpace(captureProfileId) ? "default" : captureProfileId;
        CreatedAt = createdAt ?? DateTimeOffset.UtcNow;
    }

    public string TargetId { get; }

    public TargetType TargetType { get; }

    public long Generation { get; }

    public int MapperRevision { get; }

    public string? BindingObjectId { get; }

    public string CaptureProfileId { get; }

    public DateTimeOffset CreatedAt { get; }

    public static TargetToken Desktop(int mapperRevision = 0, long generation = 0)
    {
        return new TargetToken("desktop", TargetType.Desktop, generation, mapperRevision);
    }

    public static TargetToken Window(
        string targetId,
        long generation = 0,
        int mapperRevision = 0,
        string? bindingObjectId = null,
        string? captureProfileId = null)
    {
        return new TargetToken(
            targetId,
            TargetType.Window,
            generation,
            mapperRevision,
            bindingObjectId ?? $"binding:{targetId}",
            captureProfileId);
    }

    public static TargetToken Mobile(string serial, long generation = 0, int mapperRevision = 0)
    {
        return new TargetToken(serial, TargetType.Mobile, generation, mapperRevision);
    }

    public static TargetToken Browser(string profileId, long generation = 0, int mapperRevision = 0)
    {
        return new TargetToken(profileId, TargetType.Browser, generation, mapperRevision);
    }
}