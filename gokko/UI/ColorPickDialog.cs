using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Gokko.Core;
using Recorder.Core;

namespace Gokko.UI;

/// <summary>色を自由に選ぶウィンドウ（赤・緑・青のつまみ、または #RRGGBB の入力）。</summary>
public sealed class ColorPickDialog : Window
{
    private readonly Slider[] _s = { Slider(), Slider(), Slider() };
    private readonly TextBox _hex = new() { Width = 100, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Border _preview = new() { Height = 36, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 4, 0, 10) };
    private readonly TextBlock _error = new() { Foreground = CueText.Error, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
    private bool _busy;

    /// <summary>選んだ色の番号（<see cref="PadColor.Custom"/> の形）。</summary>
    public int Result { get; private set; }

    private static Slider Slider() => new() { Minimum = 0, Maximum = 255, SmallChange = 1, LargeChange = 16, Width = 230, VerticalAlignment = VerticalAlignment.Center };

    public ColorPickDialog(int initial)
    {
        Title = Loc.Get("g.color.title");
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ThemeManager.Attach(this);

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(_preview);
        var names = new[] { "g.color.r", "g.color.g", "g.color.b" };
        for (var i = 0; i < 3; i++)
        {
            var line = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var label = new TextBlock { Text = Loc.Get(names[i]), Width = 24, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(label, Dock.Left);
            line.Children.Add(label);
            line.Children.Add(_s[i]);
            root.Children.Add(line);
            _s[i].ValueChanged += (_, _) => FromSliders();
        }
        var hexLine = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var hexLabel = new TextBlock { Text = Loc.Get("g.color.hex"), Width = 24, VerticalAlignment = VerticalAlignment.Center };
        hexLine.Children.Add(hexLabel);
        hexLine.Children.Add(_hex);
        root.Children.Add(hexLine);
        root.Children.Add(_error);
        _hex.TextChanged += (_, _) => FromHex();

        var ok = new Button { Content = Loc.Get("g.dlg.ok"), IsDefault = true, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = Loc.Get("g.dlg.cancel"), IsCancel = true, MinWidth = 80 };
        ok.Click += (_, _) => DialogResult = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        root.Children.Add(buttons);
        Content = root;
        Set(PadColor.IsCustom(initial) ? initial : PadColor.Custom(58, 123, 213));
    }

    private void Set(int color)
    {
        _busy = true;
        PadColor.Rgb(color, out var r, out var g, out var b);
        _s[0].Value = r;
        _s[1].Value = g;
        _s[2].Value = b;
        _hex.Text = PadColor.Hex(color);
        Show(color);
        _busy = false;
    }

    private void Show(int color)
    {
        Result = color;
        PadColor.Rgb(color, out var r, out var g, out var b);
        var br = new SolidColorBrush(Color.FromRgb(r, g, b));
        br.Freeze();
        _preview.Background = br;
        _error.Visibility = Visibility.Collapsed;
    }

    private void FromSliders()
    {
        if (_busy) return;
        _busy = true;
        var c = PadColor.Custom((byte)_s[0].Value, (byte)_s[1].Value, (byte)_s[2].Value);
        _hex.Text = PadColor.Hex(c);
        Show(c);
        _busy = false;
    }

    private void FromHex()
    {
        if (_busy) return;
        if (!PadColor.TryParseHex(_hex.Text, out var c))
        {
            _error.Text = Loc.Get("g.color.err");
            _error.Visibility = Visibility.Visible;
            return;
        }
        _busy = true;
        PadColor.Rgb(c, out var r, out var g, out var b);
        _s[0].Value = r;
        _s[1].Value = g;
        _s[2].Value = b;
        Show(c);
        _busy = false;
    }
}

/// <summary>パレットの末尾に置く「自由な色」の四角。選ぶと <see cref="ColorPickDialog"/> を開く。</summary>
public sealed class CustomSwatch : Border
{
    public CustomSwatch(double size, double radius, Func<int> current, Action<int> picked, Window? owner)
    {
        Width = Height = size;
        CornerRadius = new CornerRadius(radius);
        BorderThickness = new Thickness(2);
        Cursor = System.Windows.Input.Cursors.Hand;
        ToolTip = Loc.Get("g.color.custom");
        Margin = new Thickness(0, 0, 5, 0);
        Child = new TextBlock { Text = "🎨", FontSize = size * 0.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        SetResourceReference(BackgroundProperty, "CtrlBg");
        MouseLeftButtonUp += (_, _) =>
        {
            var dlg = new ColorPickDialog(current()) { Owner = owner ?? Window.GetWindow(this) };
            if (dlg.ShowDialog() == true) picked(dlg.Result);
        };
    }

    /// <summary>いまの色が自由な色なら、その色で塗る。</summary>
    public void Show(int color, Brush selectedBorder)
    {
        if (PadColor.IsCustom(color))
        {
            Background = PadBrushes.Fill(color);
            ((TextBlock)Child).Text = "";
            BorderBrush = selectedBorder;
        }
        else
        {
            SetResourceReference(BackgroundProperty, "CtrlBg");
            ((TextBlock)Child).Text = "🎨";
            BorderBrush = Brushes.Transparent;
        }
    }
}
