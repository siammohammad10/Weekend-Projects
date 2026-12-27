using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Hearth.Core;

// A small SQLite wrapper with no packages. On Windows it uses winsqlite3.dll, which ships with
// Windows 10 and 11, so the app carries no database library of its own. On Linux (for the tests)
// it uses the system's libsqlite3.
internal static partial class Native
{
    const string Lib = "sqlite3";

    static Native()
    {
        NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, Resolve);
    }

    static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? path)
    {
        if (name != Lib) return IntPtr.Zero;
        string[] candidates = OperatingSystem.IsWindows()
            ? ["winsqlite3.dll"]
            : OperatingSystem.IsMacOS() ? ["libsqlite3.dylib"] : ["libsqlite3.so.0", "libsqlite3.so"];
        foreach (var c in candidates)
            if (NativeLibrary.TryLoad(c, assembly, DllImportSearchPath.System32 | DllImportSearchPath.SafeDirectories, out var h))
                return h;
        return IntPtr.Zero;
    }

    public static void EnsureResolver() { }

    [LibraryImport(Lib, EntryPoint = "sqlite3_open_v2")]
    public static partial int Open(byte[] filename, out IntPtr db, int flags, IntPtr vfs);
    [LibraryImport(Lib, EntryPoint = "sqlite3_close_v2")]
    public static partial int Close(IntPtr db);
    [LibraryImport(Lib, EntryPoint = "sqlite3_errmsg")]
    public static partial IntPtr ErrMsg(IntPtr db);
    [LibraryImport(Lib, EntryPoint = "sqlite3_busy_timeout")]
    public static partial int BusyTimeout(IntPtr db, int ms);
    [LibraryImport(Lib, EntryPoint = "sqlite3_prepare_v2")]
    public static partial int Prepare(IntPtr db, byte[] sql, int nBytes, out IntPtr stmt, IntPtr tail);
    [LibraryImport(Lib, EntryPoint = "sqlite3_step")]
    public static partial int Step(IntPtr stmt);
    [LibraryImport(Lib, EntryPoint = "sqlite3_reset")]
    public static partial int Reset(IntPtr stmt);
    [LibraryImport(Lib, EntryPoint = "sqlite3_finalize")]
    public static partial int Finalize(IntPtr stmt);
    [LibraryImport(Lib, EntryPoint = "sqlite3_bind_int64")]
    public static partial int BindInt64(IntPtr stmt, int index, long value);
    [LibraryImport(Lib, EntryPoint = "sqlite3_bind_null")]
    public static partial int BindNull(IntPtr stmt, int index);
    [LibraryImport(Lib, EntryPoint = "sqlite3_bind_text")]
    public static partial int BindText(IntPtr stmt, int index, byte[] text, int nBytes, IntPtr destructor);
    [LibraryImport(Lib, EntryPoint = "sqlite3_column_int64")]
    public static partial long ColumnInt64(IntPtr stmt, int col);
    [LibraryImport(Lib, EntryPoint = "sqlite3_column_text")]
    public static partial IntPtr ColumnText(IntPtr stmt, int col);
    [LibraryImport(Lib, EntryPoint = "sqlite3_column_bytes")]
    public static partial int ColumnBytes(IntPtr stmt, int col);
    [LibraryImport(Lib, EntryPoint = "sqlite3_column_type")]
    public static partial int ColumnType(IntPtr stmt, int col);
    [LibraryImport(Lib, EntryPoint = "sqlite3_column_count")]
    public static partial int ColumnCount(IntPtr stmt);
    [LibraryImport(Lib, EntryPoint = "sqlite3_changes")]
    public static partial int Changes(IntPtr db);
    [LibraryImport(Lib, EntryPoint = "sqlite3_last_insert_rowid")]
    public static partial long LastInsertRowId(IntPtr db);
}

public sealed class SqliteException(string message, int code = 0) : Exception(message)
{
    // SQLITE_CORRUPT and SQLITE_NOTADB: the file itself is broken, so trying again won't help.
    public bool IsDamaged => (code & 0xFF) is 11 or 26;
}

public sealed class Db : IDisposable
{
    const int SQLITE_OK = 0, SQLITE_ROW = 100, SQLITE_DONE = 101;
    const int OPEN_READWRITE = 0x2, OPEN_CREATE = 0x4, OPEN_FULLMUTEX = 0x10000;
    static readonly IntPtr Transient = new(-1);

    IntPtr _db;
    readonly Dictionary<string, IntPtr> _cache = [];

    public Db(string path)
    {
        Native.EnsureResolver();
        var rc = Native.Open(Utf8(path), out _db, OPEN_READWRITE | OPEN_CREATE | OPEN_FULLMUTEX, IntPtr.Zero);
        if (rc != SQLITE_OK) throw new SqliteException($"Couldn't open {path}: {Error()}");
        Native.BusyTimeout(_db, 3000);
    }

    static byte[] Utf8(string s)
    {
        var bytes = new byte[Encoding.UTF8.GetByteCount(s) + 1];
        Encoding.UTF8.GetBytes(s, 0, s.Length, bytes, 0);
        return bytes;
    }

    string Error() => _db == IntPtr.Zero ? "no database" : Marshal.PtrToStringUTF8(Native.ErrMsg(_db)) ?? "unknown error";

    IntPtr Statement(string sql, object?[] args)
    {
        if (!_cache.TryGetValue(sql, out var stmt))
        {
            var bytes = Utf8(sql);
            int prepared = Native.Prepare(_db, bytes, bytes.Length, out stmt, IntPtr.Zero);
            if (prepared != SQLITE_OK) throw new SqliteException($"{Error()} in: {sql}", prepared);
            _cache[sql] = stmt;
        }
        Native.Reset(stmt);
        for (int i = 0; i < args.Length; i++)
        {
            int rc = args[i] switch
            {
                null => Native.BindNull(stmt, i + 1),
                string s => BindString(stmt, i + 1, s),
                bool b => Native.BindInt64(stmt, i + 1, b ? 1 : 0),
                int n => Native.BindInt64(stmt, i + 1, n),
                long n => Native.BindInt64(stmt, i + 1, n),
                _ => throw new ArgumentException($"Can't bind {args[i]!.GetType().Name}"),
            };
            if (rc != SQLITE_OK) throw new SqliteException(Error());
        }
        return stmt;
    }

    static int BindString(IntPtr stmt, int index, string s)
    {
        var bytes = Utf8(s);
        return Native.BindText(stmt, index, bytes, bytes.Length - 1, Transient);
    }

    public int Execute(string sql, params object?[] args)
    {
        var stmt = Statement(sql, args);
        int rc;
        while ((rc = Native.Step(stmt)) == SQLITE_ROW) { }
        Native.Reset(stmt);
        if (rc != SQLITE_DONE) throw new SqliteException($"{Error()} in: {sql}", rc);
        return Native.Changes(_db);
    }

    public long LastId => Native.LastInsertRowId(_db);

    public IEnumerable<Row> Query(string sql, params object?[] args)
    {
        var stmt = Statement(sql, args);
        var rows = new List<Row>();
        int rc;
        while ((rc = Native.Step(stmt)) == SQLITE_ROW) rows.Add(new Row(stmt));
        Native.Reset(stmt);
        if (rc != SQLITE_DONE) throw new SqliteException($"{Error()} in: {sql}", rc);
        return rows;
    }

    public long Scalar(string sql, params object?[] args)
    {
        foreach (var r in Query(sql, args)) return r.IsNull(0) ? 0 : r.Long(0);
        return 0;
    }

    public void Transaction(Action body)
    {
        Execute("BEGIN IMMEDIATE");
        try { body(); Execute("COMMIT"); }
        catch { Execute("ROLLBACK"); throw; }
    }

    public void Dispose()
    {
        foreach (var s in _cache.Values) Native.Finalize(s);
        _cache.Clear();
        if (_db != IntPtr.Zero) { Native.Close(_db); _db = IntPtr.Zero; }
    }

    // Values are copied out when the row is read, so a row stays valid after the statement moves on.
    public sealed class Row
    {
        readonly object?[] _values;

        internal Row(IntPtr stmt)
        {
            int n = Native.ColumnCount(stmt);
            _values = new object?[n];
            for (int i = 0; i < n; i++)
            {
                _values[i] = Native.ColumnType(stmt, i) switch
                {
                    1 => Native.ColumnInt64(stmt, i),
                    3 => Marshal.PtrToStringUTF8(Native.ColumnText(stmt, i), Native.ColumnBytes(stmt, i)),
                    5 => null,
                    _ => Native.ColumnInt64(stmt, i),
                };
            }
        }

        public bool IsNull(int i) => _values[i] is null;
        public long Long(int i) => _values[i] is long l ? l : 0;
        public int Int(int i) => (int)Long(i);
        public string Text(int i) => _values[i] as string ?? "";
        public string? TextOrNull(int i) => _values[i] as string;
    }
}
