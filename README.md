# Lap Compare

A Windows desktop tool for comparing two F1 25 telemetry exports. It shows where the speed traces diverge and how much time the comparison lap gains or loses at the same point on track.

## Run on Windows 11

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), then run from the project directory:

```powershell
dotnet run --project src/LapCompare.Desktop
```

Choose `samples/spa-baseline.csv` as the baseline and `samples/spa-low-wing.csv` as the comparison, then select **Compare laps**. The two five-row Kemmel Straight excerpts share five whole-metre samples from 1,919 to 1,923 m. At the final shared metre the baseline is 314 km/h, the comparison is 322 km/h, and the comparison is 162.2 ms ahead. That delta is elapsed time at that distance, not a full-lap gain.

To see how gaps are handled, compare `samples/gap-baseline.csv` with `samples/gap-comparison.csv`. These are synthetic data, not recorded laps. The comparison has no readings between 30 and 90 m. Both charts leave that section blank, and the summary reports 59 skipped points out of the 121 whole metres in range.

## CSV format

Use one flattened lap per file. The exports join packets **within** a lap by `m_frameIdentifier`. The app uses that column to check ordering; it compares the two laps by distance. Put laps from the same track and layout on either side.

- `m_frameIdentifier`: unsigned frame number, strictly increasing.
- `m_currentLapTimeInMS`: unsigned elapsed milliseconds from the lap start.
- `m_lapDistance`: distance along the lap in metres. Rows below zero are dropped.
- `m_speed`: integer speed in km/h.

Columns can appear in any order. Additional fields such as throttle, DRS and ERS are ignored by this version. Distance and elapsed time must not go backwards after filtering. Partial exports are supported, and the app only plots the overlapping whole metres. Exact distance matches use the first arrival at that distance. When the car is stationary, interpolation beyond that distance uses the departure sample so its stopped time is retained.

Time delta is comparison elapsed time minus baseline elapsed time. Negative means the comparison reached that point sooner. Interpolation estimates values between observed samples, with no extrapolation beyond the shared range. If a point would require interpolating between readings more than 25 m apart in either lap, the app leaves it out of both charts. Exact readings at the ends of the gap can still be compared. This spacing limit does not detect every recording problem, and the format does not identify the track or layout.

## Tests

```powershell
dotnet test tests/LapCompare.Tests
```

`LapCompare.Core` and its tests target .NET 10 and also run on macOS and Linux. The WPF interface targets `net10.0-windows` and runs on Windows. The CSVs are read on the machine and never uploaded. This version does not capture UDP or report profiling results.
