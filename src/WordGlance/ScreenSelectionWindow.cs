using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Drawing = System.Drawing;
using Imaging = System.Drawing.Imaging;

namespace WordGlance;

internal sealed record ScreenSelection(byte[] Png, NativeMethods.POINT Cursor);

/// <summary>Displays a frozen screenshot of the cursor's monitor. Selection chrome is never captured.</summary>
internal sealed class ScreenSelectionWindow : Window
{
    private readonly Grid surface = new() { Background = Brushes.Transparent };
    private readonly System.Windows.Shapes.Path shade = new();
    private readonly Rectangle outline = new();
    private readonly Canvas chrome = new() { IsHitTestVisible = false };
    private readonly Drawing.Bitmap frame;
    private readonly NativeMethods.RECT bounds;
    private readonly TaskCompletionSource<ScreenSelection?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Point start;
    private bool dragging, finished;
    private HwndSource? escapeSource;
    private bool escapeRegistered;
    private const int EscapeHotkeyId = 101;
    private ScreenSelection? selection;
    private Exception? failure;
    private IntPtr previousForeground;

    public Task<ScreenSelection?> Completion => completion.Task;

    private ScreenSelectionWindow(Drawing.Bitmap bitmap, NativeMethods.RECT monitor, IntPtr foreground)
    {
        frame = bitmap;
        bounds = monitor;
        previousForeground = foreground;
        Title = "WordGlance · OCR 框选";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = true; // Keep the selection window independently reachable if activation is delayed.
        ShowActivated = true;
        Topmost = true;
        Cursor = Cursors.Cross;
        Background = Brushes.Black;
        Width = bitmap.Width;
        Height = bitmap.Height;
        Left = monitor.Left;
        Top = monitor.Top;

        using var stream = new MemoryStream();
        bitmap.Save(stream, Imaging.ImageFormat.Png);
        stream.Position = 0;
        var imageSource = new BitmapImage();
        imageSource.BeginInit();
        imageSource.CacheOption = BitmapCacheOption.OnLoad;
        imageSource.StreamSource = stream;
        imageSource.EndInit();
        imageSource.Freeze();
        surface.Children.Add(new Image { Source = imageSource, Stretch = Stretch.Fill, IsHitTestVisible = false });
        shade.Fill = new SolidColorBrush(Color.FromArgb(110, 0, 0, 0));
        shade.IsHitTestVisible = false;
        surface.Children.Add(shade);
        outline.Stroke = new SolidColorBrush(Color.FromRgb(61, 231, 194));
        outline.StrokeThickness = 2;
        outline.Visibility = Visibility.Collapsed;
        chrome.Children.Add(outline);
        surface.Children.Add(chrome);
        var hint = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(228, 18, 38, 48)),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(18, 10, 18, 10),
            Margin = new Thickness(0, 24, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
            Child = new TextBlock { Text = "拖动框选英文文字  ·  Esc / 右键 / 再按 OCR 快捷键取消", Foreground = Brushes.White, FontSize = 15 }
        };
        surface.Children.Add(hint);
        Content = surface;

        surface.SizeChanged += (_, _) => RefreshShade(null);
        surface.PreviewMouseLeftButtonDown += BeginDrag;
        surface.PreviewMouseMove += MoveDrag;
        surface.PreviewMouseLeftButtonUp += EndDrag;
        surface.PreviewMouseRightButtonDown += (_, e) => { e.Handled = true; Cancel(); };
        surface.LostMouseCapture += (_, _) =>
        {
            if (dragging && !finished) Cancel();
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Cancel(); } };
        // Do not dismiss on activation changes: a global hotkey cannot always acquire foreground focus immediately.
        Closed += (_, _) =>
        {
            finished = true;
            if (surface.IsMouseCaptured) surface.ReleaseMouseCapture();
            frame.Dispose();
            if (failure is not null) completion.TrySetException(failure);
            else completion.TrySetResult(selection);
        };
    }

    public static ScreenSelectionWindow Create(NativeMethods.POINT cursor, IntPtr foreground)
    {
        var monitor = NativeMethods.MonitorFromPoint(cursor, 2);
        var info = new NativeMethods.MONITORINFO { Size = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (monitor == IntPtr.Zero || !NativeMethods.GetMonitorInfo(monitor, ref info))
            throw new InvalidOperationException("无法定位当前显示器。");
        var rect = info.Monitor;
        var bitmap = new Drawing.Bitmap(rect.Right - rect.Left, rect.Bottom - rect.Top, Imaging.PixelFormat.Format24bppRgb);
        try
        {
            using (var graphics = Drawing.Graphics.FromImage(bitmap))
                graphics.CopyFromScreen(rect.Left, rect.Top, 0, 0, bitmap.Size,
                    Drawing.CopyPixelOperation.SourceCopy);
            return new ScreenSelectionWindow(bitmap, rect, foreground);
        }
        catch { bitmap.Dispose(); throw; }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        escapeSource = HwndSource.FromHwnd(hwnd);
        escapeSource?.AddHook(EscapeMessage);
        escapeRegistered = NativeMethods.RegisterHotKey(hwnd, EscapeHotkeyId, NativeMethods.ModNoRepeat, 0x1B);
        PositionNative();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (escapeSource is not null)
        {
            if (escapeRegistered) NativeMethods.UnregisterHotKey(escapeSource.Handle, EscapeHotkeyId);
            escapeSource.RemoveHook(EscapeMessage);
            escapeSource = null;
            escapeRegistered = false;
        }
        base.OnClosing(e);
    }

    private IntPtr EscapeMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == NativeMethods.WmHotkey && wParam.ToInt32() == EscapeHotkeyId)
        {
            handled = true;
            Dispatcher.BeginInvoke(new Action(Cancel));
        }
        return IntPtr.Zero;
    }

    private void PositionNative()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.SetWindowPos(hwnd, new IntPtr(-1), bounds.Left, bounds.Top,
            bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, 0x0010);
    }

    public void Open()
    {
        Show();
        PositionNative();
        Activate();
        var hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.SetForegroundWindow(hwnd);
        Focus();
        // A foreground activation failure must not destroy the visible topmost overlay.
        // The user can click/drag directly or cancel via Escape, right click or the OCR hotkey.
    }

    public void Cancel()
    {
        if (finished) return;
        Finish(null);
    }

    private void BeginDrag(object sender, MouseButtonEventArgs e)
    {
        if (finished || dragging) return;
        e.Handled = true;
        start = e.GetPosition(surface);
        dragging = true;
        if (!surface.CaptureMouse()) { dragging = false; Cancel(); return; }
        RefreshShade(new Rect(start, start));
    }

    private void MoveDrag(object sender, MouseEventArgs e)
    {
        if (!dragging || finished) return;
        RefreshShade(new Rect(start, e.GetPosition(surface)));
    }

    private void EndDrag(object sender, MouseButtonEventArgs e)
    {
        if (!dragging || finished) return;
        e.Handled = true;
        dragging = false;
        Point end = e.GetPosition(surface);
        var pixels = PixelSelection.FromDrag(start.X, start.Y, end.X, end.Y,
            surface.ActualWidth, surface.ActualHeight, frame.Width, frame.Height);
        if (pixels is not { } r) { Finish(null); return; }
        try
        {
            using var cropped = frame.Clone(new Drawing.Rectangle(r.X, r.Y, r.Width, r.Height), Imaging.PixelFormat.Format24bppRgb);
            using var png = new MemoryStream();
            // Enlarge small selections to improve recognition of small PDF fonts.
            if (r.Width <= 1400 && r.Height <= 900)
            {
                using var enlarged = new Drawing.Bitmap(r.Width * 2, r.Height * 2, Imaging.PixelFormat.Format24bppRgb);
                using (var graphics = Drawing.Graphics.FromImage(enlarged))
                {
                    graphics.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(cropped, 0, 0, enlarged.Width, enlarged.Height);
                }
                enlarged.Save(png, Imaging.ImageFormat.Png);
            }
            else cropped.Save(png, Imaging.ImageFormat.Png);
            NativeMethods.GetCursorPos(out var cursor);
            Finish(new ScreenSelection(png.ToArray(), cursor));
        }
        catch (Exception ex) { failure = ex; Finish(null); }
    }

    private void Finish(ScreenSelection? result)
    {
        if (finished) return;
        finished = true;
        selection = result;
        var hwnd = new WindowInteropHelper(this).Handle;
        bool restore = NativeMethods.GetForegroundWindow() == hwnd;
        if (surface.IsMouseCaptured) surface.ReleaseMouseCapture();
        Close();
        if (restore && previousForeground != IntPtr.Zero && NativeMethods.GetForegroundWindow() != previousForeground)
            NativeMethods.SetForegroundWindow(previousForeground);
    }

    private void RefreshShade(Rect? hole)
    {
        double width = surface.ActualWidth, height = surface.ActualHeight;
        if (width <= 0 || height <= 0) return;
        var full = new RectangleGeometry(new Rect(0, 0, width, height));
        if (hole is not { } raw)
        {
            shade.Data = full;
            outline.Visibility = Visibility.Collapsed;
            return;
        }
        raw.Intersect(new Rect(0, 0, width, height));
        if (raw.IsEmpty) { shade.Data = full; return; }
        shade.Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(raw));
        Canvas.SetLeft(outline, raw.X);
        Canvas.SetTop(outline, raw.Y);
        outline.Width = raw.Width;
        outline.Height = raw.Height;
        outline.Visibility = Visibility.Visible;
    }



}
