using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Gokko.UI;

/// <summary>
/// 一覧の並べ替えのドラッグ（BGMリスト・キューシートで共通）。
/// 持ち上げた行は薄くなり、カーソルに名前の札が付いて動き、入る場所に線が出る。端に近づくと自動でスクロールする。
/// 使い方: 行ごとに Arm、一覧の DragOver で Over、DragLeave で Hide、Drop で TryDrop。
/// </summary>
public sealed class ReorderDrag
{
    /// <summary>ドラッグする中身。Payload＝ドロップ側へ渡す値／GhostText＝カーソルに付ける札／Lifted＝持ち上げて薄くする行。</summary>
    public sealed record Pick(object Payload, string GhostText, IReadOnlyList<FrameworkElement> Lifted);

    private readonly FrameworkElement _host;
    private readonly string _format;
    private readonly Func<IReadOnlyList<FrameworkElement>> _items;
    private readonly Func<ScrollViewer?> _scroller;
    private LineAdorner? _line;

    /// <param name="host">線を重ねる要素（行を含む一覧）。</param>
    /// <param name="format">このドラッグだけの目印（ファイルのドロップなど別のドラッグと区別する）。</param>
    /// <param name="items">いまの行（上から順）。</param>
    /// <param name="scroller">自動スクロールする ScrollViewer（なければ null）。</param>
    public ReorderDrag(FrameworkElement host, string format, Func<IReadOnlyList<FrameworkElement>> items, Func<ScrollViewer?>? scroller = null)
    {
        _host = host;
        _format = format;
        _items = items;
        _scroller = scroller ?? (() => null);
    }

    /// <summary>行をドラッグできるようにする。ボタンの上からは始めない。make が null を返したら始めない。</summary>
    public void Arm(FrameworkElement item, Func<Pick?> make)
    {
        Point? start = null;
        item.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((_, e) =>
            start = e.OriginalSource is DependencyObject d && Up<Button>(d) == null ? e.GetPosition(null) : null), true);
        item.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((_, _) => start = null), true);
        item.PreviewMouseMove += (_, e) =>
        {
            if (start is not Point s || e.LeftButton != MouseButtonState.Pressed) return;
            var now = e.GetPosition(null);
            if (Math.Abs(now.X - s.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(now.Y - s.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            start = null;
            if (make() is { } pick) Run(item, pick);
        };
    }

    /// <summary>一覧の DragOver から。この並べ替えのドラッグなら線を出して true（e は処理済みにする）。</summary>
    public bool Over(DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(_format)) { Hide(); return false; }
        e.Effects = DragDropEffects.Move;
        e.Handled = true;
        ShowLine(IndexAt(e.GetPosition(_host), out var y), y);
        AutoScroll(e);
        return true;
    }

    /// <summary>一覧の Drop から。この並べ替えのドラッグなら true。index＝入る位置（いまの並びでの、その行の前。末尾なら行数）。</summary>
    public bool TryDrop(DragEventArgs e, out object? payload, out int index)
    {
        payload = null;
        index = -1;
        Hide();
        if (!e.Data.GetDataPresent(_format)) return false;
        payload = e.Data.GetData(_format);
        index = IndexAt(e.GetPosition(_host), out _);
        e.Handled = true;
        return payload != null;
    }

    public void Hide()
    {
        if (_line == null) return;
        AdornerLayer.GetAdornerLayer(_host)?.Remove(_line);
        _line = null;
    }

    private void Run(FrameworkElement source, Pick pick)
    {
        var ghost = new Ghost(pick.GhostText);
        var saved = pick.Lifted.Select(l => (l, l.Opacity)).ToList();
        foreach (var (l, _) in saved) l.Opacity = 0.35;
        GiveFeedbackEventHandler follow = (_, _) => ghost.MoveToCursor(_host);
        source.GiveFeedback += follow;
        try
        {
            ghost.MoveToCursor(_host);
            DragDrop.DoDragDrop(source, new DataObject(_format, pick.Payload), DragDropEffects.Move);
        }
        finally
        {
            source.GiveFeedback -= follow;
            ghost.Close();
            foreach (var (l, o) in saved) l.Opacity = o;
            Hide();
        }
    }

    /// <summary>pos（一覧の中の位置）に入るときの位置（その行の前）。上半分なら前、下半分なら後ろ。lineY＝線の高さ。</summary>
    private int IndexAt(Point pos, out double lineY)
    {
        var items = _items();
        lineY = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var it = items[i];
            if (!it.IsVisible) continue;
            var top = it.TranslatePoint(new Point(0, 0), _host).Y;
            lineY = top + it.ActualHeight;
            if (pos.Y < top + it.ActualHeight / 2) { lineY = top; return i; }
        }
        return items.Count;
    }

    private void ShowLine(int index, double y)
    {
        if (_line == null)
        {
            var layer = AdornerLayer.GetAdornerLayer(_host);
            if (layer == null) return;
            _line = new LineAdorner(_host);
            layer.Add(_line);
        }
        _line.Set(y);
    }

    private void AutoScroll(DragEventArgs e)
    {
        const double edge = 28, step = 14;
        if (_scroller() is not { } sv) return;
        var p = e.GetPosition(sv);
        if (p.Y < edge) sv.ScrollToVerticalOffset(sv.VerticalOffset - step);
        else if (p.Y > sv.ActualHeight - edge) sv.ScrollToVerticalOffset(sv.VerticalOffset + step);
    }

    private static T? Up<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null && d is not T) d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as T;
    }

    private static Brush Accent => Application.Current.TryFindResource("Accent") as Brush ?? Brushes.DeepSkyBlue;

    /// <summary>入る場所の線。</summary>
    private sealed class LineAdorner : Adorner
    {
        private double _y;

        public LineAdorner(UIElement adorned) : base(adorned)
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
        }

        public void Set(double y)
        {
            _y = y;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var w = AdornedElement is FrameworkElement f ? f.ActualWidth : 0;
            var y = Math.Max(1.5, _y);
            dc.DrawRectangle(Accent, null, new Rect(0, y - 1.5, w, 3));
            dc.DrawEllipse(Accent, null, new Point(3, y), 4, 4);
        }
    }

    /// <summary>カーソルに付く、持ち上げた行の札。</summary>
    private sealed class Ghost
    {
        private readonly Popup _popup;

        public Ghost(string text)
        {
            var box = new Border { Padding = new Thickness(10, 4, 10, 4), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Opacity = 0.92, IsHitTestVisible = false };
            box.SetResourceReference(Border.BackgroundProperty, "PanelBg");
            box.SetResourceReference(Border.BorderBrushProperty, "Accent");
            var label = new TextBlock { Text = text, MaxWidth = 320, TextTrimming = TextTrimming.CharacterEllipsis };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            box.Child = label;
            _popup = new Popup { AllowsTransparency = true, Placement = PlacementMode.Absolute, IsHitTestVisible = false, Child = box, StaysOpen = true };
        }

        public void MoveToCursor(Visual relativeTo)
        {
            if (!GetCursorPos(out var px)) return;
            var to = PresentationSource.FromVisual(relativeTo)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var p = to.Transform(new Point(px.X, px.Y));
            _popup.HorizontalOffset = p.X + 16;
            _popup.VerticalOffset = p.Y + 18;
            _popup.IsOpen = true;
        }

        public void Close() => _popup.IsOpen = false;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT p);
    }
}
