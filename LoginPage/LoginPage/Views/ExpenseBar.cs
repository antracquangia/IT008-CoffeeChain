using System.Windows;
using System.Windows.Media;
using LoginPage.Models;

namespace LoginPage.Views;

public sealed class ExpenseBar : FrameworkElement
{
    public static readonly DependencyProperty PartsProperty = DependencyProperty.Register(
        nameof(Parts), typeof(IReadOnlyList<ExpensePart>), typeof(ExpenseBar),
        new FrameworkPropertyMetadata(Array.Empty<ExpensePart>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<ExpensePart> Parts
    {
        get => (IReadOnlyList<ExpensePart>)GetValue(PartsProperty);
        set => SetValue(PartsProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var track = new RectangleGeometry(new Rect(RenderSize), ActualHeight / 2, ActualHeight / 2);
        dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(239, 242, 239)), null, track);
        if (Parts is not { Count: > 0 }) return;
        var total = Parts.Sum(part => part.Amount);
        if (total <= 0) return;
        dc.PushClip(track);
        double left = 0;
        foreach (var part in Parts.Where(p => p.Amount > 0))
        {
            var width = ActualWidth * (double)(part.Amount / total);
            var gap = left == 0 ? 0 : Math.Min(3, width / 4);
            var color = (Color)ColorConverter.ConvertFromString(part.Color);
            dc.DrawRoundedRectangle(new SolidColorBrush(color), null,
                new Rect(left + gap, 0, width - gap, ActualHeight), 2, 2);
            left += width;
        }
        dc.Pop();
    }
}
