using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Gokko.Core;
using Microsoft.Win32;
using Recorder.Core;

namespace Gokko.UI;

/// <summary>キューシートの行の設定ウィンドウ。種類と条件に合わせて、関係する項目だけを出す。</summary>
public sealed class CueRowDialog : Window
{
    private readonly CueRow _initial;
    private readonly CueStore _store;
    private readonly ComboBox _kind = new();
    private readonly TextBox _file = new();
    private readonly ComboBox _list = new();
    private readonly TextBox _memo = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 48, MaxHeight = 90, MaxLength = CueRow.MaxMemoLength };
    private readonly ComboBox _trigger = new();
    private readonly TextBox _clock = new() { Width = 100, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _elapsed = new() { Width = 100, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ComboBox _from = new();
    private readonly ComboBox _overlap = new();
    private readonly ComboBox _loop = new();
    private readonly ComboBox _order = new();
    private readonly TextBox _fadeIn = new() { Width = 60 };
    private readonly TextBox _fadeOut = new() { Width = 60 };
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
    private readonly List<Border> _swatches = new();
    private readonly Grid _grid = new();
    private readonly List<(string key, FrameworkElement label, FrameworkElement content)> _rows = new();
    private int _color;
    private CustomSwatch? _custom;

    public CueRow? Result { get; private set; }

    public CueRowDialog(CueRow initial, CueStore store)
    {
        _initial = initial;
        _store = store;
        Title = Loc.Get("g.cue.dlg.title");
        Width = 480;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        ThemeManager.Attach(this);

        Fill(_kind, (int)initial.Kind, "g.cue.kind.sound", "g.cue.kind.random", "g.cue.kind.memo");
        Fill(_trigger, (int)initial.Trigger, "g.cue.trig.manual", "g.cue.trig.clock", "g.cue.trig.elapsed", "g.cue.trig.after");
        Fill(_from, (int)initial.From, "g.cue.from.prev", "g.cue.from.start");
        Fill(_overlap, (int)initial.Overlap, "g.cue.over.cross", "g.cue.over.wait", "g.cue.over.mix");
        _file.Text = initial.FilePath;
        _memo.Text = initial.Memo;
        _clock.Text = CueTime.Clock(initial.ClockSeconds);
        _elapsed.Text = CueTime.Span(initial.ElapsedSeconds);
        _fadeIn.Text = initial.FadeIn.ToString("0.#", CultureInfo.InvariantCulture);
        _fadeOut.Text = initial.FadeOut.ToString("0.#", CultureInfo.InvariantCulture);
        _color = initial.Color;
        Fill(_order, initial.Sequential ? 1 : 0, "g.cue.order.shuffle", "g.cue.order.seq");
        FillLists(initial.ListName);
        FillLoop(initial.Loop ? 1 : 0);

        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Row("kind", "g.cue.dlg.kind", _kind);
        Row("file", "g.cue.dlg.file", WithButton(_file, "g.dlg.browse", Browse));
        Row("list", "g.cue.dlg.list", WithButton(_list, "g.cue.dlg.editlist", EditLists));
        Row("order", "g.cue.dlg.order", _order);
        Row("trigger", "g.cue.dlg.trigger", _trigger);
        Row("clock", "g.cue.dlg.clock", _clock);
        var elapsed = new DockPanel();
        DockPanel.SetDock(_elapsed, Dock.Left);
        _from.Margin = new Thickness(8, 0, 0, 0);
        elapsed.Children.Add(_elapsed);
        elapsed.Children.Add(_from);
        Row("elapsed", "g.cue.dlg.elapsed", elapsed);
        Row("overlap", "g.cue.dlg.overlap", _overlap);
        Row("loop", "g.cue.dlg.loop", _loop);
        var fades = new StackPanel { Orientation = Orientation.Horizontal };
        fades.Children.Add(Label("g.cue.dlg.fadein"));
        fades.Children.Add(_fadeIn);
        var outLabel = Label("g.cue.dlg.fadeout");
        outLabel.Margin = new Thickness(16, 0, 6, 0);
        fades.Children.Add(outLabel);
        fades.Children.Add(_fadeOut);
        Row("fade", "g.cue.dlg.fade", fades);
        Row("memo", "g.cue.dlg.memo", _memo);
        Row("color", "g.cue.dlg.color", Colors());

        var ok = new Button { Content = Loc.Get("g.dlg.ok"), IsDefault = true, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = Loc.Get("g.dlg.cancel"), IsCancel = true, MinWidth = 80 };
        ok.Click += (_, _) => Accept();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(_grid);
        root.Children.Add(_error);
        root.Children.Add(buttons);
        Content = root;

        _kind.SelectionChanged += (_, _) => { FillLoop(Math.Max(0, _loop.SelectedIndex)); ShowRows(); };
        _trigger.SelectionChanged += (_, _) => ShowRows();
        ShowRows();
    }

    private static void Fill(ComboBox combo, int selected, params string[] keys)
    {
        foreach (var k in keys) combo.Items.Add(Loc.Get(k));
        combo.SelectedIndex = selected;
    }

    private void FillLists(string selected)
    {
        _list.Items.Clear();
        foreach (var n in _store.ListNames()) _list.Items.Add(n);
        if (selected.Length > 0 && !_list.Items.Contains(selected)) _list.Items.Add(selected);
        _list.SelectedItem = selected.Length > 0 ? selected : null;
        if (_list.SelectedIndex < 0 && _list.Items.Count > 0) _list.SelectedIndex = 0;
    }

    /// <summary>鳴らし方の選択肢は、音声ファイルとBGMリストで言い方が違う。</summary>
    private void FillLoop(int selected)
    {
        var random = _kind.SelectedIndex == (int)CueKind.Random;
        _loop.Items.Clear();
        _loop.Items.Add(Loc.Get(random ? "g.cue.play.rndonce" : "g.cue.play.once"));
        _loop.Items.Add(Loc.Get(random ? "g.cue.play.rndloop" : "g.cue.play.loop"));
        _loop.SelectedIndex = selected;
    }

    private static TextBlock Label(string key) => new() { Text = Loc.Get(key), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };

    private static DockPanel WithButton(FrameworkElement main, string key, Action click)
    {
        var b = new Button { Content = Loc.Get(key), Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(6, 0, 0, 0) };
        b.Click += (_, _) => click();
        var p = new DockPanel();
        DockPanel.SetDock(b, Dock.Right);
        p.Children.Add(b);
        p.Children.Add(main);
        return p;
    }

    private void Row(string key, string labelKey, FrameworkElement content)
    {
        var i = _grid.RowDefinitions.Count;
        _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var label = new TextBlock { Text = Loc.Get(labelKey), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 12, 5) };
        content.Margin = new Thickness(0, 5, 0, 5);
        Grid.SetRow(label, i);
        Grid.SetRow(content, i);
        Grid.SetColumn(content, 1);
        _grid.Children.Add(label);
        _grid.Children.Add(content);
        _rows.Add((key, label, content));
    }

    private void ShowRows()
    {
        var kind = (CueKind)Math.Max(0, _kind.SelectedIndex);
        var trigger = (CueTrigger)Math.Max(0, _trigger.SelectedIndex);
        var playable = kind != CueKind.Memo;
        foreach (var (key, label, content) in _rows)
        {
            var show = key switch
            {
                "file" => kind == CueKind.Sound,
                "list" or "order" => kind == CueKind.Random,
                "trigger" or "loop" or "fade" => playable,
                "clock" => playable && trigger == CueTrigger.Clock,
                "elapsed" => playable && trigger == CueTrigger.Elapsed,
                "overlap" => playable && trigger != CueTrigger.AfterPrev,
                _ => true,
            };
            label.Visibility = content.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }
        _error.Visibility = Visibility.Collapsed;
    }

    private StackPanel Colors()
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = -1; i < PadConfig.ColorCount; i++)
        {
            var color = i;
            var sw = new Border { Width = 24, Height = 24, Margin = new Thickness(0, 0, 5, 0), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(2), Cursor = Cursors.Hand };
            if (i < 0)
            {
                sw.SetResourceReference(BackgroundProperty, "CtrlBg");
                sw.ToolTip = Loc.Get("g.cue.color.none");
                sw.Child = new TextBlock { Text = "✕", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
            else sw.Background = PadBrushes.Fill(i);
            sw.MouseLeftButtonUp += (_, _) => { _color = color; ShowColor(); };
            _swatches.Add(sw);
            p.Children.Add(sw);
        }
        _custom = new CustomSwatch(24, 4, () => _color, c => { _color = c; ShowColor(); }, this);
        p.Children.Add(_custom);
        ShowColor();
        return p;
    }

    private void ShowColor()
    {
        for (var i = 0; i < _swatches.Count; i++)
        {
            if (i - 1 == _color) _swatches[i].SetResourceReference(Border.BorderBrushProperty, "Fg");
            else _swatches[i].BorderBrush = Brushes.Transparent;
        }
        _custom?.Show(_color, (Brush)FindResource("Fg"));
    }

    private void Browse()
    {
        var dlg = new OpenFileDialog { Title = Loc.Get("g.cue.pick"), Filter = Loc.Get("g.dlg.filter"), InitialDirectory = SeFolder.Initial(_file.Text.Trim().Trim('"')) };
        if (dlg.ShowDialog(this) == true) _file.Text = dlg.FileName;
    }

    private void EditLists()
    {
        var dlg = new BgmListDialog(_store, _list.SelectedItem as string ?? "") { Owner = this };
        dlg.ShowDialog();
        FillLists(dlg.CurrentName);
    }

    private void Fail(string key)
    {
        _error.Text = Loc.Get(key);
        _error.Foreground = CueText.Error;
        _error.Visibility = Visibility.Visible;
    }

    private static bool Seconds(TextBox box, out double value)
    {
        var s = box.Text.Normalize(System.Text.NormalizationForm.FormKC).Trim();
        if (s.Length == 0) { value = 0; return true; }
        return double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && value <= CueRow.MaxFade;
    }

    private void Accept()
    {
        var kind = (CueKind)Math.Max(0, _kind.SelectedIndex);
        var trigger = (CueTrigger)Math.Max(0, _trigger.SelectedIndex);
        var file = _file.Text.Trim().Trim('"');
        var list = _list.SelectedItem as string ?? "";
        var clock = _initial.ClockSeconds;
        var elapsed = _initial.ElapsedSeconds;
        var fadeIn = _initial.FadeIn;
        var fadeOut = _initial.FadeOut;
        if (kind == CueKind.Sound && file.Length == 0) { Fail("g.cue.err.nofile"); return; }
        if (kind == CueKind.Random && list.Length == 0) { Fail("g.cue.err.nolist"); return; }
        if (kind != CueKind.Memo)
        {
            if (trigger == CueTrigger.Clock && !CueTime.TryParseClock(_clock.Text, out clock)) { Fail("g.cue.err.clock"); return; }
            if (trigger == CueTrigger.Elapsed && !CueTime.TryParseSpan(_elapsed.Text, out elapsed)) { Fail("g.cue.err.elapsed"); return; }
            if (!Seconds(_fadeIn, out fadeIn) || !Seconds(_fadeOut, out fadeOut)) { Fail("g.cue.err.fade"); return; }
        }
        Result = (_initial with
        {
            Kind = kind,
            FilePath = file,
            ListName = list,
            Memo = _memo.Text,
            Trigger = trigger,
            ClockSeconds = clock,
            ElapsedSeconds = elapsed,
            From = (CueFrom)Math.Max(0, _from.SelectedIndex),
            Overlap = (CueOverlap)Math.Max(0, _overlap.SelectedIndex),
            Sequential = _order.SelectedIndex == 1,
            Loop = _loop.SelectedIndex == 1,
            FadeIn = fadeIn,
            FadeOut = fadeOut,
            Color = _color,
        }).Normalize();
        DialogResult = true;
    }
}
