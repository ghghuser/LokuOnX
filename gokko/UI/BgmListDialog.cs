using System.Windows;
using System.Windows.Controls;
using Gokko.Core;
using Microsoft.Win32;
using Recorder.Core;

namespace Gokko.UI;

/// <summary>ランダムBGM用の曲のリストの編集。曲の追加・削除はその場で保存。</summary>
public sealed class BgmListDialog : Window
{
    private readonly CueStore _store;
    private readonly ComboBox _names = new();
    private readonly TextBox _newName = new() { MaxLength = CueStore.MaxNameLength };
    private readonly ListBox _files = new() { Height = 240, SelectionMode = SelectionMode.Extended, AllowDrop = true };
    private readonly TextBlock _count = new() { FontSize = 11, Opacity = 0.75, Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
    private BgmList _list = new();
    private bool _loading;

    /// <summary>閉じたときに選んでいたリスト（なければ空）。</summary>
    public string CurrentName => _names.SelectedItem as string ?? "";

    public BgmListDialog(CueStore store, string initial)
    {
        _store = store;
        Title = Loc.Get("g.bgm.title");
        Width = 480;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        ThemeManager.Attach(this);

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(Line(_names, MakeButton("g.bgm.delete", DeleteList)));
        var create = Line(_newName, MakeButton("g.bgm.create", CreateList));
        create.Margin = new Thickness(0, 6, 0, 10);
        _newName.ToolTip = Loc.Get("g.bgm.name.tip");
        root.Children.Add(create);
        _files.ToolTip = Loc.Get("g.bgm.files.tip");
        root.Children.Add(_files);
        root.Children.Add(_count);
        root.Children.Add(_error);
        var buttons = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = false };
        var add = MakeButton("g.bgm.add", AddFiles);
        add.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(add);
        buttons.Children.Add(MakeButton("g.bgm.remove", RemoveFiles));
        var close = new Button { Content = Loc.Get("g.bgm.close"), IsCancel = true, MinWidth = 80 };
        DockPanel.SetDock(close, Dock.Right);
        buttons.Children.Add(close);
        root.Children.Add(buttons);
        Content = root;

        _names.SelectionChanged += (_, _) => { if (!_loading) LoadSelected(); };
        _files.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && CurrentName.Length > 0 ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        _files.Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) Add(f); };
        FillNames(initial);
    }

    private static Button MakeButton(string key, Action click)
    {
        var b = new Button { Content = Loc.Get(key), Padding = new Thickness(10, 3, 10, 3) };
        b.Click += (_, _) => click();
        return b;
    }

    private static DockPanel Line(FrameworkElement main, Button button)
    {
        var p = new DockPanel();
        button.Margin = new Thickness(6, 0, 0, 0);
        button.MinWidth = 90;
        DockPanel.SetDock(button, Dock.Right);
        p.Children.Add(button);
        p.Children.Add(main);
        return p;
    }

    private void FillNames(string select)
    {
        _loading = true;
        _names.Items.Clear();
        foreach (var n in _store.ListNames()) _names.Items.Add(n);
        _names.SelectedItem = _names.Items.Contains(select) ? select : null;
        if (_names.SelectedIndex < 0 && _names.Items.Count > 0) _names.SelectedIndex = 0;
        _loading = false;
        LoadSelected();
    }

    private void LoadSelected()
    {
        HideError();
        _list = new BgmList();
        if (CurrentName.Length > 0)
        {
            var l = _store.LoadList(CurrentName, out var err);
            if (l != null) _list = l;
            else ShowError(Loc.Get("g.bgm.err.load", err));
        }
        ShowFiles();
    }

    private void ShowFiles()
    {
        _files.Items.Clear();
        foreach (var f in _list.Files) _files.Items.Add(new ListBoxItem { Content = System.IO.Path.GetFileName(f), ToolTip = f, Tag = f });
        _count.Text = CurrentName.Length > 0 ? Loc.Get("g.bgm.count", _list.Files.Count) : Loc.Get("g.bgm.none");
    }

    private void CreateList()
    {
        HideError();
        var name = CueStore.CleanName(_newName.Text);
        if (name.Length == 0) { ShowError(Loc.Get("g.bgm.err.noname")); return; }
        try
        {
            if (_store.ListExists(name)) { ShowError(Loc.Get("g.bgm.err.exists")); return; }
            _store.SaveList(name, new BgmList());
        }
        catch (Exception ex) { ShowError(Loc.Get("g.bgm.err.save", ex.Message)); return; }
        _newName.Text = "";
        FillNames(name);
    }

    private void DeleteList()
    {
        var name = CurrentName;
        if (name.Length == 0 || !GokkoConfirm.Ask(this, Loc.Get("g.bgm.confirm.delete", name))) return;
        try { _store.DeleteList(name); }
        catch (Exception ex) { ShowError(Loc.Get("g.bgm.err.save", ex.Message)); return; }
        FillNames("");
    }

    private void AddFiles()
    {
        if (CurrentName.Length == 0) { ShowError(Loc.Get("g.bgm.none")); return; }
        var dlg = new OpenFileDialog { Title = Loc.Get("g.cue.pick"), Filter = Loc.Get("g.dlg.filter"), Multiselect = true };
        if (dlg.ShowDialog(this) == true) Add(dlg.FileNames);
    }

    private void Add(IEnumerable<string> files)
    {
        if (CurrentName.Length == 0) return;
        _list.Files.AddRange(files.Where(File.Exists));
        Save();
    }

    private void RemoveFiles()
    {
        var selected = _files.SelectedItems.OfType<ListBoxItem>().Select(i => (string)i.Tag).ToHashSet();
        if (selected.Count == 0) return;
        _list.Files.RemoveAll(selected.Contains);
        Save();
    }

    private void Save()
    {
        HideError();
        try { _store.SaveList(CurrentName, _list.Normalize()); }
        catch (Exception ex) { ShowError(Loc.Get("g.bgm.err.save", ex.Message)); }
        ShowFiles();
    }

    private void ShowError(string text)
    {
        _error.Text = text;
        _error.Foreground = CueText.Error;
        _error.Visibility = Visibility.Visible;
    }

    private void HideError() => _error.Visibility = Visibility.Collapsed;
}
