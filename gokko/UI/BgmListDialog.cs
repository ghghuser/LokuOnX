using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Gokko.Core;
using Microsoft.Win32;
using Recorder.Core;

namespace Gokko.UI;

/// <summary>BGMリスト（曲の一覧）の編集。曲の追加・外す・並べ替えはその場で保存（Ctrl+Z で取り消し）。</summary>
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

    // 曲の追加・外すの取り消し（Ctrl+Z）とやり直し（Ctrl+Y）。リストの名前ごとに、直前の曲の並びを残す
    private readonly Stack<(string List, List<string> Files)> _undo = new();
    private readonly Stack<(string List, List<string> Files)> _redo = new();

    private readonly ReorderDrag _drag;
    private string[]? _keepSel;   // 複数選択の行を押した直後の選択（ドラッグに使う。動かさずに離したらその1行だけの選択にする）

    public BgmListDialog(CueStore store, string initial)
    {
        _store = store;
        _drag = new ReorderDrag(_files, "Gokko4DJ.BgmReorder", () => _files.Items.OfType<ListBoxItem>().ToList(), () => FindScroll(_files));
        PreviewKeyDown += (_, e) =>
        {
            if (e.OriginalSource is TextBox || Keyboard.Modifiers != ModifierKeys.Control) return;   // 文字の入力欄では、その欄の取り消しを優先
            if (e.Key == Key.Z) { Undo(_undo, _redo); e.Handled = true; }
            else if (e.Key == Key.Y) { Undo(_redo, _undo); e.Handled = true; }
        };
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
        var up = MakeButton("g.bgm.up", () => MoveSelected(-1));
        up.ToolTip = Loc.Get("g.bgm.up.tip");
        up.Margin = new Thickness(0, 0, 4, 0);
        var down = MakeButton("g.bgm.down", () => MoveSelected(1));
        down.ToolTip = Loc.Get("g.bgm.down.tip");
        down.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(up);
        buttons.Children.Add(down);
        buttons.Children.Add(MakeButton("g.bgm.remove", RemoveFiles));
        var close = new Button { Content = Loc.Get("g.bgm.close"), IsCancel = true, MinWidth = 80 };
        DockPanel.SetDock(close, Dock.Right);
        buttons.Children.Add(close);
        root.Children.Add(buttons);
        Content = root;

        _names.SelectionChanged += (_, _) => { if (!_loading) LoadSelected(); };
        _files.DragOver += (_, e) =>
        {
            if (_drag.Over(e)) return;
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && CurrentName.Length > 0 ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        _files.DragLeave += (_, _) => _drag.Hide();
        _files.Drop += (_, e) =>
        {
            if (_drag.TryDrop(e, out var moved, out var at)) { if (moved is string[] paths) MoveTo(paths, at); }
            else if (e.Data.GetData(DataFormats.FileDrop) is string[] f) Add(f);
        };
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
        foreach (var f in _list.Files) _files.Items.Add(MakeItem(f));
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
        Remember();
        _list.Files.AddRange(files.Where(File.Exists));
        Save();
    }

    /// <summary>1曲の行: 曲名＋右端の×。右クリックで「選んだ曲を外す／すべて選ぶ」。</summary>
    private ListBoxItem MakeItem(string file)
    {
        var item = new ListBoxItem { ToolTip = file, Tag = file, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var x = new Button { Content = "×", Padding = new Thickness(7, 0, 7, 0), Margin = new Thickness(8, 0, 0, 0), ToolTip = Loc.Get("g.bgm.item.remove.tip"), Focusable = false };
        x.Click += (_, e) =>
        {
            e.Handled = true;
            // 選択中の行の×なら、選択中の曲をまとめて外す。選択外の行の×ならその1曲だけ
            var targets = item.IsSelected && _files.SelectedItems.Count > 1
                ? _files.SelectedItems.OfType<ListBoxItem>().Select(i => (string)i.Tag).ToHashSet()
                : new HashSet<string> { file };
            Remove(targets);
        };
        var row = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(x, Dock.Right);
        row.Children.Add(x);
        row.Children.Add(new TextBlock { Text = System.IO.Path.GetFileName(file), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        item.Content = row;

        // ドラッグで並べ替え。複数選択の行を押したときは、選択を保ったまま（まとめて動かす）。動かさずに離したらその1行だけを選ぶ
        item.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (!item.IsSelected || _files.SelectedItems.Count < 2 || Keyboard.Modifiers != ModifierKeys.None || (e.OriginalSource is DependencyObject d && Up<Button>(d) != null)) { _keepSel = null; return; }
            _keepSel = SelectedInOrder();
            _files.Focus();
            e.Handled = true;
        };
        item.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((_, _) =>
        {
            if (_keepSel == null) return;
            _keepSel = null;
            foreach (var i in _files.Items.OfType<ListBoxItem>()) i.IsSelected = i == item;
        }), true);
        _drag.Arm(item, () =>
        {
            var paths = _keepSel ?? SelectedInOrder();
            _keepSel = null;
            if (paths.Length == 0) return null;
            var set = paths.ToHashSet();
            var name = System.IO.Path.GetFileName(paths[0]);
            return new ReorderDrag.Pick(paths, paths.Length == 1 ? name : Loc.Get("g.drag.many", name, paths.Length - 1),
                _files.Items.OfType<ListBoxItem>().Where(i => set.Contains((string)i.Tag)).Cast<FrameworkElement>().ToList());
        });

        var menu = new ContextMenu();
        var remove = new MenuItem { Header = Loc.Get("g.bgm.menu.remove") };
        remove.Click += (_, _) => RemoveFiles();
        var all = new MenuItem { Header = Loc.Get("g.bgm.menu.all") };
        all.Click += (_, _) => _files.SelectAll();
        menu.Items.Add(remove);
        menu.Items.Add(new Separator());
        menu.Items.Add(all);
        item.ContextMenu = menu;
        // 選択の外を右クリックしたときは、その行だけを選ぶ（選択中の行ならそのまま）
        item.PreviewMouseRightButtonDown += (_, _) => { if (!item.IsSelected) { _files.SelectedItems.Clear(); item.IsSelected = true; } };
        return item;
    }

    private void RemoveFiles() => Remove(_files.SelectedItems.OfType<ListBoxItem>().Select(i => (string)i.Tag).ToHashSet());

    private void Remove(HashSet<string> selected)
    {
        if (selected.Count == 0) return;
        var first = System.IO.Path.GetFileName(selected.First());
        var text = selected.Count == 1 ? Loc.Get("g.bgm.confirm.remove1", first) : Loc.Get("g.bgm.confirm.removeN", selected.Count);
        if (!GokkoConfirm.Ask(this, text)) return;
        Remember();
        _list.Files.RemoveAll(selected.Contains);
        Save();
    }

    private static T? Up<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null && d is not T) d = d is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D ? System.Windows.Media.VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as T;
    }

    /// <summary>選んでいる曲を、リストの並びの順で。</summary>
    private string[] SelectedInOrder() => _files.Items.OfType<ListBoxItem>().Where(i => i.IsSelected).Select(i => (string)i.Tag).ToArray();

    /// <summary>選んだ曲を1つ上／下へ（隣が選んだ曲ならまとめて動く）。端にいる曲は動かない。</summary>
    private void MoveSelected(int delta)
    {
        if (CurrentName.Length == 0) return;
        var sel = SelectedInOrder().ToHashSet();
        if (sel.Count == 0) return;
        var files = _list.Files.ToList();
        var order = delta < 0 ? Enumerable.Range(0, files.Count) : Enumerable.Range(0, files.Count).Reverse();
        var changed = false;
        foreach (var i in order)
        {
            var j = i + delta;
            if (j < 0 || j >= files.Count || !sel.Contains(files[i]) || sel.Contains(files[j])) continue;
            (files[i], files[j]) = (files[j], files[i]);
            changed = true;
        }
        if (changed) ApplyOrder(files, sel);
    }

    /// <summary>ドラッグした曲を at（いまの並びでの、その曲の前。末尾なら曲数）へ移す。</summary>
    private void MoveTo(string[] moved, int at)
    {
        if (CurrentName.Length == 0 || moved.Length == 0) return;
        var set = moved.ToHashSet();
        var files = _list.Files.ToList();
        var before = files.Take(at).Count(set.Contains);   // 移す曲が挿入位置より前にある数だけ位置が詰まる
        var rest = files.Where(f => !set.Contains(f)).ToList();
        rest.InsertRange(Math.Clamp(at - before, 0, rest.Count), files.Where(set.Contains));
        if (!rest.SequenceEqual(files)) ApplyOrder(rest, set);
    }

    private static ScrollViewer? FindScroll(DependencyObject d)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(d); i++)
        {
            var c = System.Windows.Media.VisualTreeHelper.GetChild(d, i);
            if (c is ScrollViewer sv) return sv;
            if (FindScroll(c) is { } r) return r;
        }
        return null;
    }

    private void ApplyOrder(List<string> files, HashSet<string> keepSelected)
    {
        Remember();
        _list.Files.Clear();
        _list.Files.AddRange(files);
        Save();
        foreach (var i in _files.Items.OfType<ListBoxItem>()) i.IsSelected = keepSelected.Contains((string)i.Tag);
    }

    /// <summary>変更の前の曲の並びを取り消し用に残す（やり直しは捨てる）。</summary>
    private void Remember()
    {
        _undo.Push((CurrentName, _list.Files.ToList()));
        _redo.Clear();
    }

    /// <summary>from の先頭の並びに戻す。いまの並びは to へ。別のリストの記録なら捨てる。</summary>
    private void Undo(Stack<(string List, List<string> Files)> from, Stack<(string List, List<string> Files)> to)
    {
        if (from.Count == 0) return;
        var (name, files) = from.Pop();
        if (name != CurrentName) { from.Clear(); to.Clear(); return; }
        to.Push((name, _list.Files.ToList()));
        _list.Files.Clear();
        _list.Files.AddRange(files);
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
