using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WordGlance;

internal sealed record CaptureResult(string? Text, string Message);

internal sealed class ClipboardCapture(IntPtr owner)
{
    private sealed record Snapshot(uint Sequence, Dictionary<uint, byte[]>? Formats);

    public async Task<CaptureResult> CaptureAsync(IntPtr target, uint triggerKey, CancellationToken token)
    {
        if (target == IntPtr.Zero || target == owner)
            return new(null, "请先切换到 PDF 阅读器并选中文字。");

        var timer = Stopwatch.StartNew();
        while (NativeMethods.ModifiersDown() || NativeMethods.IsDown((int)triggerKey))
        {
            if (timer.ElapsedMilliseconds > 1500) return new(null, "请松开快捷键后重试。");
            await Task.Delay(15, token);
        }
        if (NativeMethods.GetForegroundWindow() != target)
            return new(null, "阅读器焦点已变化，请重新选词。");

        Snapshot? snapshot = null;
        timer.Restart();
        while (snapshot is null && timer.ElapsedMilliseconds < 250)
        {
            snapshot = ReadSnapshot();
            if (snapshot is null) await Task.Delay(20, token);
        }
        if (snapshot is null) return new(null, "剪贴板正被其他程序使用，请重试。");
        if (NativeMethods.GetForegroundWindow() != target || NativeMethods.ModifiersDown() ||
            NativeMethods.GetClipboardSequenceNumber() != snapshot.Sequence)
            return new(null, "复制前焦点或剪贴板已变化，请重试。");
        if (!NativeMethods.Copy()) return new(null, "无法发送复制命令，请检查阅读器权限。");

        timer.Restart();
        while (timer.ElapsedMilliseconds < 1600)
        {
            await Task.Delay(25, token);
            if (NativeMethods.GetForegroundWindow() != target)
                return new(null, "阅读器焦点已变化，已取消查询。");
            if (NativeMethods.GetClipboardSequenceNumber() == snapshot.Sequence) continue;
            if (!NativeMethods.OpenClipboard(owner)) continue;
            string? text = null;
            uint sequence;
            try
            {
                // Read text only after observing a new clipboard sequence, while holding its lock.
                if (NativeMethods.GetClipboardSequenceNumber() == snapshot.Sequence) continue;
                var bytes = ReadFormat(NativeMethods.CfUnicodeText, 2 * 1024 * 1024);
                if (bytes is not null)
                    text = Encoding.Unicode.GetString(bytes, 0, bytes.Length & ~1).Split('\0')[0];
                sequence = NativeMethods.GetClipboardSequenceNumber();
            }
            finally { NativeMethods.CloseClipboard(); }

            // A locked sequence check prevents overwriting a later user copy.
            bool restored = snapshot.Formats is not null && Restore(snapshot.Formats, sequence);
            string note = restored ? "已恢复原文本剪贴板。" : "未恢复剪贴板（非纯文本、已变化或恢复失败）。";
            Debug.WriteLine($"Clipboard sequence {snapshot.Sequence} -> {sequence}; {note}");
            return string.IsNullOrWhiteSpace(text)
                ? new(null, "未取得本次复制的文本，请确认已选中文字。 " + note)
                : new(text, note);
        }
        Debug.WriteLine("Clipboard copy timed out; no fresh clipboard sequence.");
        return new(null, "复制超时：未取得新文本，请先选中文字再试。");
    }

    private Snapshot? ReadSnapshot()
    {
        if (!NativeMethods.OpenClipboard(owner)) return null;
        try
        {
            var formats = new Dictionary<uint, byte[]>();
            uint format = 0;
            while ((format = NativeMethods.EnumClipboardFormats(format)) != 0)
            {
                // Only restore clipboard formats with well-defined, movable text memory.
                if (format is not (1 or 7 or 13 or 16))
                    return new(NativeMethods.GetClipboardSequenceNumber(), null);
                var bytes = ReadFormat(format, 2 * 1024 * 1024);
                if (bytes is null) return new(NativeMethods.GetClipboardSequenceNumber(), null);
                formats[format] = bytes;
            }
            return new(NativeMethods.GetClipboardSequenceNumber(), formats);
        }
        finally { NativeMethods.CloseClipboard(); }
    }

    private static byte[]? ReadFormat(uint format, int maxBytes)
    {
        IntPtr handle = NativeMethods.GetClipboardData(format);
        if (handle == IntPtr.Zero) return null;
        ulong size = NativeMethods.GlobalSize(handle).ToUInt64();
        if (size == 0 || size > (ulong)maxBytes) return null;
        IntPtr address = NativeMethods.GlobalLock(handle);
        if (address == IntPtr.Zero) return null;
        try
        {
            var bytes = new byte[(int)size];
            Marshal.Copy(address, bytes, 0, bytes.Length);
            return bytes;
        }
        finally { NativeMethods.GlobalUnlock(handle); }
    }

    private bool Restore(Dictionary<uint, byte[]> formats, uint expectedSequence)
    {
        var handles = new Dictionary<uint, IntPtr>();
        try
        {
            // Prepare all allocations before touching the clipboard.
            foreach (var (format, bytes) in formats)
            {
                IntPtr handle = NativeMethods.GlobalAlloc(NativeMethods.GmemMoveable, (UIntPtr)bytes.Length);
                if (handle == IntPtr.Zero) return false;
                handles[format] = handle;
                IntPtr address = NativeMethods.GlobalLock(handle);
                if (address == IntPtr.Zero) return false;
                try { Marshal.Copy(bytes, 0, address, bytes.Length); }
                finally { NativeMethods.GlobalUnlock(handle); }
            }
            if (!NativeMethods.OpenClipboard(owner)) return false;
            try
            {
                if (NativeMethods.GetClipboardSequenceNumber() != expectedSequence) return false;
                if (!NativeMethods.EmptyClipboard()) return false;
                bool success = true;
                foreach (var (format, handle) in handles)
                {
                    if (NativeMethods.SetClipboardData(format, handle) != IntPtr.Zero)
                        handles[format] = IntPtr.Zero; // Windows now owns this handle.
                    else success = false;
                }
                return success;
            }
            finally { NativeMethods.CloseClipboard(); }
        }
        finally
        {
            foreach (var handle in handles.Values)
                if (handle != IntPtr.Zero) NativeMethods.GlobalFree(handle);
        }
    }
}
