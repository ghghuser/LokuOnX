using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Recorder.UI;

/// <summary>LevelBar の下に出す dB の目盛り（-60 -48 -36 -24 -12 -6 0）。LevelBar と同じ左右の余白で、棒の位置にそろえる。</summary>
public sealed class LevelScale : FrameworkElement
{
    private static readonly int[] Ticks = { -60, -48, -36, -24, -12, -6, 0 };

    private static readonly int[] CenterTicks = { 0, -12, -24, -36, -48 };
    private bool _centered;

    public LevelScale() => Height = 13;

    /// <summary>バランスのときの目盛り（真ん中が -60、左右の端が 0 の、左右対称）。</summary>
    public bool Centered
    {
        get => _centered;
        set
        {
            if (_centered == value) return;
            _centered = value;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double barW = w - LevelBar.ClipWidth - LevelBar.Gap;
        if (barW <= 20) return;
        var brush = TryFindResource("WindowFg") as Brush ?? Brushes.Gray;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var pen = new Pen(Brushes.Gray, 1);
        void Tick(int db, double x)
        {
            dc.DrawLine(pen, new Point(x, 0), new Point(x, 2.5));
            var text = new FormattedText(db.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, new Typeface("Yu Gothic UI"), 9, brush, dpi);
            // 端は棒からはみ出さないように寄せる
            double left = Math.Clamp(x - text.Width / 2, 0, Math.Max(0, w - text.Width));
            dc.PushOpacity(0.6);
            dc.DrawText(text, new Point(left, 2));
            dc.Pop();
        }
        if (_centered)
        {
            double half = barW / 2;
            foreach (var db in CenterTicks)
            {
                double f = (db + 60) / 60.0;
                Tick(db, half * (1 - f));          // 左の棒（左端が 0 dB）
                Tick(db, half + half * f);         // 右の棒（右端が 0 dB）
            }
            dc.DrawLine(pen, new Point(half, 0), new Point(half, 2.5));   // 真ん中（-60）
            return;
        }
        foreach (var db in Ticks) Tick(db, barW * (db + 60) / 60.0);
    }
}
