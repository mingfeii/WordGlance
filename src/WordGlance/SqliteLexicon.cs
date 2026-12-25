using System;
using System.IO;
using System.Runtime.InteropServices;

namespace WordGlance;

// A small wrapper for the system SQLite supplied by Windows 10/11.
// Only fixed SQL and bound parameters are used; no network or NuGet runtime required.
internal sealed class SqliteConnection : IDisposable
{
    private IntPtr db;
    internal const int Row = 100, Done = 101;
    public SqliteConnection(string path, bool write)
    {
        int flags = write ? 0x00000002 | 0x00000004 : 0x00000001;
        int rc = sqlite3_open_v2(path, out db, flags, IntPtr.Zero);
        if (rc != 0)
        {
            var error = Error(rc);
            Dispose();
            throw error;
        }
    }

    public Exception Error(int code) => new InvalidDataException($"SQLite ({code}): {Marshal.PtrToStringUTF8(sqlite3_errmsg(db))}");
    public void Execute(string sql)
    {
        int rc = sqlite3_exec(db, sql, IntPtr.Zero, IntPtr.Zero, out IntPtr error);
        if (error != IntPtr.Zero) sqlite3_free(error);
        if (rc != 0) throw Error(rc);
    }
    public Statement Prepare(string sql)
    {
        int rc = sqlite3_prepare_v2(db, sql, -1, out var handle, IntPtr.Zero);
        if (rc != 0) throw Error(rc);
        return new Statement(this, handle);
    }
    public void Dispose()
    {
        if (db != IntPtr.Zero) { sqlite3_close_v2(db); db = IntPtr.Zero; }
    }

    internal sealed class Statement(SqliteConnection owner, IntPtr handle) : IDisposable
    {
        private IntPtr stmt = handle;
        public void Bind(int i, string value)
        {
            int rc = sqlite3_bind_text(stmt, i, value, -1, new IntPtr(-1));
            if (rc != 0) throw owner.Error(rc);
        }
        public int Step()
        {
            int rc = sqlite3_step(stmt);
            if (rc != Row && rc != Done) throw owner.Error(rc);
            return rc;
        }
        public string Text(int i) => Marshal.PtrToStringUTF8(sqlite3_column_text(stmt, i)) ?? "";
        public int Int(int i) => sqlite3_column_int(stmt, i);
        public void Reset()
        {
            sqlite3_reset(stmt);
            sqlite3_clear_bindings(stmt);
        }
        public void Dispose()
        {
            if (stmt != IntPtr.Zero) { sqlite3_finalize(stmt); stmt = IntPtr.Zero; }
        }
    }

    private const string Dll = "winsqlite3.dll";
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string filename, out IntPtr db, int flags, IntPtr vfs);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_close_v2(IntPtr db);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr sqlite3_errmsg(IntPtr db);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern void sqlite3_free(IntPtr p);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_exec(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, IntPtr callback, IntPtr context, out IntPtr error);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int bytes, out IntPtr stmt, IntPtr tail);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_bind_text(IntPtr stmt, int index, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int bytes, IntPtr destructor);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_reset(IntPtr stmt);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_clear_bindings(IntPtr stmt);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr sqlite3_column_text(IntPtr stmt, int index);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_column_int(IntPtr stmt, int index);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_finalize(IntPtr stmt);
}

internal sealed record DictionaryMatch(string Word, string Translation, string Phonetic, bool IsFallback)
{
    public string Display(bool phonetic = false, bool showBase = true)
    {
        string result = Translation;
        if (phonetic && !string.IsNullOrWhiteSpace(Phonetic)) result = "/" + Phonetic.Trim('/') + "/\n" + result;
        if (showBase && IsFallback) result = $"原形：{Word}\n" + result;
        return result;
    }
}

internal sealed class SqliteLexicon : IDisposable
{
    private readonly SqliteConnection db;
    private readonly SqliteConnection.Statement exact;
    private readonly SqliteConnection.Statement alias;
    public int Count { get; }
    public string Path { get; }

    public SqliteLexicon(string path)
    {
        Path = System.IO.Path.GetFullPath(path);
        db = new SqliteConnection(Path, false);
        SqliteConnection.Statement? a = null, b = null;
        try
        {
            using (var version = db.Prepare("PRAGMA user_version"))
                if (version.Step() != SqliteConnection.Row || version.Int(0) != 1)
                    throw new InvalidDataException("词库版本不支持，请重新导入 CSV。");
            using (var count = db.Prepare("SELECT value FROM metadata WHERE key='entry_count'"))
                if (count.Step() != SqliteConnection.Row || !int.TryParse(count.Text(0), out int n) || n <= 0)
                    throw new InvalidDataException("词库元数据缺失或为空。");
                else Count = n;
            a = db.Prepare("SELECT word, translation, phonetic FROM entries WHERE word=?1");
            b = db.Prepare("SELECT e.word, e.translation, e.phonetic FROM forms f JOIN entries e ON e.word=f.base WHERE f.form=?1 ORDER BY f.base LIMIT 1");
            exact = a; alias = b;
        }
        catch { a?.Dispose(); b?.Dispose(); db.Dispose(); throw; }
    }

    public DictionaryMatch? Find(string word, bool fallback = false)
    {
        var stmt = fallback ? alias : exact;
        try
        {
            stmt.Bind(1, word);
            return stmt.Step() == SqliteConnection.Row
                ? new DictionaryMatch(stmt.Text(0), stmt.Text(1), stmt.Text(2), fallback)
                : null;
        }
        finally { stmt.Reset(); }
    }

    public void Dispose() { exact.Dispose(); alias.Dispose(); db.Dispose(); }
}
