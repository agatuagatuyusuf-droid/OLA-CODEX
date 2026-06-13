namespace AutoTinyClone.Automation;

public sealed class DenyByDefaultInputDriver : IInputDriver
{
    public ValueTask ClickAsync(
        TargetToken targetToken,
        TargetFrame frame,
        MappedPoint point,
        WindowBinding? windowBinding = null,
        CancellationToken cancellationToken = default)
    {
        throw new TargetSafetyException("Real input is denied by default.");
    }
}