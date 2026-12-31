using System.Security.Cryptography;
using System.Text;

namespace GameHub.Core;

public enum CardKind { Note, Key }

/// <summary>A note or a key on a board. Places are in the units of the board, whatever the size of the bar.</summary>
public sealed class BoardCard
{
    public required string Id { get; set; }
    public CardKind Kind { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 210;
    public string Color { get; set; } = "";
    /// <summary>What a key is for.</summary>
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>The key itself, encrypted by <see cref="Secret"/>.</summary>
    public string? Locked { get; set; }
}

public sealed class BoardData
{
    /// <summary>The last one is on top.</summary>
    public List<BoardCard> Cards { get; set; } = [];
    /// <summary>The drawing, in ink serialized format.</summary>
    public byte[]? Ink { get; set; }
}

public sealed class TaskItem
{
    public required string Id { get; set; }
    public required string Text { get; set; }
    /// <summary>The day it was meant for.</summary>
    public DateOnly Day { get; set; }
    /// <summary>The day it was ticked. Null while it is pending.</summary>
    public DateOnly? Done { get; set; }
    /// <summary>Comes back every day, from <see cref="Day"/> on.</summary>
    public bool Daily { get; set; }
    /// <summary>The days a daily task was ticked.</summary>
    public List<DateOnly> DoneOn { get; set; } = [];
}

/// <summary>What the user writes in the hub, by section. Kept apart from the settings, which are saved far more often.</summary>
public sealed class NotesData
{
    public Dictionary<string, BoardData> Boards { get; set; } = [];
    public Dictionary<string, List<TaskItem>> Tasks { get; set; } = [];

    public BoardData BoardFor(string section)
    {
        if (!Boards.TryGetValue(section, out var value)) Boards[section] = value = new BoardData();
        return value;
    }

    public List<TaskItem> TasksFor(string section)
    {
        if (!Tasks.TryGetValue(section, out var value)) Tasks[section] = value = [];
        return value;
    }

    /// <summary>What is written in these sections and holds all those words. Of a key, only what it is for: never the key.</summary>
    public List<(string Section, string Text)> Find(IEnumerable<string> sections, string text)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Library.Fold).Where(w => w.Length > 0).ToList();
        if (words.Count == 0) return [];
        return sections.SelectMany(id =>
            Boards.GetValueOrDefault(id)?.Cards.Select(c => (id, c.Kind == CardKind.Key ? c.Title : c.Text))
            ?? Tasks.GetValueOrDefault(id)?.Where(t => t.Daily || t.Done is null).Select(t => (id, t.Text)) ?? [])
            .Where(x => Library.Fold(x.Item2) is var said && words.All(w => said.Contains(w, StringComparison.Ordinal))).ToList();
    }

    public void Forget(string section)
    {
        Boards.Remove(section);
        Tasks.Remove(section);
    }
}

/// <summary>Which tasks belong to a day. What was left pending moves on to today by itself.</summary>
public static class DayTasks
{
    /// <summary>Pending ones first; each group keeps the order of the list.</summary>
    public static List<TaskItem> On(IEnumerable<TaskItem> tasks, DateOnly day, DateOnly today) =>
        tasks.Where(t => t.Daily ? day >= t.Day && (day >= today || t.DoneOn.Contains(day)) : DayOf(t, today) == day).OrderBy(t => IsDone(t, day)).ToList();

    public static bool IsDone(TaskItem task, DateOnly day) => task.Daily ? task.DoneOn.Contains(day) : task.Done is not null;

    public static DateOnly DayOf(TaskItem task, DateOnly today) => task.Done ?? (task.Day < today ? today : task.Day);

    public static TaskItem? Add(List<TaskItem> tasks, string text, DateOnly day, bool daily = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var task = new TaskItem { Id = Guid.NewGuid().ToString("N"), Text = text.Trim(), Day = day, Daily = daily };
        tasks.Add(task);
        return task;
    }

    /// <summary>A task planned for later and ticked today stays on its day. A daily one is only ticked for the day in view.</summary>
    public static void Tick(TaskItem task, bool done, DateOnly today, DateOnly? view = null)
    {
        if (!task.Daily) { task.Done = !done ? null : task.Day > today ? task.Day : today; return; }
        var day = view ?? today;
        task.DoneOn.Remove(day);
        if (done) task.DoneOn.Add(day);
    }

    /// <summary>Makes a task come back every day, or belong only to today. What was ticked today stays ticked.</summary>
    public static void Repeat(TaskItem task, bool daily, DateOnly today)
    {
        if (task.Daily == daily) return;
        if (daily)
        {
            task.DoneOn = task.Done is { } done ? [done] : [];
            if (task.Day > today) task.Day = today;
            task.Done = null;
        }
        else
        {
            task.Done = task.DoneOn.Contains(today) ? today : null;
            task.DoneOn = [];
            task.Day = today;
        }
        task.Daily = daily;
    }

    /// <summary>Moves a task past the next one that is shown with it.</summary>
    public static void Step(List<TaskItem> tasks, IReadOnlyList<TaskItem> shown, TaskItem task, int by)
    {
        var at = Array.IndexOf(shown.ToArray(), task);
        if (at < 0 || at + by < 0 || at + by >= shown.Count) return;
        var target = tasks.IndexOf(shown[at + by]);
        tasks.Remove(task);
        tasks.Insert(target, task);
    }
}

/// <summary>Encrypts keys for this Windows account, so that the file alone does not give them away.</summary>
public static class Secret
{
    public static string? Lock(string text) =>
        text.Length == 0 ? null : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser));

    /// <summary>Null when it was encrypted by another account or on another PC.</summary>
    public static string? Unlock(string? locked)
    {
        if (string.IsNullOrEmpty(locked)) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(locked), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is CryptographicException or FormatException) { return null; }
    }
}
