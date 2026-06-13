namespace AutoTinyClone.Automation;

public sealed record DeviceSession(TargetToken TargetToken, string Serial, bool IsBound)
{
    public static DeviceSession Bound(TargetToken targetToken)
    {
        if (targetToken.TargetType != TargetType.Mobile)
        {
            throw new ArgumentException("Device sessions require a mobile target token.", nameof(targetToken));
        }

        return new DeviceSession(targetToken, targetToken.TargetId, IsBound: true);
    }
}