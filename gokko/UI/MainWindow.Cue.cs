using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Gokko.Core;
using Gokko.Win;
using Recorder.Core;

namespace Gokko.UI;

/// <summary>キューシートのタブと別ウィンドウ。進行の中身は <see cref="CueEngine"/>、画面は <see cref="CuePanel"/>。</summary>
public sealed partial class MainWindow
{
    // 別ウィンドウへ移すときは Border の Child を付け替える（ContentControl だと、前の親から外れる前に付け替えて例外になる）
    private readonly Border _cueTabHost = new();
    private CueEngine _cue = null!;
    private CuePanel _cuePanel = null!;
    private Window? _cueWindow;

    private TabItem BuildCueTab()
    {
        var store = new CueStore(AppContext.BaseDirectory);
        var cache = new CueClipCache(path =>
        {
            var clip = AudioLoader.Decode(path, AudioLoader.MaxCueSeconds, out var error);
            return (clip, error);
        });
        _cue = new CueEngine(_player.Mixer, cache, store.ListFiles);
        _cuePanel = new CuePanel(_cue, store, _settings, SaveSettings);
        _cuePanel.Status += ShowStatus;
        _cuePanel.DetachClicked += () => { if (_cueWindow == null) DetachCue(); else _cueWindow.Close(); };
        _cueTabHost.Child = _cuePanel;
        return new TabItem { Header = Loc.Get("g.tab.cue"), Content = _cueTabHost };
    }

    private void DetachCue()
    {
        var back = new Button { Content = Loc.Get("g.cue.attach"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 0, 0) };
        back.Click += (_, _) => _cueWindow?.Close();
        var away = new StackPanel { Margin = new Thickness(12, 24, 12, 12) };
        away.Children.Add(new TextBlock { Text = Loc.Get("g.cue.detached"), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        away.Children.Add(back);
        _cueTabHost.Child = away;

        var host = new Border { Child = _cuePanel };
        host.SetResourceReference(Border.BackgroundProperty, "PanelBg");
        var w = new Window { Title = Loc.Get("g.cue.window.title"), Width = 620, Height = 720, MinWidth = 360, MinHeight = 420, Icon = Icon, Content = host };
        ThemeManager.Attach(w);
        PlaceCueWindow(w);
        w.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            StopEverything();
            e.Handled = true;
        };
        w.Closing += (_, _) =>
        {
            var r = w.RestoreBounds;
            if (!r.IsEmpty) _settings.CueRect = string.Join(",", new[] { r.Left, r.Top, r.Width, r.Height }.Select(v => v.ToString("0", CultureInfo.InvariantCulture)));
            host.Child = null;
            _cueTabHost.Child = _cuePanel;
            _cuePanel.SetDetached(false);
            _cueWindow = null;
            SaveSettings();
        };
        _cueWindow = w;
        _cuePanel.SetDetached(true);
        w.Show();
    }

    /// <summary>前回の位置と大きさ（画面の外になるときは使わない）。</summary>
    private void PlaceCueWindow(Window w)
    {
        var parts = _settings.CueRect.Split(',');
        var v = new double[4];
        if (parts.Length != 4) return;
        for (var i = 0; i < 4; i++)
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) || !double.IsFinite(v[i])) return;
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (v[2] < w.MinWidth || v[3] < w.MinHeight || !screen.Contains(new Point(v[0] + 60, v[1] + 20))) return;
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = v[0];
        w.Top = v[1];
        w.Width = v[2];
        w.Height = v[3];
    }

    private void TickCue()
    {
        _cue.Tick(DateTime.Now);
        _cuePanel.Refresh();
    }

    /// <summary>全停止: パッドもキューシートの進行も、すぐ止める。</summary>
    private void StopEverything()
    {
        _cue.StopNow();
        _pads.StopAll();
    }
}
