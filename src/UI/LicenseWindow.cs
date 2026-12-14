using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Recorder.Core;

namespace Recorder.UI;

/// <summary>ライセンス全文（exe に埋め込んだ LICENSE）をアプリ内で表示する窓。GitHub のリポジトリを非公開にしても読める。</summary>
public sealed class LicenseWindow : Window
{
    public LicenseWindow(Window? owner)
    {
        Title = Loc.Get("about.licenselink");
        Width = 640;
        Height = 560;
        FontFamily = new System.Windows.Media.FontFamily("Yu Gothic UI, Meiryo UI");
        FontSize = 13;
        ShowInTaskbar = false;
        WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        if (owner != null && owner.IsVisible) Owner = owner;
        SetResourceReference(BackgroundProperty, "WindowBg");
        SetResourceReference(ForegroundProperty, "WindowFg");

        var box = new TextBox { Text = Read(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(14, 14, 14, 8) };
        var close = new Button { Content = Loc.Get("confirm.ok"), IsCancel = true, IsDefault = true, Width = 90, Padding = new Thickness(0, 5, 0, 5), Margin = new Thickness(14, 0, 14, 14), HorizontalAlignment = HorizontalAlignment.Right };
        var root = new DockPanel();
        DockPanel.SetDock(close, Dock.Bottom);
        root.Children.Add(close);
        root.Children.Add(box);
        Content = root;
    }

    private static string Read()
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("LICENSE.txt");
            if (s == null) return Loc.Get("license.missing");
            using var r = new StreamReader(s);
            return r.ReadToEnd();
        }
        catch (Exception) { return Loc.Get("license.missing"); }
    }
}
