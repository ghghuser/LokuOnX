using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Gokko.Core;
using Recorder.Core;

namespace Gokko.UI;

/// <summary>キューシートの1行の見た目。番号・名前・条件・メモ・状態の印・再生の進み。メモだけの行は文だけ。</summary>
public sealed class CueRowView : Border
{
    private readonly TextBlock _state = new() { FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
    private readonly Border _bar = new() { Height = 3, HorizontalAlignment = HorizontalAlignment.Left, Width = 0, CornerRadius = new CornerRadius(2) };
    private readonly Grid _body = new();

    public string RowId { get; }

    public event Action<CueRowView>? PlayClicked;
    public event Action<CueRowView>? Selected;
    public event Action<CueRowView>? EditRequested;

    public CueRowView(CueRow row, int number)
    {
        RowId = row.Id;
        CornerRadius = new CornerRadius(6);
        BorderThickness = new Thickness(2);
        BorderBrush = Brushes.Transparent;
        Margin = new Thickness(0, 0, 0, 4);
        Padding = new Thickness(4, 3, 6, 2);
        Cursor = Cursors.Hand;
        if (row.Color < 0) SetResourceReference(BackgroundProperty, "CtrlBg");
        else
        {
            var c = ((SolidColorBrush)PadBrushes.Fill(row.Color)).Color;
            Background = new SolidColorBrush(Color.FromArgb((byte)(ThemeManager.IsDark ? 120 : 90), c.R, c.G, c.B));
        }

        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        if (row.Playable)
        {
            var play = new Button { Content = "▶", ToolTip = Loc.Get("g.cue.row.play"), Padding = new Thickness(0), Width = 26, Height = 24, Focusable = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            play.SetResourceReference(Control.BackgroundProperty, "PanelBg");
            play.Click += (_, _) => PlayClicked?.Invoke(this);
            line.Children.Add(play);
        }
        var num = new TextBlock { Text = number.ToString(), FontSize = 11, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        Grid.SetColumn(num, 1);
        line.Children.Add(num);

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock
        {
            Text = CueText.Title(row),
            FontWeight = row.Playable ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = row.Playable ? TextWrapping.NoWrap : TextWrapping.Wrap,
            TextTrimming = row.Playable ? TextTrimming.CharacterEllipsis : TextTrimming.None,
        });
        if (row.Playable)
        {
            texts.Children.Add(new TextBlock { Text = CueText.Summary(row), FontSize = 11, Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
            if (row.Memo.Length > 0) texts.Children.Add(new TextBlock { Text = row.Memo, FontSize = 11, TextWrapping = TextWrapping.Wrap });
        }
        Grid.SetColumn(texts, 2);
        line.Children.Add(texts);
        Grid.SetColumn(_state, 3);
        line.Children.Add(_state);

        _bar.SetResourceReference(BackgroundProperty, "Accent");
        _body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(4) });
        _body.Children.Add(line);
        Grid.SetRow(_bar, 1);
        _body.Children.Add(_bar);
        Child = _body;
        ToolTip = row.Playable && row.FilePath.Length > 0 && row.Kind == CueKind.Sound ? row.FilePath : null;

        MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            Selected?.Invoke(this);
            if (e.ClickCount == 2) EditRequested?.Invoke(this);
        };
    }

    public void SetSelected(bool selected)
    {
        if (selected) SetResourceReference(BorderBrushProperty, "Accent");
        else BorderBrush = Brushes.Transparent;
    }

    /// <summary>状態の印（再生中・次・読込中など）と進み具合。</summary>
    public void SetState(string text, double progress)
    {
        if (_state.Text != text) _state.Text = text;
        var w = _body.ActualWidth;
        _bar.Width = progress > 0 && w > 0 ? w * Math.Clamp(progress, 0, 1) : 0;
    }
}
