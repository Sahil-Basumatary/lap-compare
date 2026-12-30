namespace LapCompare.Core;

public readonly record struct AlignedSample(
    int DistanceMetres,
    double BaselineSpeedKph,
    double ComparisonSpeedKph,
    double BaselineTimeMilliseconds,
    double ComparisonTimeMilliseconds)
{
    public double DeltaMilliseconds => ComparisonTimeMilliseconds - BaselineTimeMilliseconds;
}

public sealed class LapComparison
{
    internal LapComparison(int startDistanceMetres, int endDistanceMetres, IReadOnlyList<AlignedSample> samples)
    {
        StartDistanceMetres = startDistanceMetres;
        EndDistanceMetres = endDistanceMetres;
        Samples = samples;
    }

    public int StartDistanceMetres { get; }
    public int EndDistanceMetres { get; }
    public IReadOnlyList<AlignedSample> Samples { get; }
    public int SkippedSampleCount => EndDistanceMetres - StartDistanceMetres + 1 - Samples.Count;
}

public static class LapComparer
{
    public const int MaximumInterpolationSpanMetres = 25;
    private const int MaximumGridSize = 100_000;

    public static IReadOnlyList<AlignedSample> Align(
        LapTrace baseline, LapTrace comparison, CancellationToken cancellationToken = default) =>
        Compare(baseline, comparison, cancellationToken).Samples;

    public static LapComparison Compare(
        LapTrace baseline, LapTrace comparison, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(comparison);
        var a = baseline.Samples;
        var b = comparison.Samples;
        double start = Math.Ceiling(Math.Max(a[0].DistanceMetres, b[0].DistanceMetres));
        double end = Math.Floor(Math.Min(a[^1].DistanceMetres, b[^1].DistanceMetres));
        if (start > end)
        {
            throw new InvalidDataException("The laps do not overlap at any whole-metre distances.");
        }

        double count = end - start + 1;
        if (count > MaximumGridSize || end > int.MaxValue)
        {
            throw new InvalidDataException("The shared distance range is too large for a single lap.");
        }

        var aligned = new List<AlignedSample>((int)count);
        int aIndex = 0;
        int bIndex = 0;
        for (int i = 0; i < (int)count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int distance = (int)start + i;
            var baselineSample = SampleAt(a, distance, ref aIndex, cancellationToken);
            var comparisonSample = SampleAt(b, distance, ref bIndex, cancellationToken);
            if (baselineSample is { } knownBaseline && comparisonSample is { } knownComparison)
            {
                aligned.Add(new AlignedSample(distance, knownBaseline.Speed, knownComparison.Speed,
                    knownBaseline.Time, knownComparison.Time));
            }
        }

        return new LapComparison((int)start, (int)end, aligned.AsReadOnly());
    }

    private static (double Speed, double Time)? SampleAt(
        IReadOnlyList<TelemetrySample> samples, int distance, ref int index, CancellationToken cancellationToken)
    {
        while (samples[index + 1].DistanceMetres < distance)
        {
            cancellationToken.ThrowIfCancellationRequested();
            index++;
        }

        TelemetrySample left = samples[index];
        TelemetrySample right = samples[index + 1];
        if (distance == left.DistanceMetres)
        {
            return (left.SpeedKph, left.ElapsedMilliseconds);
        }

        if (distance == right.DistanceMetres)
        {
            return (right.SpeedKph, right.ElapsedMilliseconds);
        }

        double span = right.DistanceMetres - left.DistanceMetres;
        if (span > MaximumInterpolationSpanMetres)
        {
            return null;
        }

        double fraction = (distance - left.DistanceMetres) / span;
        return (
            left.SpeedKph + (right.SpeedKph - left.SpeedKph) * fraction,
            left.ElapsedMilliseconds + ((double)right.ElapsedMilliseconds - left.ElapsedMilliseconds) * fraction);
    }
}
