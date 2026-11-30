using System.Windows;
using System.Windows.Controls;
using Gokko.Core;
using Microsoft.Win32;
using Recorder.Core;

namespace Gokko.UI;

/// <summary>
/// キューシートの画面（右のタブ、または別ウィンドウに置く）。上＝プロファイルと進行の操作、中＝行の一覧、下＝行の編集。
/// プロファイル欄は CuePanel.Profile.cs、行の操作は CuePanel.Rows.cs。
/// </summary>
public sealed partial class CuePanel : DockPanel
{
    private readonly CueEngine _engine;
    private readonly CueStore _store;
    private readonly GokkoSettings _settings;
    private readonly Action _saveSettings;
    private readonly TextBlock _stateText = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), MinHeight = 34, FontSize = 12 };
    private readonly Button _detach = new() { Focusable = false, Padding = new Thickness(8, 4, 8, 4) };
    private CueSheet _sheet;

    /// <summary>画面下のステータスに出す知らせ。</summary>
    public event Action<string>? Status;
    /// <summary>「別ウィンドウ／タブに戻す」を押した。</summary>
    public event Action? DetachClicked;

    public CuePanel(CueEngine engine, CueStore store, GokkoSettings settings, Action saveSettings)
    {
        _engine = engine;
        _store = store;
        _settings = settings;
        _saveSettings = saveSettings;
        _sheet = store.LoadWorking(out var error);
        _engine.Sheet = _sheet;
        if (error.Length > 0) Dispatcher.BeginInvoke(() => Status?.Invoke(Loc.Get("g.cue.err.working", error)));
        _engine.Failed += OnFailed;
        Margin = new Thickness(10);
        LastChildFill = true;

        var top = new StackPanel();
        top.Children.Add(BuildProfile());
        var run = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        run.Children.Add(Command("g.cue.start", "g.cue.start.tip", () => _engine.Start(Math.Max(0, _sheet.IndexOf(_selectedId)), DateTime.Now)));
        run.Children.Add(Command("g.cue.next", "g.cue.next.tip", () => _engine.Next(DateTime.Now)));
        run.Children.Add(Command("g.cue.stop", "g.cue.stop.tip", () => _engine.Stop()));
        _detach.Click += (_, _) => DetachClicked?.Invoke();
        SetDetached(false);
        run.Children.Add(_detach);
        top.Children.Add(run);
        top.Children.Add(_stateText);
        SetDock(top, Dock.Top);
        Children.Add(top);

        var bottom = BuildRowButtons();
        SetDock(bottom, Dock.Bottom);
        Children.Add(bottom);

        Children.Add(BuildList());
        RebuildRows();
        ShowDirty();
    }

    private Button Command(string key, string tipKey, Action action)
    {
        var b = new Button { Content = Loc.Get(key), ToolTip = Loc.Get(tipKey), Focusable = false, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 5, 0) };
        b.Click += (_, _) => { action(); Refresh(); };
        return b;
    }

    public void SetDetached(bool detached)
    {
        _detach.Content = Loc.Get(detached ? "g.cue.attach" : "g.cue.detach");
        _detach.ToolTip = Loc.Get(detached ? "g.cue.attach.tip" : "g.cue.detach.tip");
    }

    private void OnFailed(CueFailure f)
    {
        var number = _sheet.IndexOf(f.RowId) + 1;
        Status?.Invoke(f.File.Length == 0
            ? Loc.Get("g.cue.err.empty", number)
            : Loc.Get("g.cue.err.load", number, System.IO.Path.GetFileName(f.File), f.Error));
    }

    /// <summary>進行の状態を画面へ反映する（MainWindow が細かい間隔で呼ぶ）。</summary>
    public void Refresh()
    {
        var now = DateTime.Now;
        var nextId = _engine.NextRowId;
        var pendingId = _engine.PendingRowId;
        foreach (var v in _views)
        {
            var playing = _engine.TryGetPlaying(v.RowId, out var progress, out var file);
            var text = "";
            if (v.RowId == pendingId) text = Loc.Get(_engine.PendingIsLoading ? "g.cue.tag.loading" : "g.cue.tag.wait");
            else if (playing) text = "▶";
            else if (v.RowId == nextId) text = Loc.Get("g.cue.tag.next");
            if (playing && _sheet.Find(v.RowId)?.Kind == CueKind.Random) text = "▶ " + Short(System.IO.Path.GetFileNameWithoutExtension(file));
            v.SetState(text, playing ? progress : 0);
        }
        var state = StateText(now, nextId, pendingId);
        if (_stateText.Text != state) _stateText.Text = state;
    }

    private static string Short(string s) => s.Length > 12 ? s[..12] + "…" : s;

    private string StateText(DateTime now, string? nextId, string? pendingId)
    {
        if (!_engine.Running) return Loc.Get("g.cue.state.idle");
        var head = Loc.Get("g.cue.state.running", CueTime.Span((now - _engine.SessionStart).TotalSeconds));
        if (pendingId != null) return head + "\n" + Loc.Get(_engine.PendingIsLoading ? "g.cue.state.loading" : "g.cue.state.waiting", _sheet.IndexOf(pendingId) + 1);
        var next = _sheet.Find(nextId);
        if (next == null) return head + "\n" + Loc.Get("g.cue.state.last");
        var number = _sheet.IndexOf(next.Id) + 1;
        if (_engine.DueAt(next) is { } due) return head + "\n" + Loc.Get("g.cue.state.countdown", number, CueTime.Span(Math.Ceiling((due - now).TotalSeconds)));
        return head + "\n" + Loc.Get(next.Trigger == CueTrigger.AfterPrev ? "g.cue.state.after" : "g.cue.state.manual", number);
    }
}
