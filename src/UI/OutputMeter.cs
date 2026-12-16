using Recorder.Core;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Recorder.UI;

/// <summary>
/// 出力レベル（dB）と全体ゲインの融合メーター。L・R の2本のメーターと、下に dB の目盛り。つまみの動かし方は見出しの右のボタンで切り替える
/// （≡ 左右一括＝2本にまたがる1つのつまみ／⇅ 左右それぞれ／⇄ バランス＝メーターが真ん中から左右へ伸びる）。
/// 録音中は録音するミックス後の音量、待機中・入力チェック中は選んだデバイスの音量（全体ゲイン後）を出す。
/// </summary>
public sealed class OutputMeter : Grid
{
    private static string DefaultTip => Loc.Get("outmeter.defaultTip");

    private readonly GainMeter _gain = new(2, 11, true);

    /// <summary>全体ゲインのつまみ（メーターと一体）。</summary>
    public GainMeter Gain => _gain;

    /// <summary>全体ゲインの数値（+2.0 dB など）。見出しの右に出る。</summary>
    public TextBlock GainText { get; } = new() { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>ゲインの動かし方の切り替えボタン（≡ 左右一括／⇅ 左右それぞれ／⇄ バランス）。</summary>
    public Button ModeButton { get; } = new();

    private readonly TextBlock _labelL = Label("L"), _labelR = Label("R");   // 左の「L」「R」（バランスのときは、メーターの両端に出るので隠す）
    private readonly LevelScale _scale = new() { Margin = new Thickness(0, 2, 0, 0) };

    /// <summary>録音コンソール用（XAML から作られる。XAML は引数なしのコンストラクターが必須なので、省略可能な引数では代用できない）。</summary>
    public OutputMeter() : this(Loc.Get("outputmeter.s01"), null)
    {
    }

    /// <param name="heading">見出し。</param>
    /// <param name="tip">ツールチップ（null なら録音コンソール用の説明）。</param>
    public OutputMeter(string heading, string? tip)
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < 4; i++) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 3), LastChildFill = true };
        DockPanel.SetDock(GainText, Dock.Right);
        head.Children.Add(GainText);
        ModeButton.Style = (Style)Application.Current.FindResource("FxButton");
        ModeButton.FontFamily = new FontFamily("Segoe UI Symbol");
        ModeButton.FontSize = 11;
        ModeButton.Height = 18;
        ModeButton.MinWidth = 22;
        ModeButton.Margin = new Thickness(0, 0, 6, 0);
        ModeButton.Click += (_, _) => _gain.Mode = (_gain.Mode + 1) % 3;
        DockPanel.SetDock(ModeButton, Dock.Right);
        head.Children.Add(ModeButton);
        head.Children.Add(new TextBlock { Text = heading, FontSize = 11, Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center });
        SetColumnSpan(head, 2);
        Add(head, 0, 0);
        Add(_labelL, 1, 0);
        Add(_labelR, 2, 0);
        SetRowSpan(_gain, 2);
        _gain.VerticalAlignment = VerticalAlignment.Top;
        Add(_gain, 1, 1);
        Add(_scale, 3, 1);
        ToolTip = tip ?? DefaultTip;
        _gain.AttachReset(GainText);   // 数字のダブルクリックで 0 dB（バランスは中央）
        _gain.ValueChanged += (_, _) => ShowGain();
        ShowGain();
    }

    private static TextBlock Label(string text) => new()
    {
        Text = text, FontSize = 11, Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center,
        LineHeight = 11, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, Margin = new Thickness(0, 0, 0, 1),
    };

    private void Add(UIElement e, int row, int col)
    {
        SetRow(e, row);
        SetColumn(e, col);
        Children.Add(e);
    }

    private static string GainLabel(double db) => GainMath.IsMuted(db)
        ? Loc.Get("devlist.mute")
        : db.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " dB";

    private static string ShortLabel(double db) => GainMath.IsMuted(db)
        ? Loc.Get("devlist.mute")
        : db.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture);

    private static string BalanceLabel(double b) => b == 0
        ? Loc.Get("devlist.balance.center")
        : (b > 0 ? "R " : "L ") + Math.Round(Math.Abs(b) * 100).ToString(CultureInfo.InvariantCulture) + "%";

    /// <summary>ゲインの数字・動かし方のボタン・目盛りを、いまの状態に合わせる（ミュートは橙）。</summary>
    public void ShowGain()
    {
        var g = _gain;
        switch (g.Mode)
        {
            case 1: GainText.Text = "L " + ShortLabel(g.Value) + "  R " + ShortLabel(g.ValueR); break;
            case 2: GainText.Text = GainLabel(g.Value) + "  " + BalanceLabel(g.Balance); break;
            default: GainText.Text = GainLabel(g.Value); break;
        }
        GainText.FontSize = g.Mode == 0 ? 12 : 10.5;
        _scale.Centered = g.Mode == 2;   // バランスは真ん中が -60・左右の端が 0 の目盛り
        _labelL.Visibility = _labelR.Visibility = g.Mode == 2 ? Visibility.Hidden : Visibility.Visible;
        ModeButton.Content = g.Mode switch { 1 => "⇅", 2 => "⇄", _ => "≡" };
        ModeButton.ToolTip = Loc.Get("devlist.mode." + g.Mode);
        if (g.AnyMuted)
        {
            GainText.Foreground = MeterColors.Muted;
            GainText.FontWeight = FontWeights.SemiBold;
        }
        else
        {
            GainText.ClearValue(TextBlock.ForegroundProperty);
            GainText.ClearValue(TextBlock.FontWeightProperty);
        }
    }

    /// <summary>左右のピーク（0.0〜1.0超）を渡す（50msごと）。</summary>
    public void Update(float left, float right)
    {
        _gain.Bars[0].Update(left);
        _gain.Bars[1].Update(right);
    }

    /// <summary>メーターを下げる（音が来ていないとき）。</summary>
    public void Fade() => Update(0, 0);

    public void Reset() => _gain.Reset();
}
