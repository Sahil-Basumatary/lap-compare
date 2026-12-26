namespace LapCompare.Core;

public readonly record struct TelemetrySample(
    uint FrameIdentifier,
    uint ElapsedMilliseconds,
    double DistanceMetres,
    ushort SpeedKph);

public sealed class LapTrace
{
    public IReadOnlyList<TelemetrySample> Samples { get; }

    internal LapTrace(List<TelemetrySample> samples)
    {
        Samples = samples.AsReadOnly();
    }
}
