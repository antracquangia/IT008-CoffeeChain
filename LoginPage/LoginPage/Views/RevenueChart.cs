using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using LoginPage.Models;

namespace LoginPage.Views;

public sealed class RevenueChart : FrameworkElement
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(
        nameof(Points), typeof(IReadOnlyList<DailyPoint>), typeof(RevenueChart),
        new FrameworkPropertyMetadata(Array.Empty<DailyPoint>(), FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((RevenueChart)d).active = -1));

    public IReadOnlyList<DailyPoint> Points
    {
        get => (IReadOnlyList<DailyPoint>)GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    private static readonly Brush Green = new SolidColorBrush(Color.FromRgb(25, 100, 75));
    private static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(206, 135, 67));
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(83, 109, 98));
    private static readonly Brush Line = new SolidColorBrush(Color.FromRgb(221, 229, 223));
    private static readonly Brush Area = new LinearGradientBrush(
        Color.FromArgb(46, 54, 147, 109), Color.FromArgb(3, 54, 147, 109), 90);
    private static readonly Typeface Regular = new("Segoe UI");
    private static readonly Typeface Bold = new("Segoe UI Semibold");
    private double left = 32;
    private double Right => ActualWidth - 21;
    private int active = -1;

    private FormattedText Label(string text, Brush color, bool bold = false, double size = 12) =>
        new(text, Display.Vi, FlowDirection.LeftToRight, bold ? Bold : Regular, size, color,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (Points is not { Count: > 0 } || ActualWidth < 120 || ActualHeight < 80) return;
        var count = Points.Count;
        var upper = (double)Points.Max(p => p.Values.Sales) / 1e6;
        var lower = Math.Min(0, (double)Points.Min(p => p.Values.Profit) / 1e6);
        var raw = upper == lower ? 2.5 : (upper - lower) / 4;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var step = new[] { 1d, 2, 2.5, 5, 10 }.Select(v => v * magnitude).FirstOrDefault(v => v >= raw, 10 * magnitude);
        var high = upper == lower ? 10 : Math.Ceiling(upper / step) * step;
        var low = Math.Floor(lower / step) * step;
        int ticks = (int)Math.Round((high - low) / step);
        string Tick(double v) => Math.Round(v, 9).ToString("#,##0.#########", Display.Vi);
        const double top = 14;
        var bottom = ActualHeight - 29;
        left = Math.Max(31, Math.Max(Label(Tick(low), Muted).Width,
            Label(Tick(high), Muted).Width) + 12);
        double X(int i) => left + (Right - left) * (count == 1 ? .5 : i / (count - 1d));
        double Y(double millions) => bottom - (bottom - top) * (millions - low) / (high - low);
        var gridPen = new Pen(Line, 1) { DashStyle = new DashStyle([4d, 4d], 0) };
        for (int i = 0; i <= ticks; i++)
        {
            var v = low + i * (high - low) / ticks;
            var y = Y(v);
            var label = Label(Tick(v), Muted);
            dc.DrawText(label, new Point(left - 10 - label.Width, y - label.Height / 2));
            dc.DrawLine(gridPen, new Point(left, y), new Point(Right, y));
        }
        dc.DrawLine(new Pen(Line, 1), new Point(left, Y(0)), new Point(Right, Y(0)));
        var labels = Math.Min(count, Math.Clamp((int)((Right - left) / 46) + 1, 2, 7));
        for (int j = 0; j < labels; j++)
        {
            var i = labels == 1 ? 0 : (int)Math.Round(j * (count - 1d) / (labels - 1));
            var label = Label(Points[i].Day.ToString("dd'/'MM"), Muted);
            dc.DrawText(label, new Point(X(i) - label.Width / 2, bottom + 9));
        }
        Point[] Series(Func<Totals, decimal> selector) => Points.Select((p, i) =>
            new Point(X(i), Y((double)selector(p.Values) / 1_000_000))).ToArray();
        var sales = Series(v => v.Sales);
        var profits = Series(v => v.Profit);
        DrawSeries(dc, sales, Green, Y(0));
        DrawSeries(dc, profits, Amber, null);
        if (active < 0 || active >= count) return;
        var x = X(active);
        dc.DrawLine(new Pen(Muted, 1) { DashStyle = DashStyles.Dash }, new Point(x, top), new Point(x, bottom));
        var rim = new Pen(Brushes.White, 2);
        dc.DrawEllipse(Green, rim, sales[active], 5, 5);
        dc.DrawEllipse(Amber, rim, profits[active], 5, 5);
        DrawTooltip(dc, x, Points[active]);
    }

    private static void DrawSeries(DrawingContext dc, Point[] pts, Brush brush, double? baseline)
    {
        var path = new StreamGeometry();
        using (var context = path.Open())
        {
            context.BeginFigure(pts[0], baseline.HasValue, false);
            for (int i = 1; i < pts.Length; i++)
            {
                var a = pts[i - 1];
                var b = pts[i];
                var dx = (b.X - a.X) * .36;
                context.BezierTo(new Point(a.X + dx, a.Y), new Point(b.X - dx, b.Y), b, true, true);
            }
            if (baseline is double y)
            {
                context.LineTo(new Point(pts[^1].X, y), false, false);
                context.LineTo(new Point(pts[0].X, y), false, false);
            }
        }
        dc.DrawGeometry(baseline.HasValue ? Area : null, new Pen(brush, 2.6), path);
        if (pts.Length > 10) return;
        var outline = new Pen(brush, 2);
        foreach (var point in pts) dc.DrawEllipse(Brushes.White, outline, point, 3.8, 3.8);
    }

    private void DrawTooltip(DrawingContext dc, double x, DailyPoint point)
    {
        var v = point.Values;
        string[] names = ["Doanh thu", "Lợi nhuận ước tính", "Tổng chi phí"];
        string[] amounts = [v.SalesText, v.ProfitText, v.CostText];
        var width = Math.Min(ActualWidth - 4, 153 + amounts.Max(t => Label(t, Green, true, 13).Width));
        var px = Math.Clamp(x > ActualWidth / 2 ? x - width - 13 : x + 13, 2, ActualWidth - width - 2);
        dc.DrawRoundedRectangle(Brushes.White, new Pen(Line, 1.5), new Rect(px, 3, width, 111), 10, 10);
        dc.DrawText(Label(point.Day.ToString("dd'/'MM'/'yyyy"), Green, true, 13), new Point(px + 12, 12));
        for (int i = 0; i < names.Length; i++)
        {
            var y = 36 + i * 23;
            dc.DrawText(Label(names[i], Muted), new Point(px + 12, y));
            var value = Label(amounts[i], i == 1 ? Amber : Green, true, 13);
            dc.DrawText(value, new Point(px + width - value.Width - 12, y));
        }
    }

    private void Select(int index)
    {
        if (active == index) return;
        active = index;
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Points is not { Count: > 0 } || Right <= left) return;
        var t = Math.Clamp((e.GetPosition(this).X - left) / (Right - left), 0, 1);
        Select((int)Math.Round(t * (Points.Count - 1)));
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Select(-1);
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        Select(-1);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Points is not { Count: > 0 }) return;
        if (e.Key is Key.Right or Key.Left)
        {
            Select(Math.Clamp(active + (e.Key == Key.Right ? 1 : -1), 0, Points.Count - 1));
            e.Handled = true;
        }
        if (e.Key == Key.Escape) Select(-1);
    }
}
