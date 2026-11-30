using System.Windows;
using System.Windows.Controls;
using Gokko.Core;
using Recorder.Core;

namespace Gokko.UI;

/// <summary>
/// キューシートのプロファイル欄。切り替えはプルダウンで選んだときだけ（名前の欄への入力では切り替えない）。
/// 変更があるときは黄色の知らせ、切り替え・別名への上書きは確認。
/// </summary>
public sealed partial class CuePanel
{
    private readonly ComboBox _profiles = new();
    private readonly TextBlock _none = new() { IsHitTestVisible = false, Opacity = 0.5, Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _profileName = new() { MaxLength = CueStore.MaxNameLength };
    private readonly TextBlock _profileMessage = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0), Visibility = Visibility.Collapsed };
    private string _savedText = "";   // 保存されている内容（変更の有無の比較用）
    private bool _loadingProfiles;

    private string Current => _settings.CueProfile;

    private UIElement BuildProfile()
    {
        _none.Text = Loc.Get("g.cue.profile.none");
        var name = Current;
        if (name.Length > 0)
        {
            CueSheet? saved = null;
            if (CueStore.CleanName(name) == name) saved = _store.LoadSheet(name, out _);
            if (saved != null) _savedText = CueStore.Serialize(saved);
            else _settings.CueProfile = "";
        }

        var combo = new Grid();
        combo.Children.Add(_profiles);
        combo.Children.Add(_none);
        var first = new DockPanel();
        var create = Command("g.cue.profile.new", "g.cue.profile.new.tip", NewProfile);
        create.Margin = new Thickness(5, 0, 0, 0);
        DockPanel.SetDock(create, Dock.Right);
        first.Children.Add(create);
        first.Children.Add(combo);

        var second = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
        var delete = Command("g.cue.profile.delete", "g.cue.profile.delete.tip", DeleteProfile);
        delete.Margin = new Thickness(5, 0, 0, 0);
        DockPanel.SetDock(delete, Dock.Right);
        second.Children.Add(delete);
        var save = Command("g.cue.profile.save", "g.cue.profile.save.tip", SaveProfile);
        save.Margin = new Thickness(5, 0, 0, 0);
        DockPanel.SetDock(save, Dock.Right);
        second.Children.Add(save);
        _profileName.ToolTip = Loc.Get("g.cue.profile.name.tip");
        _profileName.TextChanged += (_, _) => ShowDirty();
        second.Children.Add(_profileName);

        FillProfiles();
        _profileName.Text = Current;
        _profiles.DropDownOpened += (_, _) => FillProfiles();
        _profiles.SelectionChanged += (_, _) => { if (!_loadingProfiles && _profiles.SelectedItem is string s && s != Current) SwitchProfile(s); };

        var p = new StackPanel();
        p.Children.Add(first);
        p.Children.Add(second);
        p.Children.Add(_profileMessage);
        return p;
    }

    private void FillProfiles()
    {
        _loadingProfiles = true;
        var names = _store.SheetNames();
        _profiles.Items.Clear();
        foreach (var n in names) _profiles.Items.Add(n);
        _profiles.SelectedItem = names.Contains(Current) ? Current : null;
        _none.Visibility = _profiles.SelectedItem == null ? Visibility.Visible : Visibility.Collapsed;
        _loadingProfiles = false;
    }

    private bool Dirty => Current.Length > 0 ? CueStore.Serialize(_sheet) != _savedText : _sheet.Rows.Count > 0;

    private void ShowDirty()
    {
        if (!Dirty) { _profileMessage.Visibility = Visibility.Collapsed; return; }
        Message(Loc.Get("g.cue.profile.dirty"), CueText.Warn);
    }

    private void Message(string text, System.Windows.Media.Brush brush)
    {
        _profileMessage.Text = text;
        _profileMessage.Foreground = brush;
        _profileMessage.Visibility = Visibility.Visible;
    }

    private bool MayDiscard() => !Dirty || GokkoConfirm.Ask(Window.GetWindow(this), Loc.Get("g.cue.confirm.discard"));

    /// <summary>行を丸ごと差し替える（進行は止まる）。</summary>
    private void Replace(CueSheet sheet, string profile, string savedText)
    {
        _sheet = sheet;
        _engine.Sheet = sheet;
        _settings.CueProfile = profile;
        _savedText = savedText;
        _selectedId = null;
        _saveSettings();
        _profileName.Text = profile;
        FillProfiles();
        Changed();
    }

    private void SwitchProfile(string name)
    {
        if (!MayDiscard()) { FillProfiles(); return; }
        var sheet = _store.LoadSheet(name, out var error);
        if (sheet == null)
        {
            FillProfiles();
            Message(Loc.Get("g.cue.profile.err.load", error), CueText.Error);
            return;
        }
        Replace(sheet, name, CueStore.Serialize(sheet));
    }

    private void NewProfile()
    {
        if (!MayDiscard()) return;
        Replace(new CueSheet(), "", "");
    }

    private void SaveProfile()
    {
        var name = CueStore.CleanName(_profileName.Text);
        if (name.Length == 0) { Message(Loc.Get("g.cue.profile.err.noname"), CueText.Error); return; }
        try
        {
            var other = !string.Equals(name, Current, StringComparison.OrdinalIgnoreCase);
            if (other && _store.SheetExists(name) && !GokkoConfirm.Ask(Window.GetWindow(this), Loc.Get("g.cue.confirm.overwrite", name))) return;
            _store.SaveSheet(name, _sheet);
        }
        catch (Exception ex) { Message(Loc.Get("g.cue.err.save", ex.Message), CueText.Error); return; }
        _settings.CueProfile = name;
        _savedText = CueStore.Serialize(_sheet);
        _saveSettings();
        _profileName.Text = name;
        FillProfiles();
        ShowDirty();
        Status?.Invoke(Loc.Get("g.cue.profile.saved", name));
    }

    private void DeleteProfile()
    {
        var name = Current;
        if (name.Length == 0) { Message(Loc.Get("g.cue.profile.err.none"), CueText.Error); return; }
        if (!GokkoConfirm.Ask(Window.GetWindow(this), Loc.Get("g.cue.confirm.delprofile", name))) return;
        try { _store.DeleteSheet(name); }
        catch (Exception ex) { Message(Loc.Get("g.cue.err.save", ex.Message), CueText.Error); return; }
        // 画面の行は残す（プロファイルなしになる）
        _settings.CueProfile = "";
        _savedText = "";
        _saveSettings();
        _profileName.Text = "";
        FillProfiles();
        ShowDirty();
    }
}
