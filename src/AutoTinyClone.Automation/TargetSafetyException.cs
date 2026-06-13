namespace AutoTinyClone.Automation;

public sealed class TargetSafetyException : InvalidOperationException
{
    public TargetSafetyException(string message)
        : base(message)
    {
    }
}