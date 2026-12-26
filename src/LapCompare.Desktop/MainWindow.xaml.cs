using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using LapCompare.Core;
using Microsoft.Win32;

namespace LapCompare.Desktop;

public partial class MainWindow : Window
{
    private string? baselinePath;
    private string? comparisonPath;
    private CancellationTokenSource? activeComparison;

    public MainWindow()
    {
        InitializeComponent();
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
        SetPlots([]);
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
        SetPlots([]);
        SetStatus("Aligning the laps by distance…");
        try
        {
            var aligned = await Task.Run(() =>
            {
                var a = ReadLap(baseline, "Baseline", cancellation.Token);
                var b = ReadLap(comparison, "Comparison", cancellation.Token);
                return LapComparer.Align(a, b, cancellation.Token);
            }, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            SetPlots(aligned);
            AlignedSample end = aligned[^1];
            SetStatus($"{aligned.Count:N0} aligned samples · {aligned[0].DistanceMetres:N0}–{end.DistanceMetres:N0} m. "
                + $"At {end.DistanceMetres:N0} m: {end.BaselineSpeedKph:0.0} vs {end.ComparisonSpeedKph:0.0} km/h, "
                + $"delta {end.DeltaMilliseconds:+0.0;-0.0;0.0} ms.");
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

    private void SetPlots(IReadOnlyList<AlignedSample> samples)
    {
        SpeedPlot.SetSamples(samples);
        DeltaPlot.SetSamples(samples);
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
}
