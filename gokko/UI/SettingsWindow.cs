using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Recorder.Core;

namespace Gokko.UI;

/// <summary>設定・情報。タブ＝詳細設定（テーマ・アプリのフォルダ）／バージョン情報。LokuOnX の設定ウィンドウと同じ並び。</summary>
public sealed class SettingsWindow : Window
{
    private const string Repo = "https://github.com/ghghuser/LokuOnX";

    public SettingsWindow(string theme, Action<string> themeChanged)
    {
        Title = Loc.Get("g.settings.title");
        Width = 520;
        Height = 540;
        MinWidth = 440;
        MinHeight = 380;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        ThemeManager.Attach(this);

        var tabs = new TabControl { Margin = new Thickness(14, 12, 14, 0) };
        tabs.Items.Add(new TabItem { Header = Loc.Get("g.settings.tab.advanced"), Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = BuildAdvanced(theme, themeChanged) } });
        tabs.Items.Add(new TabItem { Header = Loc.Get("g.settings.tab.about"), Content = BuildAbout() });

        var ok = new Button { Content = Loc.Get("g.dlg.ok"), IsDefault = true, IsCancel = true, MinWidth = 90, Margin = new Thickness(14, 10, 14, 14), HorizontalAlignment = HorizontalAlignment.Right };
        var root = new DockPanel();
        DockPanel.SetDock(ok, Dock.Bottom);
        root.Children.Add(ok);
        root.Children.Add(tabs);
        Content = root;
    }

    private static UIElement BuildAdvanced(string theme, Action<string> themeChanged)
    {
        var stack = new StackPanel { Margin = new Thickness(4, 0, 10, 8) };

        stack.Children.Add(Section("g.settings.section.display"));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = Loc.Get("g.settings.theme"), Width = 90, VerticalAlignment = VerticalAlignment.Center });
        var combo = new ComboBox { Width = 220 };
        foreach (var k in new[] { "g.about.theme.auto", "g.about.theme.light", "g.about.theme.dark" }) combo.Items.Add(Loc.Get(k));
        combo.SelectedIndex = theme == "light" ? 1 : theme == "dark" ? 2 : 0;
        combo.SelectionChanged += (_, _) => themeChanged(combo.SelectedIndex == 1 ? "light" : combo.SelectedIndex == 2 ? "dark" : "auto");
        row.Children.Add(combo);
        stack.Children.Add(Body(row));

        // 一番下: アプリのあるフォルダ（gokko.ini・パッド設定・CueSheets などがある場所）
        stack.Children.Add(Section("g.settings.section.folder"));
        var folder = new Button { Content = Loc.Get("g.about.folder"), HorizontalAlignment = HorizontalAlignment.Left };
        folder.Click += (_, _) => Open(AppContext.BaseDirectory);
        stack.Children.Add(Body(folder));
        return stack;
    }

    private static TextBlock Section(string key) => new() { Text = Loc.Get(key), Style = (Style)Application.Current.FindResource("SectionTitle") };

    private static Border Body(UIElement child) => new() { Style = (Style)Application.Current.FindResource("SectionBody"), Child = child };

    private UIElement BuildAbout()
    {
        var root = new StackPanel { Margin = new Thickness(20, 16, 20, 16), VerticalAlignment = VerticalAlignment.Center };
        try
        {
            root.Children.Add(new Image
            {
                Source = new BitmapImage(new Uri("pack://application:,,,/gokko-icon.png")),
                Width = 96, Height = 96, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8),
            });
        }
        catch (Exception) { /* 画像が無くても表示する */ }
        root.Children.Add(new TextBlock { Text = "Gokko4DJ", FontSize = 24, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center });
        root.Children.Add(new TextBlock { Text = AppInfo.DisplayVersion, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 12) });
        root.Children.Add(new TextBlock { Text = Loc.Get("g.about.desc"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 12) });
        root.Children.Add(new TextBlock { Text = Loc.Get("g.about.license"), TextWrapping = TextWrapping.Wrap, Opacity = 0.8, FontSize = 12, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 14) });

        // GitHub のリポジトリは非公開にすると開けないので、ライセンス全文はアプリ内の窓で読めるようにする
        var links = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var license = new Button { Content = Loc.Get("g.about.licenselink"), Margin = new Thickness(4) };
        license.Click += (_, _) => new LicenseWindow { Owner = this }.ShowDialog();
        links.Children.Add(license);
        var github = new Button { Content = Loc.Get("g.about.github"), Margin = new Thickness(4) };
        github.Click += (_, _) => Open(Repo);
        links.Children.Add(github);
        root.Children.Add(links);
        return root;
    }

    private static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception) { /* 開けなくても何もしない */ }
    }
}

/// <summary>ライセンス全文（exe に埋め込んだ LICENSE）をアプリ内で表示する窓。</summary>
public sealed class LicenseWindow : Window
{
    public LicenseWindow()
    {
        Title = Loc.Get("g.about.licenselink");
        Width = 640;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        ThemeManager.Attach(this);
        var box = new TextBox { Text = Read(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(14, 14, 14, 8) };
        var close = new Button { Content = Loc.Get("g.bgm.close"), IsCancel = true, IsDefault = true, MinWidth = 90, Margin = new Thickness(14, 0, 14, 14), HorizontalAlignment = HorizontalAlignment.Right };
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
            if (s == null) return Loc.Get("g.license.missing");
            using var r = new StreamReader(s);
            return r.ReadToEnd();
        }
        catch (Exception) { return Loc.Get("g.license.missing"); }
    }
}
