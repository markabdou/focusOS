using System.Runtime.InteropServices;

using System.Text.Json;

namespace FocusOS;

// Windows includes SQLite. Store one JSON document per mode, ordered by creation.
public sealed partial class ModeStore : IDisposable
{
    readonly object gate = new();
    IntPtr db;
    delegate int Row(IntPtr context, int count, IntPtr values, IntPtr names);
    [DllImport("winsqlite3", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int sqlite3_open16(string file, out IntPtr db);
    [DllImport("winsqlite3")] static extern int sqlite3_close(IntPtr db);
    [DllImport("winsqlite3")] static extern int sqlite3_exec(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, Row? row, IntPtr context, IntPtr error);
    [DllImport("winsqlite3")] static extern int sqlite3_changes(IntPtr db);

    public ModeStore(string directory)
    {
        Directory.CreateDirectory(directory);
        if (sqlite3_open16(Path.Combine(directory, "focus.db"), out db) != 0)
            throw new IOException("Could not open FocusOS database.");
        Exec("PRAGMA busy_timeout=3000; CREATE TABLE IF NOT EXISTS preferences(name TEXT PRIMARY KEY,value TEXT NOT NULL); CREATE TABLE IF NOT EXISTS modes(id TEXT PRIMARY KEY, document TEXT NOT NULL)");
    }
    void Exec(string sql, Row? row = null)
    {
        if (db == IntPtr.Zero || sqlite3_exec(db, sql, row, 0, 0) != 0)
            throw new IOException("Could not access your modes.");
    }
    public List<Mode> List()
    {
        lock (gate)
        {
            List<string> documents = [];
            Exec("SELECT document FROM modes ORDER BY rowid", (_, _, values, _) =>
            {
                documents.Add(Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(values))!);
                return 0;
            });
            return documents.Select(doc => JsonSerializer.Deserialize<Mode>(Convert.FromHexString(doc))!).ToList();
        }
    }
    public Mode? Get(Guid id) => List().Find(m => m.Id == id);
    public Mode? Save(Draft draft, Guid? id)
    {
        var mode = new Mode(id ?? Guid.NewGuid(), draft.Name, draft.Accent, draft.Actions);
        // Only generated GUIDs and hexadecimal literals enter SQL.
        string data = Convert.ToHexString(JsonSerializer.SerializeToUtf8Bytes(mode));
        lock (gate)
        {
            Exec(id == null ? $"INSERT INTO modes VALUES('{mode.Id}', '{data}')"
                : $"UPDATE modes SET document='{data}' WHERE id='{mode.Id}'");
            return sqlite3_changes(db) > 0 ? mode : null;
        }
    }
    public bool Delete(Guid id)
    {
        lock (gate)
        {
            Exec($"DELETE FROM modes WHERE id='{id}'");
            return sqlite3_changes(db) > 0;
        }
    }
    public void Dispose() { lock (gate) { if (db != 0) sqlite3_close(db); db = 0; } }
}
