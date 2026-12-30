using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using LapCompare.Core;
using Microsoft.Win32;

namespace LapCompare.Desktop;

public partial class MainWindow : Window
{
    private const uint MonitorDefaultToNearest = 2;
    private string? baselinePath;
    private string? comparisonPath;
    private CancellationTokenSource? activeComparison;

    public MainWindow()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        nint handle = new WindowInteropHelper(this).Handle;
        var monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == 0 || !GetMonitorInfo(monitor, ref info) ||
            HwndSource.FromHwnd(handle)?.CompositionTarget is not { } target)
        {
            return;
        }

        var toDips = target.TransformFromDevice;
        Point start = toDips.Transform(new Point(info.WorkArea.Left, info.WorkArea.Top));
        Point end = toDips.Transform(new Point(info.WorkArea.Right, info.WorkArea.Bottom));
        double availableWidth = Math.Floor(end.X - start.X);
        double availableHeight = Math.Floor(end.Y - start.Y);
        if (availableWidth <= 0 || availableHeight <= 0 ||
            (Width <= availableWidth && Height <= availableHeight))
        {
            return;
        }

        MinWidth = Math.Min(MinWidth, availableWidth);
        MinHeight = Math.Min(MinHeight, availableHeight);
        Width = Math.Min(Width, availableWidth);
        Height = Math.Min(Height, availableHeight);
        Left = start.X + (availableWidth - Width) / 2;
        Top = start.Y + (availableHeight - Height) / 2;
    }

    private void ChooseBaseline(object sender, RoutedEventArgs e) =>
        ChooseFile("Choose baseline CSV", BaselineName, ref baselinePath);

    private void ChooseComparison(object sender, RoutedEventArgs e) =>
        ChooseFile("Choose comparison CSV", ComparisonName, ref comparisonPath);

    private void ChooseFile(string title, TextBlock label, ref string? path)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = "CSV files (*.csv)|*.csv",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        path = dialog.FileName;
        label.Text = Path.GetFileName(path);
        label.ToolTip = label.Text;
        CompareButton.IsEnabled = baselinePath is not null && comparisonPath is not null;
        SetPlots(null);
        SetStatus(CompareButton.IsEnabled ? "Ready to compare." : "Choose the other CSV.");
    }

    private async void CompareLaps(object sender, RoutedEventArgs e)
    {
        if (baselinePath is not string baseline || comparisonPath is not string comparison
            || activeComparison is not null)
        {
            return;
        }

        using var cancellation = new CancellationTokenSource();
        activeComparison = cancellation;
        InputPanel.IsEnabled = false;
        SetPlots(null);
        SetStatus("Aligning the laps by distance…");
        try
        {
            var result = await Task.Run(() =>
            {
                var a = ReadLap(baseline, "Baseline", cancellation.Token);
                var b = ReadLap(comparison, "Comparison", cancellation.Token);
                return LapComparer.Compare(a, b, cancellation.Token);
            }, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            SetPlots(result);
            SetStatus(DescribeComparison(result));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (InvalidDataException exception)
        {
            SetStatus(exception.Message);
        }
        finally
        {
            activeComparison = null;
            InputPanel.IsEnabled = true;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        activeComparison?.Cancel();
        base.OnClosed(e);
    }

    private static string DescribeComparison(LapComparison result)
    {
        string range = $"{result.StartDistanceMetres:N0}–{result.EndDistanceMetres:N0} m";
        if (result.Samples.Count == 0)
        {
            return $"No comparable points across {range}. The recorded readings are too far apart.";
        }

        AlignedSample end = result.Samples[^1];
        string summary = $"{result.Samples.Count:N0} aligned samples · {range}. "
            + $"At {end.DistanceMetres:N0} m: {end.BaselineSpeedKph:0.0} vs {end.ComparisonSpeedKph:0.0} km/h, "
            + $"delta {end.DeltaMilliseconds:+0.0;-0.0;0.0} ms.";
        return result.SkippedSampleCount == 0 ? summary
            : $"{summary} Blank sections skip {result.SkippedSampleCount:N0} points where readings are too far apart.";
    }

    private void SetPlots(LapComparison? result)
    {
        SpeedPlot.SetComparison(result);
        DeltaPlot.SetComparison(result);
    }

    private void SetStatus(string message)
    {
        StatusText.Text = message;
        UIElementAutomationPeer.FromElement(StatusText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private static LapTrace ReadLap(string path, string role, CancellationToken cancellationToken)
    {
        try
        {
            return LapCsv.ReadFile(path, cancellationToken);
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidDataException($"{role} ({Path.GetFileName(path)}): {exception.Message}", exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"{role} CSV could not be opened. Check the file is accessible.", exception);
        }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint MonitorFromWindow(nint window, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect MonitorArea;
        public NativeRect WorkArea;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
