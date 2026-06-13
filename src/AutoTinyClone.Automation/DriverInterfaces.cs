namespace AutoTinyClone.Automation;

public interface ICaptureDriver
{
    ValueTask<TargetFrame> CaptureAsync(TargetToken targetToken, CancellationToken cancellationToken = default);
}

public interface IInputDriver
{
    ValueTask ClickAsync(
        TargetToken targetToken,
        TargetFrame frame,
        MappedPoint point,
        WindowBinding? windowBinding = null,
        CancellationToken cancellationToken = default);
}

public interface IWindowBindDriver
{
    ValueTask<WindowBinding> BindAsync(TargetToken targetToken, CancellationToken cancellationToken = default);
}

public interface IDeviceDriver
{
    ValueTask<DeviceSession> OpenSessionAsync(TargetToken targetToken, CancellationToken cancellationToken = default);
}