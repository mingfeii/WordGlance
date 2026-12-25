using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WordGlance;

internal sealed class TranslationWindow : Window
{
    private readonly TranslationSettings settings;
    private readonly string originalText;
    private readonly TextBox output;
    private readonly TextBlock status;
    private readonly Button action, copy;
    private CancellationTokenSource? operation;
    private bool closed;

    public TranslationWindow(TranslationSettings settings, string text)
    {
        this.settings = settings;
        originalText = text;
        Title = "WordGlance · 在线翻译";
        Width = 650;
        Height = Math.Min(620, SystemParameters.WorkArea.Height - 30);
        MinWidth = 360; MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"); FontSize = 14;
        Background = new SolidColorBrush(Color.FromRgb(244, 246, 248));
        var grid = new Grid { Margin = new Thickness(20) };
        foreach (var height in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(2, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            grid.RowDefinitions.Add(new RowDefinition { Height = height });
        void Add(UIElement element, int row) { Grid.SetRow(element, row); grid.Children.Add(element); }
        var label = new TextBlock { Text = "原文", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        Add(label, 0);
        Add(TextArea(text), 1);
        Add(new TextBlock { Text = "简体中文译文", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 6) }, 2);
        output = TextArea(""); Add(output, 3);
        status = new TextBlock { Text = "正在准备请求…", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 6), Foreground = Brushes.DimGray };
        Add(status, 4);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        action = new Button { Content = "取消", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) };
        action.Click += async (_, _) => { if (operation is not null) operation.Cancel(); else await Translate(); };
        copy = new Button { Content = "复制译文", IsEnabled = false, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) };
        copy.Click += (_, _) => { try { Clipboard.SetText(output.Text); status.Text = "译文已复制。"; } catch (Exception) { status.Text = "剪贴板暂时不可用，请稍后重试。"; } };
        var close = new Button { Content = "关闭", Padding = new Thickness(14, 6, 14, 6) };
        close.Click += (_, _) => Close();
        buttons.Children.Add(action); buttons.Children.Add(copy); buttons.Children.Add(close); Add(buttons, 5);
        Content = grid;
        Loaded += async (_, _) => await Translate();
        Closed += (_, _) => { closed = true; operation?.Cancel(); };
    }

    private static TextBox TextArea(string text) => new()
    {
        Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(9),
        Background = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(205, 215, 219))
    };

    private async Task Translate()
    {
        if (operation is not null || closed) return;
        using var cancellation = new CancellationTokenSource();
        operation = cancellation; copy.IsEnabled = false; output.Text = ""; action.Content = "取消";
        status.Text = $"正在请求 {settings.Model}…";
        try
        {
            string translated = await new TranslationClient().TranslateAsync(settings, originalText, cancellation.Token);
            if (closed || cancellation.IsCancellationRequested) return;
            output.Text = translated; copy.IsEnabled = true; status.Text = "翻译完成。";
        }
        catch (OperationCanceledException) { if (!closed) status.Text = "已取消翻译，可以重新请求。"; }
        catch (Exception ex) { if (!closed) status.Text = ex.Message; }
        finally { operation = null; if (!closed) action.Content = "重试"; }
    }
}
