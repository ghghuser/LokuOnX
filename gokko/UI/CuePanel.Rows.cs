using System.Windows;
using System.Windows.Controls;
using Gokko.Core;
using Microsoft.Win32;
using Recorder.Core;

namespace Gokko.UI;

/// <summary>キューシートの行の一覧と、追加・並べ替え・編集・削除。</summary>
public sealed partial class CuePanel
{
    private readonly StackPanel _list = new();
    private readonly TextBlock _emptyText = new() { TextWrapping = TextWrapping.Wrap, Opacity = 0.6, Margin = new Thickness(8, 24, 8, 0), TextAlignment = TextAlignment.Center };
    private readonly List<CueRowView> _views = new();
    private string? _selectedId;
    private ScrollViewer? _scroll;
    private ReorderDrag? _drag;

    private UIElement BuildList()
    {
        _emptyText.Text = Loc.Get("g.cue.empty");
        var content = new StackPanel();
        content.Children.Add(_emptyText);
        content.Children.Add(_list);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content, AllowDrop = true, Background = System.Windows.Media.Brushes.Transparent, Margin = new Thickness(0, 8, 0, 8) };
        _scroll = scroll;
        // 行のドラッグで並べ替え（持ち上げた行が薄くなり、入る場所に線が出る）
        _drag = new ReorderDrag(_list, "Gokko4DJ.CueReorder", () => _views.Cast<FrameworkElement>().ToList(), () => _scroll);
        scroll.DragOver += (_, e) =>
        {
            if (_drag.Over(e)) return;
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        scroll.DragLeave += (_, _) => _drag.Hide();
        scroll.Drop += (_, e) =>
        {
            e.Handled = true;
            if (_drag.TryDrop(e, out var id, out var at)) { if (id is string rowId) MoveRowTo(rowId, at); }
            else if (e.Data.GetData(DataFormats.FileDrop) is string[] files) AddFiles(files);
        };
        return scroll;
    }

    private UIElement BuildRowButtons()
    {
        var p = new WrapPanel();
        void Add(string key, string tipKey, Action action)
        {
            var b = Command(key, tipKey, action);
            b.Margin = new Thickness(0, 0, 5, 5);
            p.Children.Add(b);
        }
        Add("g.cue.add.sound", "g.cue.add.sound.tip", PickFiles);
        Add("g.cue.add.random", "g.cue.add.random.tip", () => AddRow(CueKind.Random));
        Add("g.cue.add.memo", "g.cue.add.memo.tip", () => AddRow(CueKind.Memo));
        Add("g.cue.up", "g.cue.up.tip", () => Move(-1));
        Add("g.cue.down", "g.cue.down.tip", () => Move(1));
        Add("g.cue.edit", "g.cue.edit.tip", () => Edit(_selectedId));
        Add("g.cue.delete", "g.cue.delete.tip", Delete);
        Add("g.cue.lists", "g.cue.lists.tip", EditLists);
        return p;
    }

    private void RebuildRows()
    {
        _list.Children.Clear();
        _views.Clear();
        for (var i = 0; i < _sheet.Rows.Count; i++)
        {
            var v = new CueRowView(_sheet.Rows[i], i + 1);
            v.Selected += x => Select(x.RowId);
            v.EditRequested += x => Edit(x.RowId);
            v.PlayClicked += x => { Select(x.RowId); _engine.PlayRow(x.RowId, DateTime.Now); Refresh(); };
            var menu = new ContextMenu();
            var edit = new MenuItem { Header = Loc.Get("g.cue.edit") };
            edit.Click += (_, _) => Edit(v.RowId);
            var copy = new MenuItem { Header = Loc.Get("g.cue.copy") };
            copy.Click += (_, _) => Duplicate(v.RowId);
            var del = new MenuItem { Header = Loc.Get("g.cue.delete") };
            del.Click += (_, _) => { Select(v.RowId); Delete(); };
            menu.Items.Add(edit);
            menu.Items.Add(copy);
            menu.Items.Add(del);
            v.ContextMenu = menu;
            v.ContextMenuOpening += (_, _) => Select(v.RowId);
            v.SetSelected(v.RowId == _selectedId);
            _drag?.Arm(v, () => _sheet.Find(v.RowId) is { } r ? new ReorderDrag.Pick(r.Id, CueText.Title(r), new FrameworkElement[] { v }) : null);
            _views.Add(v);
            _list.Children.Add(v);
        }
        _emptyText.Visibility = _sheet.Rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Refresh();
    }

    private void Select(string id)
    {
        _selectedId = id;
        foreach (var v in _views) v.SetSelected(v.RowId == id);
    }

    /// <summary>行を変えたあと: 控えを保存して描き直す。</summary>
    private void Changed()
    {
        SaveWorking();
        RebuildRows();
        ShowDirty();
    }

    private void SaveWorking()
    {
        try { _store.SaveWorking(_sheet); }
        catch (Exception ex) { Status?.Invoke(Loc.Get("g.cue.err.save", ex.Message)); }
    }

    /// <summary>追加する位置: 選んでいる行の下（選んでいなければ末尾）。</summary>
    private int InsertAt()
    {
        var i = _sheet.IndexOf(_selectedId);
        return i < 0 ? _sheet.Rows.Count : i + 1;
    }

    private bool Full()
    {
        if (_sheet.Rows.Count < CueSheet.MaxRows) return false;
        Status?.Invoke(Loc.Get("g.cue.err.full", CueSheet.MaxRows));
        return true;
    }

    private void PickFiles()
    {
        var dlg = new OpenFileDialog { Title = Loc.Get("g.cue.pick"), Filter = Loc.Get("g.dlg.filter"), Multiselect = true, InitialDirectory = SeFolder.Initial("") };
        if (dlg.ShowDialog(Window.GetWindow(this)) == true) AddFiles(dlg.FileNames);
    }

    private void AddFiles(IEnumerable<string> files)
    {
        var at = InsertAt();
        var added = false;
        foreach (var f in files.Where(File.Exists))
        {
            if (Full()) break;
            var row = new CueRow { Kind = CueKind.Sound, FilePath = f }.Normalize();
            _sheet.Rows.Insert(at++, row);
            _selectedId = row.Id;
            added = true;
        }
        if (added) Changed();
    }

    private void AddRow(CueKind kind)
    {
        if (Full()) return;
        var dlg = new CueRowDialog(new CueRow { Kind = kind }, _store) { Owner = Window.GetWindow(this) };
        var ok = dlg.ShowDialog() == true;
        _engine.ReloadLists();
        if (!ok || dlg.Result == null) return;
        _sheet.Rows.Insert(InsertAt(), dlg.Result);
        _selectedId = dlg.Result.Id;
        Changed();
    }

    private void Edit(string? id)
    {
        var row = _sheet.Find(id);
        if (row == null) return;
        var dlg = new CueRowDialog(row, _store) { Owner = Window.GetWindow(this) };
        var ok = dlg.ShowDialog() == true;
        _engine.ReloadLists();
        var i = _sheet.IndexOf(row.Id);
        if (!ok || dlg.Result == null || i < 0) return;
        _sheet.Rows[i] = dlg.Result;
        Changed();
    }

    private void Duplicate(string id)
    {
        var i = _sheet.IndexOf(id);
        if (i < 0 || Full()) return;
        var copy = _sheet.Rows[i] with { Id = Guid.NewGuid().ToString("N") };
        _sheet.Rows.Insert(i + 1, copy);
        _selectedId = copy.Id;
        Changed();
    }

    private void Move(int delta)
    {
        var i = _sheet.IndexOf(_selectedId);
        var j = i + delta;
        if (i < 0 || j < 0 || j >= _sheet.Rows.Count) return;
        (_sheet.Rows[i], _sheet.Rows[j]) = (_sheet.Rows[j], _sheet.Rows[i]);
        Changed();
    }

    /// <summary>ドラッグした行を at（いまの並びでの、その行の前。末尾なら行数）へ移す。</summary>
    private void MoveRowTo(string id, int at)
    {
        var from = _sheet.IndexOf(id);
        if (from < 0) return;
        if (at > from) at--;   // 自分より後ろへ入れるときは、自分が抜けるぶん詰める
        at = Math.Clamp(at, 0, _sheet.Rows.Count - 1);
        if (at == from) { Select(id); return; }
        var row = _sheet.Rows[from];
        _sheet.Rows.RemoveAt(from);
        _sheet.Rows.Insert(at, row);
        _selectedId = id;
        Changed();
    }

    private void Delete()
    {
        var i = _sheet.IndexOf(_selectedId);
        if (i < 0) return;
        if (!GokkoConfirm.Ask(Window.GetWindow(this), Loc.Get("g.cue.confirm.delrow", i + 1, CueText.Title(_sheet.Rows[i])))) return;
        i = _sheet.IndexOf(_selectedId);
        if (i < 0) return;
        _sheet.Rows.RemoveAt(i);
        _selectedId = _sheet.Rows.Count > 0 ? _sheet.Rows[Math.Min(i, _sheet.Rows.Count - 1)].Id : null;
        Changed();
    }

    private void EditLists()
    {
        new BgmListDialog(_store, "") { Owner = Window.GetWindow(this) }.ShowDialog();
        _engine.ReloadLists();
    }

    /// <summary>画面の色を変えたあとの描き直し。</summary>
    public void ApplyTheme()
    {
        RebuildRows();
        ShowDirty();
    }
}
