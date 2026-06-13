namespace AutoTinyClone.Automation;

public sealed class TargetSafetyGuard
{
    private readonly TimeSpan _maxFrameAge;

    public TargetSafetyGuard(TimeSpan? maxFrameAge = null)
    {
        _maxFrameAge = maxFrameAge ?? TimeSpan.FromSeconds(2);
    }

    public void EnsureInputAllowed(TargetToken expectedTarget, TargetFrame frame, WindowBinding? windowBinding = null)
    {
        EnsureSameTarget(expectedTarget, frame.TargetToken, "Input frame target does not match requested target.");
        EnsureFreshFrame(frame);

        if (expectedTarget.TargetType == TargetType.Window)
        {
            EnsureWindowBinding(expectedTarget, windowBinding);
        }
    }

    public void EnsureWindowBinding(TargetToken expectedTarget, WindowBinding? windowBinding)
    {
        if (expectedTarget.TargetType != TargetType.Window)
        {
            return;
        }

        if (windowBinding is null || !windowBinding.IsBound)
        {
            throw new TargetSafetyException("Window target is not bound; refusing to fall back.");
        }

        EnsureSameTarget(expectedTarget, windowBinding.TargetToken, "Window binding target does not match requested target.");
    }

    public void EnsureDeviceSession(TargetToken expectedTarget, DeviceSession session)
    {
        if (expectedTarget.TargetType != TargetType.Mobile)
        {
            throw new TargetSafetyException("Device sessions require a mobile target.");
        }

        if (!session.IsBound)
        {
            throw new TargetSafetyException("Device session is not bound.");
        }

        EnsureSameTarget(expectedTarget, session.TargetToken, "Device session target does not match requested target.");

        if (!StringComparer.Ordinal.Equals(expectedTarget.TargetId, session.Serial))
        {
            throw new TargetSafetyException("Device session serial does not match requested target.");
        }
    }

    public ValueTask EnsureDeviceSessionAsync(TargetToken expectedTarget, DeviceSession session)
    {
        EnsureDeviceSession(expectedTarget, session);
        return ValueTask.CompletedTask;
    }

    private void EnsureFreshFrame(TargetFrame frame)
    {
        var age = DateTimeOffset.UtcNow - frame.CapturedAt;
        if (age > _maxFrameAge)
        {
            throw new TargetSafetyException("Frame is stale.");
        }
    }

    private static void EnsureSameTarget(TargetToken expected, TargetToken actual, string message)
    {
        if (!StringComparer.Ordinal.Equals(expected.TargetId, actual.TargetId)
            || expected.TargetType != actual.TargetType
            || expected.Generation != actual.Generation
            || expected.MapperRevision != actual.MapperRevision)
        {
            throw new TargetSafetyException(message);
        }
    }
}