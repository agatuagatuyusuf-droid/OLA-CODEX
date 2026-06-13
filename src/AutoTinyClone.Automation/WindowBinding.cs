namespace AutoTinyClone.Automation;

public sealed record WindowBinding(TargetToken TargetToken, bool IsBound)
{
    public static WindowBinding Bound(TargetToken targetToken)
    {
        return new WindowBinding(targetToken, IsBound: true);
    }

    public static WindowBinding Unbound(TargetToken targetToken)
    {
        return new WindowBinding(targetToken, IsBound: false);
    }
}