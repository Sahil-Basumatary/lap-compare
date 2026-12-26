using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using LapCompare.Core;

namespace LapCompare.Desktop;

public sealed class DistancePlot : FrameworkElement
{
    private static readonly Typeface LabelFont = new("Segoe UI");
    private static readonly Pen GridLine = MakePen(0xDCE4ED, 1);
    private static readonly Pen ZeroLine = MakePen(0x66768A, 1);
    private static readonly Pen BaselineLine = MakePen(0x1756A9, 2);
    private static readonly Pen ComparisonLine = MakePen(0x994000, 2, DashStyles.Dash);
    private static readonly Pen DeltaLine = MakePen(0x17604B, 2);
    private static readonly Brush LabelColor = FrozenBrush(0x46576D);
    private IReadOnlyList<AlignedSample> samples = [];

    public bool IsDelta { get; set; }

    public void SetSamples(IReadOnlyList<AlignedSample> points)
    {
        samples = points;
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth < 150 || ActualHeight < 70)
        {
            return;
        }

        if (samples.Count == 0)
        {
            DrawLabel(dc, "No comparison loaded", new Point(ActualWidth / 2, ActualHeight / 2 - 7), 0.5);
            return;
        }

        var area = new Rect(50, 12, ActualWidth - 68, ActualHeight - 52);
        double xMin = samples[0].DistanceMetres;
        double xMax = samples[^1].DistanceMetres;
        bool singlePoint = xMin == xMax;
        if (singlePoint)
        {
            xMin -= 0.5;
            xMax += 0.5;
        }

        var (yMin, yMax) = ValueRange();
        double ToX(double metre) => area.Left + (metre - xMin) / (xMax - xMin) * area.Width;
        double ToY(double value) => area.Bottom - (value - yMin) / (yMax - yMin) * area.Height;
        DrawAxes(dc, area, xMin, xMax, yMin, yMax, singlePoint);

        dc.PushClip(new RectangleGeometry(area));
        if (IsDelta)
        {
            double zeroY = ToY(0);
            dc.DrawLine(ZeroLine, new Point(area.Left, zeroY), new Point(area.Right, zeroY));
            DrawSeries(dc, DeltaLine, s => new Point(ToX(s.DistanceMetres), ToY(s.DeltaMilliseconds)));
        }
        else
        {
            DrawSeries(dc, BaselineLine, s => new Point(ToX(s.DistanceMetres), ToY(s.BaselineSpeedKph)));
            DrawSeries(dc, ComparisonLine, s => new Point(ToX(s.DistanceMetres), ToY(s.ComparisonSpeedKph)));
        }

        dc.Pop();
    }

    private (double Min, double Max) ValueRange()
    {
        double low = IsDelta ? 0 : double.PositiveInfinity;
        double high = IsDelta ? 0 : double.NegativeInfinity;
        foreach (var point in samples)
        {
            double a = IsDelta ? point.DeltaMilliseconds : point.BaselineSpeedKph;
            double b = IsDelta ? a : point.ComparisonSpeedKph;
            low = Math.Min(low, Math.Min(a, b));
            high = Math.Max(high, Math.Max(a, b));
        }

        double padding = Math.Max(1, (high - low) * 0.08);
        return (IsDelta ? low - padding : Math.Max(0, low - padding), high + padding);
    }

    private void DrawAxes(
        DrawingContext dc, Rect area, double xMin, double xMax, double yMin, double yMax, bool singlePoint)
    {
        const int horizontalIntervals = 4;
        for (int i = 0; i <= horizontalIntervals; i++)
        {
            double ratio = i / (double)horizontalIntervals;
            double y = area.Bottom - ratio * area.Height;
            dc.DrawLine(GridLine, new Point(area.Left, y), new Point(area.Right, y));
            DrawLabel(dc, $"{yMin + ratio * (yMax - yMin):N0}", new Point(area.Left - 8, y - 7), 1);
        }

        if (singlePoint)
        {
            DrawLabel(dc, $"{samples[0].DistanceMetres:N0}",
                new Point(area.Left + area.Width / 2, area.Bottom + 3), 0.5);
        }
        else
        {
            int gridSpan = (int)(xMax - xMin);
            int intervals = Math.Min(gridSpan, 5);
            for (int i = 0; i <= intervals; i++)
            {
                double distance = xMin + Math.Round(i * gridSpan / (double)intervals);
                double x = area.Left + (distance - xMin) / gridSpan * area.Width;
                dc.DrawLine(GridLine, new Point(x, area.Top), new Point(x, area.Bottom));
                DrawLabel(dc, $"{distance:N0}", new Point(x, area.Bottom + 3), 0.5);
            }
        }

        DrawLabel(dc, "Distance (m)", new Point(area.Left + area.Width / 2, area.Bottom + 21), 0.5);
    }

    private void DrawSeries(DrawingContext dc, Pen pen, Func<AlignedSample, Point> project)
    {
        Point start = project(samples[0]);
        if (samples.Count == 1)
        {
            dc.DrawEllipse(pen.Brush, null, start, 3, 3);
            return;
        }

        var path = new StreamGeometry();
        using (var context = path.Open())
        {
            context.BeginFigure(start, isFilled: false, isClosed: false);
            for (int i = 1; i < samples.Count; i++)
            {
                context.LineTo(project(samples[i]), isStroked: true, isSmoothJoin: true);
            }
        }

        path.Freeze();
        dc.DrawGeometry(null, pen, path);
    }

    private void DrawLabel(DrawingContext dc, string label, Point position, double alignment)
    {
        var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            LabelFont, 11, LabelColor, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point(position.X - text.Width * alignment, position.Y));
    }

    private static SolidColorBrush FrozenBrush(int rgb)
    {
        var brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        brush.Freeze();
        return brush;
    }

    private static Pen MakePen(int rgb, double width, DashStyle? dashStyle = null)
    {
        var pen = new Pen(FrozenBrush(rgb), width);
        if (dashStyle is not null)
        {
            pen.DashStyle = dashStyle;
        }

        pen.Freeze();
        return pen;
    }
}
