using Teta.Models;

namespace Teta.Tasks;

/// <summary>What a task was like before a change, to put it back: where it lives, whether it's done or trashed.</summary>
public sealed record TaskSnapshot(
    TodoItem Item, WhenKind When, bool IsEvening, DateOnly? ScheduledDate, DateOnly? Deadline,
    bool IsDone, DateTimeOffset? CompletedAt, bool IsTrashed, DateTimeOffset? TrashedAt,
    Guid? ProjectId, Guid? ParentId, double Order, Guid? HeadingId)
{
    public static TaskSnapshot Of(TodoItem i) => new(
        i, i.When, i.IsEvening, i.ScheduledDate, i.Deadline, i.IsDone, i.CompletedAt, i.IsTrashed, i.TrashedAt,
        i.ProjectId, i.ParentId, i.Order, i.HeadingId);

    public void Restore()
    {
        Item.IsTrashed = IsTrashed;
        Item.TrashedAt = TrashedAt;
        Item.ProjectId = ProjectId;
        Item.HeadingId = HeadingId;
        Item.ParentId = ParentId;
        Item.When = When;
        Item.IsEvening = IsEvening;
        Item.ScheduledDate = ScheduledDate;
        Item.Deadline = Deadline;
        Item.Order = Order;
        Item.IsDone = IsDone;
        Item.CompletedAt = CompletedAt;
    }
}

/// <summary>One thing that can be undone, with the words that describe it ("Tarefa apagada.").</summary>
public sealed record UndoEntry(string Label, IReadOnlyList<TaskSnapshot> Before);

/// <summary>
/// The last few changes to tasks (deleting, completing, moving, rescheduling), each able to put
/// the tasks back as they were. Oldest ones fall off the end.
/// </summary>
public sealed class UndoStack
{
    private readonly List<UndoEntry> _entries = [];

    public UndoStack(int capacity = 30) => Capacity = capacity;

    public int Capacity { get; }

    public int Count => _entries.Count;

    public UndoEntry? Latest => _entries.Count > 0 ? _entries[^1] : null;

    /// <summary>Remembers <paramref name="items"/> as they are now, before a change called <paramref name="label"/>.</summary>
    public UndoEntry Remember(string label, IEnumerable<TodoItem> items)
    {
        var entry = new UndoEntry(label, items.Distinct().Select(TaskSnapshot.Of).ToList());
        _entries.Add(entry);
        if (_entries.Count > Capacity)
            _entries.RemoveAt(0);
        return entry;
    }

    /// <summary>
    /// Remembers that <paramref name="created"/> were just made: undoing puts them in the trash, the
    /// only way a change here can take a task away. <paramref name="before"/> are tasks changed
    /// along with it (taken before the change), put back too.
    /// </summary>
    public UndoEntry RememberCreated(string label, IEnumerable<TodoItem> created, DateTimeOffset now, IEnumerable<TaskSnapshot>? before = null)
    {
        var snapshots = (before ?? []).Concat(created.Distinct().Select(i => TaskSnapshot.Of(i) with { IsTrashed = true, TrashedAt = now })).ToList();
        var entry = new UndoEntry(label, snapshots);
        _entries.Add(entry);
        if (_entries.Count > Capacity)
            _entries.RemoveAt(0);
        return entry;
    }

    /// <summary>Puts the tasks of <paramref name="entry"/> back as they were; false if it was already undone or fell off.</summary>
    public bool Undo(UndoEntry entry)
    {
        if (!_entries.Remove(entry))
            return false;
        // Last first, so the parent's state wins over what its subtasks followed.
        foreach (var snapshot in entry.Before.Reverse())
            snapshot.Restore();
        return true;
    }

    /// <summary>Undoes the latest change. Null if there is nothing to undo.</summary>
    public UndoEntry? UndoLatest() => Latest is { } entry && Undo(entry) ? entry : null;

    public void Clear() => _entries.Clear();
}
