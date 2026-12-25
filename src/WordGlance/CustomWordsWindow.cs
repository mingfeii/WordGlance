using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WordGlance;

internal sealed class CustomWordsWindow : Window
{
    private readonly OfflineDictionary dictionary;
    private readonly string path;
    private readonly ListBox list = new();
    private readonly TextBox term = new() { Padding = new Thickness(6) };
    private readonly TextBox definition = new() { Padding = new Thickness(6), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };

    public CustomWordsWindow(OfflineDictionary dictionary, string path)
    {
        this.dictionary = dictionary; this.path = path;
        Title = "自定义词典"; Width = 590; Height = 410; MinWidth = 440; MinHeight = 330;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"); FontSize = 14;
        var grid = new Grid { Margin = new Thickness(16) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(155) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(list);
        var right = new Grid { Margin = new Thickness(16, 0, 0, 0) };
        foreach (var height in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            right.RowDefinitions.Add(new RowDefinition { Height = height });
        void Add(UIElement element, int row) { Grid.SetRow(element, row); right.Children.Add(element); }
        Add(new TextBlock { Text = "英文单词 / 短语", Margin = new Thickness(0, 0, 0, 5) }, 0); Add(term, 1);
        Add(new TextBlock { Text = "释义", Margin = new Thickness(0, 12, 0, 5) }, 2); Add(definition, 3);
        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        Button Button(string label, Action callback)
        {
            var b = new Button { Content = label, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 0) };
            b.Click += (_, _) => callback(); buttons.Children.Add(b); return b;
        }
        Button("新建", () => { list.SelectedItem = null; term.Clear(); definition.Clear(); term.Focus(); });
        Button("保存词条", () => Save(false)); Button("删除词条", () => Save(true));
        Add(buttons, 4); Add(status, 5);
        Grid.SetColumn(right, 1); grid.Children.Add(right); Content = grid;
        list.SelectionChanged += (_, _) => { if (list.SelectedItem is string key && dictionary.CustomEntries.TryGetValue(key, out var value)) { term.Text = key; definition.Text = value; } };
        Refresh(); status.Text = "自定义词条优先于内置词典和通用词库。";
    }

    private void Refresh() => list.ItemsSource = dictionary.CustomEntries.Keys.OrderBy(x => x).ToArray();
    private void Save(bool remove)
    {
        try
        {
            string key = OfflineDictionary.Normalize(term.Text);
            if (remove && !dictionary.CustomEntries.ContainsKey(key)) { status.Text = "此词条不在自定义词典中。"; return; }
            dictionary.SetCustom(path, term.Text, remove ? null : definition.Text);
            Refresh();
            if (remove) { term.Clear(); definition.Clear(); status.Text = "已删除自定义词条。"; }
            else { list.SelectedItem = key; status.Text = "已保存。"; }
        }
        catch (Exception ex) { status.Text = ex.Message; }
    }
}
