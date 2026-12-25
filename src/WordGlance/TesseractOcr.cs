using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WordGlance;

internal sealed class TesseractOcr
{
    public static string? Discover(string? preferred = null)
    {
        if (!string.IsNullOrWhiteSpace(preferred) && File.Exists(preferred)) return Path.GetFullPath(preferred);
        var candidates = new List<string?>
        {
            Environment.GetEnvironmentVariable("WORDGLANCE_TESSERACT"),
            Path.Combine(AppContext.BaseDirectory, "Ocr", "tesseract.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tesseract-OCR", "tesseract.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Tesseract-OCR", "tesseract.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Tesseract-OCR", "tesseract.exe")
        };
        foreach (string part in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try { candidates.Add(Path.Combine(part.Trim().Trim('"'), "tesseract.exe")); }
            catch (ArgumentException) { }
        }
        foreach (string? candidate in candidates)
            if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate)) return Path.GetFullPath(candidate);
        return null;
    }

    public static string? DiscoverModelDirectory(string executable)
    {
        string? explicitPath = Environment.GetEnvironmentVariable("WORDGLANCE_TESSDATA");
        if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(Path.Combine(explicitPath, "eng.traineddata")))
            return Path.GetFullPath(explicitPath);
        string bundled = Path.Combine(AppContext.BaseDirectory, "Ocr", "tessdata");
        if (File.Exists(Path.Combine(bundled, "eng.traineddata"))) return bundled;
        string local = Path.Combine(Path.GetDirectoryName(executable)!, "tessdata");
        if (File.Exists(Path.Combine(local, "eng.traineddata"))) return local;
        return null; // Tesseract may have a valid built-in or TESSDATA_PREFIX location.
    }

    public static async Task<string> RecognizeAsync(string executable, byte[] png, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        var info = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string arg in new[] { "stdin", "stdout", "-l", "eng", "--psm", "6", "--dpi", "300" })
            info.ArgumentList.Add(arg);
        if (DiscoverModelDirectory(executable) is { } data)
        {
            info.ArgumentList.Add("--tessdata-dir");
            info.ArgumentList.Add(data);
        }
        using var process = Process.Start(info) ?? throw new InvalidOperationException("无法启动 Tesseract。");
        try
        {
            Task<string> output = process.StandardOutput.ReadToEndAsync(token);
            Task<string> errors = process.StandardError.ReadToEndAsync(token);
            try { await process.StandardInput.BaseStream.WriteAsync(png, token); }
            catch (IOException) { /* Process may exit early; use its diagnostic below. */ }
            finally { process.StandardInput.Close(); }
            await process.WaitForExitAsync(token);
            string text = await output;
            string error = await errors;
            if (process.ExitCode != 0)
            {
                error = error.Trim();
                if (error.Length > 300) error = error[..300] + "…";
                throw new InvalidOperationException("Tesseract OCR 失败：" + (error.Length == 0 ? $"退出码 {process.ExitCode}" : error));
            }
            return text.Trim();
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new TimeoutException("OCR 超时（15 秒），请缩小框选范围后重试。");
        }
        finally
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
    }
}
