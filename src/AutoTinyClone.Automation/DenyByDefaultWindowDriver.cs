namespace AutoTinyClone.Automation;

public sealed class DenyByDefaultWindowDriver : IWindowBindDriver
{
    public ValueTask<WindowBinding> BindAsync(TargetToken targetToken, CancellationToken cancellationToken = default)
    {
        throw new TargetSafetyException("Window binding is denied by default.");
    }
}