namespace AutoTinyClone.Desktop.ViewModels;

public sealed class VisionCapabilityViewModel
{
    public VisionCapabilityViewModel(
        string name,
        string capability,
        string status,
        string safetyNote)
    {
        Name = name;
        Capability = capability;
        Status = status;
        SafetyNote = safetyNote;
    }

    public string Name { get; }

    public string Capability { get; }

    public string Status { get; }

    public string SafetyNote { get; }
}