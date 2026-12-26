using System.Text.Json;

namespace FocusOS;

public record WidgetPlacement(bool Drag = false, int Right = 0, int Top = 0);
public record Todo(Guid Id, string Text, bool Done);
public record Change(string Op, Guid? Id = null, string? Text = null, bool? Done = null);

public sealed partial class ModeStore
{
    public event Action? Changed;
    internal void Notify() => Changed?.Invoke();

    string? ReadValue(string key)
    {
        string? value = null;
        Exec($"SELECT value FROM preferences WHERE name='{key}'", (_, _, row, _) =>
        {
            value = System.Runtime.InteropServices.Marshal.PtrToStringUTF8(System.Runtime.InteropServices.Marshal.ReadIntPtr(row));
            return 0;
        });
        return value;
    }
    public bool ShowWidget
    {
        get { lock (gate) return ReadValue("widget") != "0"; }
        set { lock (gate) Exec($"INSERT OR REPLACE INTO preferences VALUES ('widget','{(value ? 1 : 0)}')"); Notify(); }
    }
    public WidgetPlacement Placement
    {
        get
        {
            lock (gate)
            {
                var hex = ReadValue("placement");
                return hex == null ? new() : JsonSerializer.Deserialize<WidgetPlacement>(Convert.FromHexString(hex)) ?? new();
            }
        }
        set
        {
            var data = Convert.ToHexString(JsonSerializer.SerializeToUtf8Bytes(value));
            lock (gate) Exec($"INSERT OR REPLACE INTO preferences VALUES ('placement','{data}')");
            Notify();
        }
    }

    public List<Todo> Tasks()
    {
        lock (gate)
        {
            var hex = ReadValue("tasks");
            return hex == null ? [] : JsonSerializer.Deserialize<List<Todo>>(Convert.FromHexString(hex))!;
        }
    }
    public List<Todo> Apply(Change change)
    {
        List<Todo> list;
        lock (gate)
        {
            list = Tasks();
            int i = list.FindIndex(t => t.Id == change.Id);
            string text = change.Text?.Trim() ?? "";
            if (change.Op is "add" or "rename" && (text.Length is 0 or > 180 || text.Any(char.IsControl)))
                throw new ArgumentException("Use 1 to 180 characters for the task.");
            if (i < 0 && change.Op != "add") throw new ArgumentException("Task no longer exists.");
            switch (change.Op)
            {
                case "add": list.Add(new(Guid.NewGuid(), text, false)); break;
                case "rename": list[i] = list[i] with { Text = text }; break;
                case "check" when change.Done.HasValue: list[i] = list[i] with { Done = change.Done.Value }; break;
                case "delete": list.RemoveAt(i); break;
                case "up" when i > 0: (list[i], list[i - 1]) = (list[i - 1], list[i]); break;
                case "down" when i + 1 < list.Count: (list[i], list[i + 1]) = (list[i + 1], list[i]); break;
                default: throw new ArgumentException("Invalid task change.");
            }
            var data = Convert.ToHexString(JsonSerializer.SerializeToUtf8Bytes(list));
            Exec($"INSERT OR REPLACE INTO preferences VALUES('tasks','{data}')");
        }
        Notify();
        return list;
    }
}
