using System.Windows;
using System.Windows.Controls;
using Recorder.Core;

namespace Gokko.UI;

/// <summary>テーマ色の「はい／いいえ」の確認（既定は「いいえ」）。</summary>
public static class GokkoConfirm
{
    public static bool Ask(Window? owner, string text)
    {
        var w = new Window
        {
            Title = Loc.Get("g.title"),
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            Owner = owner,
        };
        ThemeManager.Attach(w);
        var yes = new Button { Content = Loc.Get("g.yes"), MinWidth = 80, Margin = new Thickness(0, 0, 8, 0) };
        var no = new Button { Content = Loc.Get("g.no"), MinWidth = 80, IsDefault = true, IsCancel = true };
        yes.Click += (_, _) => w.DialogResult = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(yes);
        buttons.Children.Add(no);
        var p = new StackPanel { Margin = new Thickness(18) };
        p.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 360, MinWidth = 240 });
        p.Children.Add(buttons);
        w.Content = p;
        return w.ShowDialog() == true;
    }
}
