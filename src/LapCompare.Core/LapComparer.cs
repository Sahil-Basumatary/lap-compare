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

public static class LapComparer
{
    private const int MaximumGridSize = 100_000;

    public static IReadOnlyList<AlignedSample> Align(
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

        var aligned = new AlignedSample[(int)count];
        int aIndex = 0;
        int bIndex = 0;
        for (int i = 0; i < aligned.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int distance = (int)start + i;
            var (aSpeed, aTime) = Interpolate(a, distance, ref aIndex);
            var (bSpeed, bTime) = Interpolate(b, distance, ref bIndex);
            aligned[i] = new AlignedSample(distance, aSpeed, bSpeed, aTime, bTime);
        }

        return Array.AsReadOnly(aligned);
    }

    private static (double Speed, double Time) Interpolate(
        IReadOnlyList<TelemetrySample> samples, int distance, ref int index)
    {
        while (samples[index + 1].DistanceMetres < distance)
        {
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

        double fraction = (distance - left.DistanceMetres) / (right.DistanceMetres - left.DistanceMetres);
        return (
            left.SpeedKph + (right.SpeedKph - left.SpeedKph) * fraction,
            left.ElapsedMilliseconds + ((double)right.ElapsedMilliseconds - left.ElapsedMilliseconds) * fraction);
    }
}
