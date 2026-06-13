using AutoTinyClone.Automation;

namespace AutoTinyClone.Vision;

public interface ICoordinateMapper
{
    int MapperRevision { get; }

    MappedPoint Map(VisionResult result, TargetToken expectedTarget, TargetFrame frame);
}