using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace WordGlance;

internal sealed class ResultWindow : Window
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(6) };
    public ResultWindow(string original, string detail, bool found, bool ocr = false, Action? translate = null, int seconds = 6)
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Width = ocr ? 410 : 330;
        timer.Interval = TimeSpan.FromSeconds(ocr ? Math.Max(seconds, 10) : seconds);
        SizeToContent = SizeToContent.Height;
        Focusable = false;
        FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = original.Length > 700 ? original[..700] + "…" : original, FontSize = ocr ? 17 : 20, FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(20, 52, 71)), TextWrapping = TextWrapping.Wrap,
            MaxHeight = ocr ? 180 : 85, TextTrimming = TextTrimming.CharacterEllipsis
        });
        var definition = new TextBlock
        {
            Text = detail, FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0),
            Foreground = found ? new SolidColorBrush(Color.FromRgb(25, 101, 88)) : Brushes.DimGray
        };
        panel.Children.Add(new ScrollViewer { Content = definition, MaxHeight = ocr ? 240 : 180,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        Button MakeButton(string label) => new() { Content = label, Focusable = false, Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 6, 0) };
        if (found)
        {
            var copy = MakeButton("复制释义");
            copy.Click += (_, _) => { try { Clipboard.SetText(detail); copy.Content = "已复制"; } catch (Exception) { copy.Content = "复制失败"; } };
            actions.Children.Add(copy);
        }
        if (translate is not null)
        {
            timer.Interval = TimeSpan.FromSeconds(Math.Max(timer.Interval.TotalSeconds, 15));
            var button = MakeButton("在线翻译原文");
            button.Click += (_, _) => { Close(); translate(); };
            actions.Children.Add(button);
        }
        var close = MakeButton("关闭"); close.Click += (_, _) => Close(); actions.Children.Add(close);
        panel.Children.Add(actions);
        MouseEnter += (_, _) => timer.Stop();
        MouseLeave += (_, _) => timer.Start();
        Content = new Border
        {
            CornerRadius = new CornerRadius(10), Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(183, 205, 210)), BorderThickness = new Thickness(1),
            Padding = new Thickness(16), Child = panel
        };
        timer.Tick += (_, _) => Close();
        Closed += (_, _) => timer.Stop();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW: even clicking the popup does not focus it.
        NativeMethods.SetWindowLong(hwnd, -20, NativeMethods.GetWindowLong(hwnd, -20) | 0x08000000 | 0x80);
    }

    public void ShowNear(NativeMethods.POINT cursor)
    {
        Show();
        var hwnd = new WindowInteropHelper(this).Handle;
        var monitor = NativeMethods.MonitorFromPoint(cursor, 2);
        var info = new NativeMethods.MONITORINFO { Size = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            // Move to target monitor first so WPF receives any DPI change before measuring.
            NativeMethods.SetWindowPos(hwnd, new IntPtr(-1), cursor.X, cursor.Y, 0, 0, 0x0011);
            UpdateLayout();
            if (NativeMethods.GetWindowRect(hwnd, out var rect))
            {
                int w = rect.Right - rect.Left, h = rect.Bottom - rect.Top;
                int x = Math.Clamp(cursor.X + 14, info.Work.Left, Math.Max(info.Work.Left, info.Work.Right - w));
                int y = cursor.Y + 20;
                if (y + h > info.Work.Bottom) y = cursor.Y - h - 12;
                y = Math.Clamp(y, info.Work.Top, Math.Max(info.Work.Top, info.Work.Bottom - h));
                NativeMethods.SetWindowPos(hwnd, new IntPtr(-1), x, y, 0, 0, 0x0011);
            }
        }
        timer.Start();
    }
}
