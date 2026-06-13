namespace AutoTinyClone.Automation;

public sealed class DenyByDefaultDeviceDriver : IDeviceDriver
{
    public ValueTask<DeviceSession> OpenSessionAsync(TargetToken targetToken, CancellationToken cancellationToken = default)
    {
        throw new TargetSafetyException("Device access is denied by default.");
    }
}