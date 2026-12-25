using System.Configuration;
using System.Data;
using System.Windows;

namespace WordGlance;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    private System.Threading.Mutex? instance;
    private bool ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Package smoke test: apphost, WPF runtime and SQLite load without opening a window.
        if (System.Array.IndexOf(e.Args, "--self-check") >= 0)
        {
            int code = 0;
            try
            {
                using var dictionary = new OfflineDictionary(System.IO.Path.Combine(System.AppContext.BaseDirectory, "Data", "dictionary.json"));
                if (dictionary.Find("latency") is null) code = 2;
                string db = System.IO.Path.Combine(System.AppContext.BaseDirectory, "Data", "lexicon.db");
                if (System.IO.File.Exists(db)) { dictionary.AttachDatabase(db); if (dictionary.GeneralCount <= 0) code = 3; }
            }
            catch { code = 1; }
            System.Environment.Exit(code);
            return;
        }
        instance = new System.Threading.Mutex(false, "Local\\WordGlance.SingleInstance");
        try { ownsMutex = instance.WaitOne(0); }
        catch (System.Threading.AbandonedMutexException) { ownsMutex = true; }
        if (!ownsMutex)
        {
            MessageBox.Show("WordGlance 已经运行，请从系统托盘打开设置。", "WordGlance", MessageBoxButton.OK, MessageBoxImage.Information);
            System.Environment.Exit(0);
        }
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (ownsMutex) instance?.ReleaseMutex();
        instance?.Dispose();
        base.OnExit(e);
    }
}

