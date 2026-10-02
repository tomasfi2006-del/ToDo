using Teta.Models;

namespace Teta.Tasks;

/// <summary>
/// Subtasks: tasks that belong to another task (<see cref="TodoItem.ParentId"/>), one level deep.
/// A subtask has its own "Quando", deadline, tags and checklists, and always its parent's list.
/// </summary>
public static class Subtasks
{
    public static IEnumerable<TodoItem> ChildrenOf(IEnumerable<TodoItem> items, TodoItem parent) =>
        items.Where(i => i.ParentId == parent.Id);

    public static TodoItem? ParentOf(IEnumerable<TodoItem> items, TodoItem child) =>
        child.ParentId is { } id ? items.FirstOrDefault(i => i.Id == id) : null;

    /// <summary>Whether <paramref name="child"/> can become a subtask of <paramref name="parent"/>: one level, no loops.</summary>
    public static bool CanNest(IEnumerable<TodoItem> items, TodoItem child, TodoItem parent) =>
        child != parent && parent.ParentId is null && !ChildrenOf(items, child).Any();

    /// <summary>Makes <paramref name="child"/> a subtask of <paramref name="parent"/>, or a task of its own with null. It takes the parent's list.</summary>
    public static void SetParent(TodoItem child, TodoItem? parent)
    {
        child.ParentId = parent?.Id;
        if (parent is not null)
            TaskSchedule.AssignProject(child, parent.ProjectId);
    }

    /// <summary>A new subtask: it starts with its parent's "Quando" and list, so it shows where the parent does.</summary>
    public static TodoItem Create(TodoItem parent, string title, DateTimeOffset now) => new()
    {
        CreatedAt = now,
        Title = title.Trim(),
        When = parent.When,
        IsEvening = parent.IsEvening,
        ScheduledDate = parent.ScheduledDate,
        ProjectId = parent.ProjectId,
        ParentId = parent.Id,
    };

    /// <summary>Completes a task or opens it again. Completing a task completes its open subtasks; opening it leaves them.</summary>
    public static void SetDone(IEnumerable<TodoItem> items, TodoItem item, bool done, DateTimeOffset now)
    {
        item.SetDone(done, now);
        if (!done)
            return;
        foreach (var child in ChildrenOf(items, item).ToList())
            if (!child.IsDone && !child.IsTrashed)
                child.SetDone(true, now);
    }

    /// <summary>
    /// Whether a task has things to do inside it (subtasks, checklist items) and all are done. A task
    /// with none is never "finished" this way.
    /// </summary>
    public static bool AllPartsDone(IEnumerable<TodoItem> items, TodoItem task)
    {
        var children = ChildrenOf(items, task).Where(c => !c.IsTrashed).ToList();
        var ticks = task.Checklists.SelectMany(c => c.Items).ToList();
        return children.Count + ticks.Count > 0 && children.All(c => c.IsDone) && ticks.All(t => t.IsDone);
    }

    /// <summary>
    /// Completes <paramref name="task"/> if it is open and every subtask and checklist item in it is
    /// done. Call it when a subtask is completed (with its parent) or a checklist changes.
    /// </summary>
    public static bool CompleteIfFinished(IEnumerable<TodoItem> items, TodoItem? task, DateTimeOffset now)
    {
        if (task is not { IsDone: false, IsTrashed: false } || !AllPartsDone(items, task))
            return false;
        SetDone(items, task, true, now);
        return true;
    }

    /// <summary>Sends a task and its subtasks to the trash. Returns every task that went.</summary>
    public static IReadOnlyList<TodoItem> Trash(IEnumerable<TodoItem> items, TodoItem item, DateTimeOffset now)
    {
        var trashed = new List<TodoItem>();
        foreach (var t in ChildrenOf(items, item).Prepend(item).ToList())
        {
            if (t.IsTrashed)
                continue;
            t.MoveToTrash(now);
            trashed.Add(t);
        }
        return trashed;
    }

    /// <summary>Brings a task back from the trash with its subtasks; a subtask brings its parent back too.</summary>
    public static void Restore(IEnumerable<TodoItem> items, TodoItem item)
    {
        item.Restore();
        foreach (var child in ChildrenOf(items, item).ToList())
            if (child.IsTrashed)
                child.Restore();
        if (ParentOf(items, item) is { IsTrashed: true } parent)
            parent.Restore();
    }

    /// <summary>A task with its subtasks, for deleting for good.</summary>
    public static List<TodoItem> WithChildren(IEnumerable<TodoItem> items, TodoItem item) => ChildrenOf(items, item).Prepend(item).ToList();

    /// <summary>The subtasks follow their parent to its list.</summary>
    public static void FollowList(IEnumerable<TodoItem> items, TodoItem parent)
    {
        foreach (var child in ChildrenOf(items, parent).ToList())
            if (child.ProjectId != parent.ProjectId)
                TaskSchedule.AssignProject(child, parent.ProjectId);
    }

    /// <summary>
    /// Fixes what a file might hold: a parent that doesn't exist, is the task itself or is a
    /// subtask is dropped, and a subtask takes its parent's list.
    /// </summary>
    public static void Repair(IReadOnlyList<TodoItem> items)
    {
        var byId = items.ToDictionary(i => i.Id);
        foreach (var item in items)
            if (item.ParentId is { } id && (id == item.Id || !byId.TryGetValue(id, out var parent) || parent.ParentId is not null))
                item.ParentId = null;
        foreach (var item in items)
            if (item.ParentId is { } id && byId[id].ProjectId != item.ProjectId)
                TaskSchedule.AssignProject(item, byId[id].ProjectId);
    }

    /// <summary>Sets the labels rows show: each subtask's parent, and each parent's progress ("1/3", the trash left out).</summary>
    public static void Describe(IReadOnlyList<TodoItem> items)
    {
        var byId = items.ToDictionary(i => i.Id);
        var children = items.Where(i => i.ParentId is not null && !i.IsTrashed).ToLookup(i => i.ParentId!.Value);
        foreach (var item in items)
        {
            item.ParentName = item.ParentId is { } p && byId.TryGetValue(p, out var parent) ? parent.DisplayTitle : "";
            var own = children[item.Id].ToList();
            item.SubtaskSummary = own.Count == 0 ? "" : $"{own.Count(c => c.IsDone)}/{own.Count}";
        }
    }

    /// <summary>
    /// The tasks a view shows plus the subtasks of the parents among them, even when their own
    /// "Quando" puts them elsewhere; a completed subtask stays under its open parent, ticked. (The
    /// Logbook and the Trash only show what's there.)
    /// These are the rows <see cref="Arrange"/> lays out, and what the tag bar counts.
    /// </summary>
    public static IReadOnlyList<TodoItem> Gather(IReadOnlyList<TodoItem> shown, IEnumerable<TodoItem> all, ViewKind view, DateOnly today)
    {
        var list = shown.ToList();
        if (view is ViewKind.Logbook or ViewKind.Trash)
            return list;
        var listed = list.ToHashSet();
        var parents = list.Where(i => i.ParentId is null).Select(i => i.Id).ToHashSet();
        foreach (var child in all)
            if (child.ParentId is { } p && parents.Contains(p) && !listed.Contains(child) && !child.IsTrashed)
            {
                list.Add(child);
                listed.Add(child);
            }
        return list;
    }

    /// <summary>
    /// Arranges what <see cref="Gather"/> found so each subtask sits right under its parent.
    /// <paramref name="keep"/> filters the result (the tag filter). Returns the sections and which
    /// tasks sit under their parent.
    /// </summary>
    public static (IReadOnlyList<TaskSection> Sections, HashSet<TodoItem> Nested) Arrange(
        IReadOnlyList<TodoItem> gathered, ViewKind view, DateOnly today, Func<TodoItem, bool>? keep = null)
    {
        var list = keep is null ? gathered.ToList() : gathered.Where(keep).ToList();
        var ids = list.Select(i => i.Id).ToHashSet();
        var nested = list.Where(i => i.ParentId is { } p && ids.Contains(p)).ToHashSet();
        var roots = list.Where(i => !nested.Contains(i)).ToList();
        var under = nested.ToLookup(i => i.ParentId!.Value);
        // Subtasks keep their own order (dragged, or creation), wherever they were gathered from.
        var order = list.Select((item, index) => (item, index)).ToDictionary(p => p.item, p => p.index);

        var sections = TaskViews.Group(roots, view, today)
            .Select(s => s with
            {
                Items = s.Items.SelectMany(i => under[i.Id].OrderBy(c => c.Order).ThenBy(c => order[c]).Prepend(i)).ToList(),
            })
            .ToList();
        return (sections, nested);
    }
}
