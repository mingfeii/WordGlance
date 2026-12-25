using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace WordGlance;

public partial class MainWindow : Window
{
    private sealed record Shortcut(string Name, uint Mods, uint Key)
    {
        public override string ToString() => Name;
    }

    private sealed class Binding(int firstId, int secondId)
    {
        public int Id { get; set; }
        public Shortcut? Shortcut { get; set; }
        public int NextId => Id == firstId ? secondId : firstId;
    }

    private readonly Shortcut[] shortcuts =
    [
        new("Alt + Q", NativeMethods.ModAlt, 0x51),
        new("Alt + W", NativeMethods.ModAlt, 0x57),
        new("Ctrl + Alt + Q", NativeMethods.ModControl | NativeMethods.ModAlt, 0x51),
        new("Ctrl + Alt + W", NativeMethods.ModControl | NativeMethods.ModAlt, 0x57),
        new("Ctrl + Shift + Q", NativeMethods.ModControl | NativeMethods.ModShift, 0x51),
        new("Ctrl + Shift + W", NativeMethods.ModControl | NativeMethods.ModShift, 0x57)
    ];
    private readonly Binding textBinding = new(1, 2);
    private readonly Binding ocrBinding = new(3, 4);
    private HwndSource? source;
    private IntPtr hwnd;
    private OfflineDictionary? dictionary;
    private Forms.NotifyIcon? tray;
    private Forms.ToolStripMenuItem? trayToggle;
    private ResultWindow? popup;
    private ScreenSelectionWindow? overlay;
    private CancellationTokenSource? operation;
    private string? preferredEngine;
    private CancellationTokenSource? importCancellation;
    private TranslationSettings translationSettings = TranslationSettings.Default;
    private TranslationWindow? translationWindow;
    private CancellationTokenSource? translationTest;
    private static string PersonalLexiconPath => AppPaths.DataFile("lexicon.db");
    private AppPreferences preferences = new();
    private static string PreferencesPath => AppPaths.DataFile("preferences.json");
    private bool busy, ready, exiting, updatingCheck;
    private bool AnyActive => textBinding.Id != 0 || ocrBinding.Id != 0;

    public MainWindow()
    {
        InitializeComponent();
        MaxHeight = Math.Max(320, SystemParameters.WorkArea.Height - 20);
        LoadTranslationSettings();
        try { preferences = AppPreferences.Load(PreferencesPath); }
        catch (Exception) { ActivityText.Text = "无法读取使用偏好，已恢复默认。"; }
        preferredEngine = preferences.PreferredOcr;
        ShortcutCombo.ItemsSource = shortcuts;
        ShortcutCombo.SelectedItem = Array.Find(shortcuts, s => s.Name == preferences.TextShortcut) ?? shortcuts[0];
        OcrShortcutCombo.ItemsSource = shortcuts;
        OcrShortcutCombo.SelectedItem = Array.Find(shortcuts, s => s.Name == preferences.OcrShortcut) ?? shortcuts[1];
        if (Equals(ShortcutCombo.SelectedItem, OcrShortcutCombo.SelectedItem))
        { ShortcutCombo.SelectedIndex = 0; OcrShortcutCombo.SelectedIndex = 1; }
        PopupSecondsCombo.ItemsSource = new[] { 3, 6, 10, 15, 30, 60 };
        PopupSecondsCombo.SelectedItem = preferences.PopupSeconds;
        if (PopupSecondsCombo.SelectedIndex < 0) PopupSecondsCombo.SelectedItem = 6;
        StartInTrayCheck.IsChecked = preferences.StartInTray;
        DataLocationText.Text = (AppPaths.IsPortable ? "便携模式：" : "本机数据：") + AppPaths.DataDirectory;
        if (preferences.StartInTray)
        {
            RoutedEventHandler? once = null;
            once = (_, _) => { Loaded -= once; Hide(); };
            Loaded += once;
        }
        try
        {
            dictionary = new OfflineDictionary(Path.Combine(AppContext.BaseDirectory, "Data", "dictionary.json"));
            try { dictionary.LoadCustom(AppPaths.DataFile("custom-words.json")); }
            catch (Exception ex) { ActivityText.Text = "自定义词典读取失败：" + ex.Message; }
            try
            {
                string bundled = Path.Combine(AppContext.BaseDirectory, "Data", "lexicon.db");
                if (File.Exists(PersonalLexiconPath)) dictionary.AttachDatabase(PersonalLexiconPath);
                else if (File.Exists(bundled)) dictionary.AttachDatabase(bundled);
            }
            catch (Exception ex) { ActivityText.Text = "通用词库加载失败：" + ex.Message; }
            RefreshDictionaryStatus();
        }
        catch (Exception ex) { DictionaryText.Text = "词典加载失败：" + ex.Message; }
        if (string.IsNullOrEmpty(ActivityText.Text)) ActivityText.Text = "尚未查询";
        RefreshEngine();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        hwnd = new WindowInteropHelper(this).Handle;
        source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WindowMessage);
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开设置", null, (_, _) => Dispatcher.Invoke(ShowSettings));
        menu.Items.Add("截图 OCR", null, (_, _) => Dispatcher.Invoke(StartOcrFromUi));
        trayToggle = new Forms.ToolStripMenuItem("启用快捷键", null, (_, _) =>
            Dispatcher.Invoke(() => EnabledCheck.IsChecked = !AnyActive));
        menu.Items.Add(trayToggle);
        menu.Items.Add("退出 WordGlance", null, (_, _) => Dispatcher.Invoke(ExitApp));
        tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Information,
            Text = "WordGlance",
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowSettings);
        ready = true;
        SetChecked(preferences.HotkeysEnabled);
        if (preferences.HotkeysEnabled) RegisterSelected(); else Disable();
    }

    private void SetChecked(bool value)
    {
        updatingCheck = true;
        EnabledCheck.IsChecked = value;
        updatingCheck = false;
        if (trayToggle is not null) trayToggle.Text = value ? "暂停快捷键" : "启用快捷键";
    }

    private void RegisterSelected()
    {
        if (ShortcutCombo.SelectedItem is not Shortcut text || OcrShortcutCombo.SelectedItem is not Shortcut ocr) return;
        if (text == ocr)
        {
            SetStatus(StatusText, "划词与 OCR 不能使用同一快捷键。", true);
            SetStatus(OcrStatusText, "请选择不同的组合。" + Current(ocrBinding), true);
            SetChecked(AnyActive);
            return;
        }
        if (dictionary is not null) Register(textBinding, text, StatusText);
        else SetStatus(StatusText, "词典不可用，无法启用划词。", true);
        Register(ocrBinding, ocr, OcrStatusText);
        SetChecked(AnyActive);
    }

    private static string Current(Binding binding) =>
        binding.Shortcut is { } old ? $" 仍使用 {old.Name}。" : " 尚未启用。";

    private void Register(Binding binding, Shortcut choice, TextBlock status)
    {
        if (binding.Shortcut == choice)
        {
            SetStatus(status, $"已启用：{choice.Name}");
            return;
        }
        // Register first, so a conflict never discards a working shortcut.
        int newId = binding.NextId;
        if (!NativeMethods.RegisterHotKey(hwnd, newId, choice.Mods | NativeMethods.ModNoRepeat, choice.Key))
        {
            int error = Marshal.GetLastWin32Error();
            SetStatus(status, $"无法注册 {choice.Name}（错误 {error}）。" + Current(binding), true);
            return;
        }
        if (binding.Id != 0) NativeMethods.UnregisterHotKey(hwnd, binding.Id);
        binding.Id = newId;
        binding.Shortcut = choice;
        SetStatus(status, $"已启用：{choice.Name}");
    }

    private void Release(Binding binding)
    {
        if (binding.Id != 0) NativeMethods.UnregisterHotKey(hwnd, binding.Id);
        binding.Id = 0;
        binding.Shortcut = null;
    }

    private void Disable()
    {
        Release(textBinding);
        Release(ocrBinding);
        operation?.Cancel();
        overlay?.Cancel();
        popup?.Close();
        SetChecked(false);
        SetStatus(StatusText, "已暂停，快捷键已释放。");
        SetStatus(OcrStatusText, "已暂停，快捷键已释放。");
    }

    private static void SetStatus(TextBlock target, string message, bool error = false)
    {
        target.Text = message;
        target.Foreground = error ? Brushes.Firebrick : new SolidColorBrush(Color.FromRgb(23, 109, 99));
    }

    private void EnabledChanged(object sender, RoutedEventArgs e)
    {
        if (!ready || updatingCheck) return;
        if (EnabledCheck.IsChecked == true) RegisterSelected(); else Disable();
        SavePreferences();
    }

    private void ApplyClicked(object sender, RoutedEventArgs e) { RegisterSelected(); SavePreferences(); }
    private void PreferencesChanged(object sender, RoutedEventArgs e) { if (ready && !exiting) SavePreferences(); }

    private void SavePreferences()
    {
        if (!ready || exiting) return;
        preferences = new(
            textBinding.Shortcut?.Name ?? (ShortcutCombo.SelectedItem as Shortcut)?.Name ?? "Alt + Q",
            ocrBinding.Shortcut?.Name ?? (OcrShortcutCombo.SelectedItem as Shortcut)?.Name ?? "Alt + W",
            AnyActive, StartInTrayCheck.IsChecked == true, preferredEngine, (PopupSecondsCombo.SelectedItem as int?) ?? 6);
        try { preferences.Save(PreferencesPath); }
        catch (Exception ex) { ActivityText.Text = "偏好保存失败：" + ex.Message; }
    }

    private void OpenDataFolderClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppPaths.DataDirectory) { UseShellExecute = true });
        }
        catch (Exception ex) { ActivityText.Text = "无法打开数据目录：" + ex.Message; }
    }
    private void CaptureClicked(object sender, RoutedEventArgs e) => StartOcrFromUi();

    private void StartOcrFromUi()
    {
        if (busy)
        {
            if (overlay is not null) overlay.Cancel();
            return;
        }
        Hide();
        NativeMethods.GetCursorPos(out var cursor);
        _ = RunAsync(true, IntPtr.Zero, cursor, 0, 0);
    }

    private void RefreshDictionaryStatus()
    {
        if (dictionary is null) return;
        DictionaryText.Text = $"FPGA 技术词库：{dictionary.Count:N0} 条 · 通用英汉词库：" +
            (dictionary.GeneralCount > 0 ? $"{dictionary.GeneralCount:N0} 条" : "尚未导入");
    }

    private async void ImportDictionaryClicked(object sender, RoutedEventArgs e)
    {
        if (importCancellation is not null) { importCancellation.Cancel(); return; }
        if (dictionary is null) return;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择 ECDICT 或兼容的英汉词典 CSV",
            Filter = "CSV 词库 (*.csv)|*.csv",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        using var cts = new CancellationTokenSource();
        importCancellation = cts;
        ImportDictionaryButton.Content = "取消导入";
        ImportStatusText.Text = "正在建立本地 SQLite 索引…";
        string destination = PersonalLexiconPath;
        string staging = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string? oldPath = dictionary.GeneralPath;
        try
        {
            var progress = new Progress<int>(n =>
            {
                if (importCancellation == cts) ImportStatusText.Text = $"正在处理 {n:N0} 行词条…";
            });
            ImportResult result = await Task.Run(() => LexiconImporter.ImportCsv(dialog.FileName, staging, progress, cts.Token));
            cts.Token.ThrowIfCancellationRequested();
            // Validate the imported file before replacing the current DB. Close the old read connection on Windows.
            using (var check = new SqliteLexicon(staging)) { }
            dictionary.DetachDatabase();
            try
            {
                File.Move(staging, destination, overwrite: true);
                dictionary.AttachDatabase(destination);
            }
            catch
            {
                if (oldPath is not null && File.Exists(oldPath)) dictionary.AttachDatabase(oldPath);
                throw;
            }
            RefreshDictionaryStatus();
            ImportStatusText.Text = $"导入成功：{result.Entries:N0} 条释义，{result.Forms:N0} 条词形映射。";
        }
        catch (OperationCanceledException) { ImportStatusText.Text = "已取消导入，旧词库保持不变。"; }
        catch (Exception ex) { ImportStatusText.Text = "导入失败：" + ex.Message; }
        finally
        {
            try { if (File.Exists(staging)) File.Delete(staging); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            importCancellation = null;
            ImportDictionaryButton.Content = "导入英汉词库 CSV";
        }
    }

    private void CustomWordsClicked(object sender, RoutedEventArgs e)
    {
        if (dictionary is null) return;
        new CustomWordsWindow(dictionary, AppPaths.DataFile("custom-words.json")) { Owner = this }.ShowDialog();
        RefreshDictionaryStatus();
    }

    private void RefreshEngineClicked(object sender, RoutedEventArgs e) => RefreshEngine();

    private void LoadTranslationSettings()
    {
        try
        {
            translationSettings = TranslationSettingsStore.Load();
            if (translationSettings.Enabled) translationSettings.Endpoint();
            TranslationStatus.Text = translationSettings.Enabled ? "在线翻译已启用。" : "在线翻译未启用。";
        }
        catch (Exception)
        {
            translationSettings = TranslationSettings.Default;
            TranslationStatus.Text = "无法读取或解密已保存的翻译配置，请重新填写。";
        }
        TranslationEnabled.IsChecked = translationSettings.Enabled;
        TranslationUrl.Text = translationSettings.BaseUrl;
        TranslationModel.Text = translationSettings.Model;
        TranslationKey.Password = translationSettings.ApiKey;
        TranslationPrompt.Text = translationSettings.Prompt;
    }

    private TranslationSettings ReadTranslationSettings() => new(TranslationEnabled.IsChecked == true,
        TranslationUrl.Text.Trim(), TranslationModel.Text.Trim(), TranslationKey.Password, TranslationPrompt.Text);

    private void SaveTranslationClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var settings = ReadTranslationSettings();
            if (settings.Enabled) settings.Endpoint();
            TranslationSettingsStore.Save(settings);
            translationSettings = settings;
            popup?.Close();
            TranslationStatus.Text = settings.Enabled ? "已保存，查词结果中将显示在线翻译按钮。" : "已保存，在线翻译已关闭。";
        }
        catch (Exception ex) { TranslationStatus.Text = "保存失败：" + ex.Message; }
    }

    private async void TestTranslationClicked(object sender, RoutedEventArgs e)
    {
        if (translationTest is not null) { translationTest.Cancel(); return; }
        using var cts = new CancellationTokenSource();
        translationTest = cts;
        TestTranslationButton.Content = "取消测试";
        TranslationStatus.Text = "正在发送固定测试句子…";
        try
        {
            var settings = ReadTranslationSettings() with { Enabled = true };
            string translated = await new TranslationClient().TranslateAsync(settings,
                "The FIFO synchronizes data between two clock domains.", cts.Token);
            TranslationStatus.Text = "连接成功：" + (translated.Length > 180 ? translated[..180] + "…" : translated);
        }
        catch (OperationCanceledException) { TranslationStatus.Text = "测试已取消。"; }
        catch (Exception ex) { TranslationStatus.Text = "测试失败：" + ex.Message; }
        finally { translationTest = null; TestTranslationButton.Content = "测试连接"; }
    }
    private void BrowseEngineClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择本机 Tesseract 可执行文件",
            Filter = "Tesseract (tesseract.exe)|tesseract.exe",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == true)
        {
            preferredEngine = dialog.FileName;
            RefreshEngine();
            SavePreferences();
        }
    }

    private string? RefreshEngine()
    {
        string? path = TesseractOcr.Discover(preferredEngine);
        if (path is null)
            SetStatus(EngineText, "未找到 Tesseract 5。请安装英文模型，或手动选择 tesseract.exe。", true);
        else
            SetStatus(EngineText, $"已找到：{path}" +
                (TesseractOcr.DiscoverModelDirectory(path) is null ? "\n英文模型位置待引擎确认。" : "\n已找到 eng.traineddata。"));
        return path;
    }

    private IntPtr WindowMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != NativeMethods.WmHotkey) return IntPtr.Zero;
        int id = wParam.ToInt32();
        if (id == 0 || (id != textBinding.Id && id != ocrBinding.Id)) return IntPtr.Zero;
        handled = true;
        if (busy)
        {
            // A repeated OCR shortcut cancels an active selection.
            if (id == ocrBinding.Id && overlay is not null) overlay.Cancel();
            return IntPtr.Zero;
        }
        var target = NativeMethods.GetForegroundWindow();
        NativeMethods.GetCursorPos(out var cursor);
        if (id == textBinding.Id && textBinding.Shortcut is { } text)
            _ = RunAsync(false, target, cursor, text.Key, id);
        else if (id == ocrBinding.Id && ocrBinding.Shortcut is { } ocr)
            _ = RunAsync(true, target, cursor, ocr.Key, id);
        return IntPtr.Zero;
    }

    private bool IsCurrent(bool ocr, int id, CancellationToken token) =>
        !exiting && !token.IsCancellationRequested && ((ocr && id == 0) || id == (ocr ? ocrBinding.Id : textBinding.Id));

    private async Task RunAsync(bool ocr, IntPtr target, NativeMethods.POINT cursor, uint key, int id)
    {
        busy = true;
        popup?.Close();
        using var cts = new CancellationTokenSource();
        operation = cts;
        var token = cts.Token;
        try
        {
            if (!ocr)
            {
                var result = await new ClipboardCapture(hwnd).CaptureAsync(target, key, token);
                if (!IsCurrent(false, id, token)) return;
                ActivityText.Text = result.Text is null ? result.Message : "查询完成。" + result.Message;
                if (result.Text is null) ShowResult("未取得文本", result.Message, false, cursor);
                else
                {
                    string term = result.Text.Trim();
                    string? definition = dictionary?.Find(term)?.Display(phonetic: true);
                    ShowResult(term.Length > 200 ? term[..200] + "…" : term,
                        definition ?? "本地词典暂无释义。", definition is not null, cursor, translationText: term);
                }
                return;
            }

            // Wait for the trigger to be released, and let the compositor remove an old result popup.
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (NativeMethods.ModifiersDown() || (key != 0 && NativeMethods.IsDown((int)key)))
            {
                if (timer.ElapsedMilliseconds > 1500) throw new InvalidOperationException("请松开快捷键后重试。");
                await Task.Delay(15, token);
            }
            // Unlike Ctrl+C, a screen capture does not depend on the original application's focus.
            // Let Alt menus or the tray/settings window close, then capture the currently visible screen.
            await Task.Delay(key == 0 ? 180 : 80, token);
            if (!IsCurrent(true, id, token)) return;
            target = NativeMethods.GetForegroundWindow();
            NativeMethods.GetCursorPos(out cursor);
            ActivityText.Text = "正在框选；Esc、右键或再次按 OCR 热键取消。";
            overlay = ScreenSelectionWindow.Create(cursor, target);
            ScreenSelection? selection;
            try
            {
                overlay.Open();
                selection = await overlay.Completion;
            }
            finally { overlay = null; }
            if (!IsCurrent(true, id, token)) return;
            if (selection is null) { ActivityText.Text = "截图已取消。"; return; }
            cursor = selection.Cursor;
            string? engine = RefreshEngine();
            if (engine is null)
            {
                ActivityText.Text = "截图完成，但未安装 Tesseract。";
                ShowResult("缺少 OCR 引擎", "请安装 Tesseract 5（英文模型 eng.traineddata），然后重新检测。", false, cursor, true);
                return;
            }
            ActivityText.Text = "正在本地识别英文…";
            string raw = await TesseractOcr.RecognizeAsync(engine, selection.Png, token);
            if (!IsCurrent(true, id, token)) return;
            var resultOcr = OcrTextLookup.Lookup(raw, dictionary);
            ActivityText.Text = string.IsNullOrWhiteSpace(raw) ? "OCR 未识别到文字。" : "OCR 识别完成。";
            ShowResult(resultOcr.Original, resultOcr.Detail, resultOcr.Found, cursor, true, raw);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (IsCurrent(ocr, id, token))
            {
                ActivityText.Text = (ocr ? "OCR 失败：" : "查询失败：") + ex.Message;
                ShowResult(ocr ? "OCR 失败" : "查询失败", ex.Message, false, cursor, ocr);
            }
        }
        finally
        {
            operation = null;
            busy = false;
        }
    }

    private void ShowResult(string original, string detail, bool found, NativeMethods.POINT cursor, bool ocr = false, string? translationText = null)
    {
        popup?.Close();
        Action? translate = translationSettings.Enabled && !string.IsNullOrWhiteSpace(translationText)
            ? () => OpenTranslation(translationText) : null;
        var window = new ResultWindow(original, detail, found, ocr, translate, preferences.PopupSeconds);
        popup = window;
        window.Closed += (_, _) => { if (ReferenceEquals(popup, window)) popup = null; };
        window.ShowNear(cursor);
    }

    private void OpenTranslation(string text)
    {
        if (!translationSettings.Enabled || exiting) return;
        translationWindow?.Close();
        var window = new TranslationWindow(translationSettings, text);
        translationWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(translationWindow, window)) translationWindow = null; };
        window.Show();
        window.Activate();
    }

    private void ShowSettings()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }
    private void HideClicked(object sender, RoutedEventArgs e) => Hide();
    private void ExitClicked(object sender, RoutedEventArgs e) => ExitApp();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!exiting) { e.Cancel = true; Hide(); return; }
        base.OnClosing(e);
    }

    private void ExitApp()
    {
        if (exiting) return;
        exiting = true;
        importCancellation?.Cancel();
        translationTest?.Cancel();
        translationWindow?.Close();
        dictionary?.Dispose();
        Disable();
        source?.RemoveHook(WindowMessage);
        if (tray is not null)
        {
            tray.Visible = false;
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
        }
        Application.Current.Shutdown();
    }
}
