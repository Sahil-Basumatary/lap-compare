using System.Globalization;
using System.Text;
using LapCompare.Core;
using Xunit;

namespace LapCompare.Tests;

public sealed class LapComparisonTests
{
    private const string Header = "m_frameIdentifier,m_currentLapTimeInMS,m_lapDistance,m_speed";

    [Fact]
    public void SpaSamplesAlignWithoutExtrapolatingEitherTrace()
    {
        var comparison = LapComparer.Compare(ReadSample("spa-baseline.csv"), ReadSample("spa-low-wing.csv"));
        var result = comparison.Samples;

        Assert.Equal(0, comparison.SkippedSampleCount);
        Assert.Equal(new[] { 1919, 1920, 1921, 1922, 1923 }, result.Select(s => s.DistanceMetres).ToArray());
        Assert.All(result, point => Assert.Equal(314, point.BaselineSpeedKph));
        Assert.Equal(321, result[0].ComparisonSpeedKph);
        Assert.Equal(321.378, result[1].ComparisonSpeedKph, precision: 3);
        Assert.Equal(322, result[2].ComparisonSpeedKph);
        Assert.Equal(-161.70, result[2].DeltaMilliseconds, precision: 2);
        Assert.Equal(-162.20, result[^1].DeltaMilliseconds, precision: 2);
    }

    [Theory]
    [InlineData("gap-baseline.csv", "gap-comparison.csv", -20)]
    [InlineData("gap-comparison.csv", "gap-baseline.csv", 20)]
    public void DemoComparisonLeavesTheWideGapBlank(string baseline, string comparison, double finalDelta)
    {
        var result = LapComparer.Compare(ReadSample(baseline), ReadSample(comparison));

        Assert.Equal(0, result.StartDistanceMetres);
        Assert.Equal(120, result.EndDistanceMetres);
        Assert.Equal(59, result.SkippedSampleCount);
        Assert.Equal(Enumerable.Range(0, 31).Concat(Enumerable.Range(90, 31)),
            result.Samples.Select(s => s.DistanceMetres));
        Assert.Equal(finalDelta, result.Samples[^1].DeltaMilliseconds);
    }

    [Theory]
    [InlineData(25, 26)]
    [InlineData(26, 2)]
    public void InterpolatesUpToTheSpanLimitButKeepsExactEndpoints(int lastDistance, int expectedCount)
    {
        var trace = Parse(FormattableString.Invariant($"1,0,0,180\n2,520,{lastDistance},190"));
        var samples = LapComparer.Align(trace, trace);

        Assert.Equal(expectedCount, samples.Count);
        Assert.Equal(0, samples[0].DistanceMetres);
        Assert.Equal(lastDistance, samples[^1].DistanceMetres);
    }

    [Fact]
    public void KeepsTheOverlapRangeWhenOnlyItsLastPointIsComparable()
    {
        var trace = Parse("1,0,0.1,180\n2,1000,50,180");
        var result = LapComparer.Compare(trace, trace);

        Assert.Equal(1, result.StartDistanceMetres);
        Assert.Equal(50, result.EndDistanceMetres);
        Assert.Equal(49, result.SkippedSampleCount);
        Assert.Equal(50, Assert.Single(result.Samples).DistanceMetres);
    }

    [Fact]
    public void ReportsAnEmptyComparisonWhenTheWholeSharedRangeFallsInAGap()
    {
        var baseline = Parse("1,0,0.1,180\n2,1000,50.1,180");
        var comparison = Parse("1,200,10.1,180\n2,800,40.1,180");
        var result = LapComparer.Compare(baseline, comparison);

        Assert.Equal(11, result.StartDistanceMetres);
        Assert.Equal(40, result.EndDistanceMetres);
        Assert.Equal(30, result.SkippedSampleCount);
        Assert.Empty(result.Samples);
    }

    [Fact]
    public void DropsNegativeOutLapDistanceWithoutShiftingElapsedTime()
    {
        var trace = Parse("9,300,-0.2,100\n10,316,0.2,101\n11,333,2.2,104");
        var result = LapComparer.Align(trace, trace);

        Assert.Equal(new[] { 1, 2 }, result.Select(s => s.DistanceMetres).ToArray());
        Assert.Equal(322.8, result[0].BaselineTimeMilliseconds, precision: 5);
        Assert.All(result, point => Assert.Equal(0, point.DeltaMilliseconds));
    }

    [Fact]
    public void KeepsStationaryTimeAfterTheFirstArrivalAtADuplicateDistance()
    {
        var trace = Parse("1,0,9,10\n2,10,10,9\n3,110,10,0\n4,130,12,10");
        var result = LapComparer.Align(trace, trace);

        Assert.Equal(10, result[1].BaselineTimeMilliseconds);
        Assert.Equal(120, result[2].BaselineTimeMilliseconds);
        Assert.Equal(5, result[2].BaselineSpeedKph);
    }

    [Fact]
    public void AcceptsReorderedQuotedHeadersAndUsesInvariantDecimals()
    {
        var priorCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var trace = ReadCsv("""
                "m_speed","m_lapDistance","m_frameIdentifier","m_currentLapTimeInMS","extra"
                "314","0.25","200","42","a,quoted,field"
                "320","1.75","201","59",""
                """);

            var point = Assert.Single(LapComparer.Align(trace, trace));
            Assert.Equal(317, point.BaselineSpeedKph);
            Assert.Equal(50.5, point.BaselineTimeMilliseconds);
        }
        finally
        {
            CultureInfo.CurrentCulture = priorCulture;
        }
    }

    [Fact]
    public void SwappingTheFilesReversesTheDelta()
    {
        var baseline = Parse("12,10,0,100\n13,30,2,120");
        var comparison = Parse("27,15,0,100\n28,25,2,110");

        Assert.Equal(-5, LapComparer.Align(baseline, comparison)[2].DeltaMilliseconds);
        Assert.Equal(5, LapComparer.Align(comparison, baseline)[2].DeltaMilliseconds);
    }

    [Fact]
    public void ReadsAFileWithUtf8BomAndTrailingBlankLines()
    {
        var trace = ReadCsv($"\uFEFF{Header}\n1,0,0,314\n2,10,1,315\n\n");

        Assert.Equal(2, trace.Samples.Count);
    }

    [Fact]
    public void ReportsInvalidUtf8AfterAValidHeaderAndRows()
    {
        byte[] prefix = Encoding.UTF8.GetBytes($"{Header},extra\n1,0,0,314,{new string('a', 8192)}\n2,10,1,315,");
        using var stream = new MemoryStream([.. prefix, 0xFF, (byte)'\n']);

        Assert.Contains("not valid UTF-8", Assert.Throws<InvalidDataException>(() => LapCsv.Read(stream)).Message);
    }

    [Theory]
    [InlineData("m_frameIdentifier,m_currentLapTimeInMS,m_lapDistance", "missing the 'm_speed' column")]
    [InlineData("m_frameIdentifier,m_currentLapTimeInMS,m_lapDistance,m_speed,m_speed", "more than one 'm_speed'")]
    public void IdentifiesMissingOrAmbiguousHeaders(string header, string error)
    {
        Assert.Contains(error, Assert.Throws<InvalidDataException>(() => ReadCsv(header)).Message);
    }

    [Theory]
    [InlineData("1,10,0,314\n2,20,NaN,315", "m_lapDistance")]
    [InlineData("1,10,0,314\n2,20,Infinity,315", "m_lapDistance")]
    [InlineData("1,10,0,314\n2,-1,1,315", "m_currentLapTimeInMS")]
    [InlineData("1,10,0,314\n2,20,1,-1", "m_speed")]
    [InlineData("1,10,0,314\n?,20,1,315", "m_frameIdentifier")]
    [InlineData("1,10,0,314\n2,20,1", "expected 4 CSV fields")]
    [InlineData("1,10,0,314\n2,20,1,\"315", "malformed CSV")]
    [InlineData("1,10,1,314\n2,20,0,315", "must not go backwards")]
    [InlineData("1,10,0,314\n2,9,1,315", "must not go backwards")]
    [InlineData("1,10,0,314\n1,20,1,315", "frames must increase")]
    public void BadRowsFailWithLocationAndReason(string rows, string error)
    {
        var exception = Assert.Throws<InvalidDataException>(() => Parse(rows));

        Assert.Contains("Line 3:", exception.Message);
        Assert.Contains(error, exception.Message);
    }

    [Theory]
    [InlineData("1,0,-0.2,100\n2,10,-0.1,100")]
    [InlineData("1,0,1.5,0\n2,1000,1.5,0")]
    public void RequiresAtLeastTwoUsableDistances(string rows)
    {
        Assert.Contains("two distinct non-negative lap distances",
            Assert.Throws<InvalidDataException>(() => Parse(rows)).Message);
    }

    [Theory]
    [InlineData("5,0,1.5,100\n6,10,3.0,110")]
    [InlineData("5,0,0.1,100\n6,10,0.4,110")]
    public void RejectsOverlapsWithoutAWholeMetre(string rows)
    {
        var baseline = Parse("1,0,0.1,100\n2,10,0.5,110");
        var comparison = Parse(rows);

        Assert.Contains("do not overlap at any whole-metre distances",
            Assert.Throws<InvalidDataException>(() => LapComparer.Align(baseline, comparison)).Message);
    }

    [Fact]
    public void RejectsAnImplausiblyLargeGridBeforeAllocating()
    {
        var trace = Parse("1,0,0,100\n2,10,100001,110");

        Assert.Contains("too large", Assert.Throws<InvalidDataException>(() => LapComparer.Align(trace, trace)).Message);
    }

    [Fact]
    public void SupportsCancellingAComparison()
    {
        var trace = Parse("1,0,0,100\n2,10,2,110");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => LapComparer.Align(trace, trace, cancellation.Token));
    }

    private static LapTrace ReadSample(string name) =>
        LapCsv.ReadFile(Path.Combine(AppContext.BaseDirectory, "samples", name));

    private static LapTrace Parse(string rows) => ReadCsv($"{Header}\n{rows}");

    private static LapTrace ReadCsv(string csv)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        return LapCsv.Read(stream);
    }
}
