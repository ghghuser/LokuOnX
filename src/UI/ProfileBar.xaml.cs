using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Recorder.Core;

namespace Recorder.UI;

/// <summary>プロファイルの選択・保存・削除・JSON入出力（PROJECT.md §3-6）。エラーは Error イベントで画面内の赤文字に出す。</summary>
public partial class ProfileBar : UserControl
{
    private Settings? _s;
    private bool _loading;

    /// <summary>プロファイルを読み込んだ・保存した（画面の設定を読み直す）。</summary>
    public event Action? Applied;

    /// <summary>保存・削除をした（設定の値は変わっていないので、画面や出力は作り直さない）。</summary>
    public event Action? Stored;

    /// <summary>何かの操作を始めた（前のエラーを消す）。</summary>
    public event Action? Acting;

    /// <summary>エラー（赤文字で出す）。</summary>
    public event Action<string>? Error;

    /// <summary>保存・書き出しの直前に呼ばれる（入力途中の欄を設定へ反映する）。</summary>
    public Action? Prepare { get; set; }

    private string _active = "";          // いま使っているプロファイル（保存されているもの）。無ければ空
    private string? _baseline;            // 使い始め・保存した時点の設定（変更の検出用）
    private bool _baselinePending = true; // 画面の読み直しが終わってから、次の周期で基準を取る
    private string? _openSel;
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(500) };

    public ProfileBar()
    {
        InitializeComponent();
        ProfileBox.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => { UpdatePlaceholder(); NoteText.Visibility = Visibility.Collapsed; }));
        _watch.Tick += (_, _) => Watch();
        Loaded += (_, _) => _watch.Start();
        Unloaded += (_, _) => _watch.Stop();
    }

    public void Init(Settings settings)
    {
        _s = settings;
        Reload(null);
        _active = _s.Profiles.Any(p => p.Name == _s.CurrentProfile) ? _s.CurrentProfile : "";
        _baselinePending = true;
    }

    /// <summary>名前に関係なく、設定の中身だけを文字にする（変更の有無の比較用）。</summary>
    private string Snapshot() => _s == null ? "" : ProfileJson.ToFile(_s.CaptureProfile("_"));

    private void Watch()
    {
        if (_s == null) return;
        if (_baselinePending) { _baseline = Snapshot(); _baselinePending = false; }
        var dirty = _active.Length > 0 && _baseline != null && Snapshot() != _baseline;
        DirtyText.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
        ProfileBox.SetResourceReference(Control.ForegroundProperty, dirty ? "CautionFg" : "WindowFg");
    }

    /// <summary>入力まちがいの知らせを、プロファイル欄の横に赤文字で出す（次の操作・入力で消える）。</summary>
    private void Note(string text)
    {
        NoteText.Text = text;
        NoteText.Visibility = Visibility.Visible;
    }

    private bool IsDirty => _active.Length > 0 && _baseline != null && Snapshot() != _baseline;

    private void UpdatePlaceholder()
    {
        var empty = _s != null && _s.Profiles.Count == 0 && string.IsNullOrEmpty(ProfileBox.Text) && !ProfileBox.IsKeyboardFocusWithin;
        Placeholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Box_FocusChanged(object sender, DependencyPropertyChangedEventArgs e) => UpdatePlaceholder();

    /// <summary>一覧を読み直す。select があればそれを選ぶ。</summary>
    public void Reload(string? select)
    {
        if (_s == null) return;
        var was = _loading;
        _loading = true;
        var names = _s.Profiles.Select(p => p.Name).ToList();
        ProfileBox.ItemsSource = names;
        var cur = select ?? _s.CurrentProfile;
        if (names.Contains(cur)) ProfileBox.SelectedItem = cur; else ProfileBox.Text = select ?? "";
        _loading = was;
        UpdatePlaceholder();
    }

    /// <summary>プルダウンから別のプロファイルを選んだときだけ切り替える（名前を打ち込んだだけでは切り替えない）。</summary>
    private void Profile_DropDownClosed(object? sender, EventArgs e)
    {
        if (_loading || _s == null || ProfileBox.SelectedItem is not string name || name == _openSel) return;
        var p = _s.Profiles.FirstOrDefault(x => x.Name == name);
        if (p == null) return;
        if (IsDirty && !ConfirmDialog.Ask(Window.GetWindow(this), Loc.Get("profile.discardConfirm", name)))
        {
            Reload(_active);   // 取りやめ: 元の名前に戻す
            return;
        }
        Acting?.Invoke();
        _s.ApplyProfile(p);
        _active = name;
        _baselinePending = true;
        Applied?.Invoke();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_s == null) return;
        Acting?.Invoke();
        NoteText.Visibility = Visibility.Collapsed;
        var name = ProfileBox.Text.Trim();
        if (name.Length == 0) { Note(Loc.Get("profile.err.noName")); return; }
        var exists = _s.Profiles.Any(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));
        if (exists && !string.Equals(name, _active, StringComparison.CurrentCultureIgnoreCase)
            && !ConfirmDialog.Ask(Window.GetWindow(this), Loc.Get("profile.overwriteConfirm", name))) return;
        Prepare?.Invoke();
        _s.SaveProfile(_s.CaptureProfile(name));
        if (_s.SaveError != null) { Error?.Invoke(Loc.Get("profile.err.saveFailed", _s.SaveError)); return; }
        _s.CurrentProfile = name;
        _active = name;
        _baselinePending = true;
        Reload(name);
        Stored?.Invoke();
    }

    /// <summary>選んでいる（名前欄にある）プロファイルを、もう一度読み込む。保存していない変更を捨てて元に戻したいときに使う。</summary>
    private void Revert_Click(object sender, RoutedEventArgs e)
    {
        if (_s == null) return;
        Acting?.Invoke();
        var name = ProfileBox.Text.Trim();
        var p = _s.Profiles.FirstOrDefault(x => x.Name == name);
        if (p == null) { Note(Loc.Get("profile.err.noSuch")); return; }
        _s.ApplyProfile(p);
        _active = p.Name;
        _baselinePending = true;
        Applied?.Invoke();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_s == null) return;
        Acting?.Invoke();
        var name = ProfileBox.Text.Trim();
        if (!_s.Profiles.Any(p => p.Name == name)) { Note(Loc.Get("profile.err.noSuch")); return; }
        if (!ConfirmDialog.Ask(Window.GetWindow(this), Loc.Get("profile.deleteConfirm", name))) return;
        _s.DeleteProfile(name);
        if (_s.CurrentProfile == name) _s.CurrentProfile = "";
        if (_active == name) _active = "";
        Reload("");
        Stored?.Invoke();
    }

    /// <summary>プルダウンを開くとき、フォルダに入れた・消したファイルを反映する。</summary>
    private void Profile_DropDownOpened(object? sender, EventArgs e)
    {
        if (_s == null) return;
        var text = ProfileBox.Text;
        Reload(text);
        ProfileBox.Text = text;
        _openSel = ProfileBox.SelectedItem as string;
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_s == null) return;
        Acting?.Invoke();
        try
        {
            Directory.CreateDirectory(_s.ProfileFolder);
            Process.Start(new ProcessStartInfo(_s.ProfileFolder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Error?.Invoke(Loc.Get("profile.err.openFolder", ex.Message));
        }
    }
}
