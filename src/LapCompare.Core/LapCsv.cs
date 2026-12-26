using System.Globalization;
using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace LapCompare.Core;

public static class LapCsv
{
    private const long MaximumFileBytes = 64 * 1024 * 1024;
    private const string FrameColumn = "m_frameIdentifier";
    private const string TimeColumn = "m_currentLapTimeInMS";
    private const string DistanceColumn = "m_lapDistance";
    private const string SpeedColumn = "m_speed";

    public static LapTrace ReadFile(string path, CancellationToken cancellationToken = default)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 64 * 1024, FileOptions.SequentialScan);
        if (stream.Length > MaximumFileBytes)
        {
            throw new InvalidDataException("This CSV exceeds 64 MiB. Export one lap per file.");
        }

        return Read(stream, cancellationToken);
    }

    public static LapTrace Read(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var parser = new TextFieldParser(stream, new UTF8Encoding(true, true),
            detectEncoding: false, leaveOpen: true);
        parser.SetDelimiters(",");
        parser.HasFieldsEnclosedInQuotes = true;
        var (header, _) = ReadRow(parser) ?? throw new InvalidDataException("The CSV is empty.");
        var columns = GetColumns(header);
        int frameColumn = RequireColumn(columns, FrameColumn);
        int timeColumn = RequireColumn(columns, TimeColumn);
        int distanceColumn = RequireColumn(columns, DistanceColumn);
        int speedColumn = RequireColumn(columns, SpeedColumn);
        var samples = new List<TelemetrySample>();

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ReadRow(parser) is not { } row)
            {
                break;
            }

            var (fields, line) = row;
            if (fields.Length != header.Length)
            {
                throw new InvalidDataException($"Line {line}: expected {header.Length} CSV fields.");
            }

            if (!double.TryParse(fields[distanceColumn], NumberStyles.Float, CultureInfo.InvariantCulture,
                out double distance) || !double.IsFinite(distance))
            {
                throw BadValue(line, DistanceColumn);
            }

            if (distance < 0)
            {
                continue;
            }

            if (!uint.TryParse(fields[frameColumn], NumberStyles.None, CultureInfo.InvariantCulture, out uint frame))
            {
                throw BadValue(line, FrameColumn);
            }

            if (!uint.TryParse(fields[timeColumn], NumberStyles.None, CultureInfo.InvariantCulture, out uint time))
            {
                throw BadValue(line, TimeColumn);
            }

            if (!ushort.TryParse(fields[speedColumn], NumberStyles.None, CultureInfo.InvariantCulture, out ushort speed))
            {
                throw BadValue(line, SpeedColumn);
            }

            if (samples.Count > 0)
            {
                TelemetrySample previous = samples[^1];
                if (frame <= previous.FrameIdentifier || time < previous.ElapsedMilliseconds
                    || distance < previous.DistanceMetres)
                {
                    throw new InvalidDataException(
                        $"Line {line}: frames must increase and lap time and distance must not go backwards. "
                        + "Export one lap without a reset or flashback.");
                }
            }

            samples.Add(new TelemetrySample(frame, time, distance, speed));
        }

        if (samples.Count < 2 || samples[0].DistanceMetres == samples[^1].DistanceMetres)
        {
            throw new InvalidDataException("The CSV needs at least two distinct non-negative lap distances.");
        }

        return new LapTrace(samples);
    }

    private static Dictionary<string, int> GetColumns(string[] header)
    {
        var columns = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < header.Length; i++)
        {
            if (!columns.TryAdd(header[i], i))
            {
                throw new InvalidDataException($"The CSV has more than one '{header[i]}' column.");
            }
        }

        return columns;
    }

    private static int RequireColumn(Dictionary<string, int> columns, string name) =>
        columns.TryGetValue(name, out int index) ? index
            : throw new InvalidDataException($"The CSV is missing the '{name}' column.");

    private static InvalidDataException BadValue(long line, string column) =>
        new($"Line {line}: invalid value for '{column}'.");

    private static (string[] Fields, long Line)? ReadRow(TextFieldParser parser)
    {
        try
        {
            if (parser.EndOfData)
            {
                return null;
            }

            long line = parser.LineNumber;
            return parser.ReadFields() is { } fields ? (fields, line) : null;
        }
        catch (MalformedLineException exception)
        {
            throw new InvalidDataException($"Line {exception.LineNumber}: malformed CSV.", exception);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("This CSV is not valid UTF-8. Re-export it as UTF-8.", exception);
        }
    }
}
