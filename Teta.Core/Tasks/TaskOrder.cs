using Teta.Models;

namespace Teta.Tasks;

/// <summary>
/// The order tasks are dragged into, and what dropping them somewhere means. Lists show tasks by
/// <see cref="TodoItem.Order"/>; a moved task takes a value between its new neighbours.
/// </summary>
public static class TaskOrder
{
    /// <summary>Gives tasks without an order (older files) one in the order they come, after the rest.</summary>
    public static void Repair(IReadOnlyList<TodoItem> items)
    {
        var next = items.Where(i => !double.IsNaN(i.Order)).Select(i => i.Order).DefaultIfEmpty(0).Max();
        foreach (var item in items)
            if (double.IsNaN(item.Order))
                item.Order = ++next;
    }

    /// <summary>The order for a task added now: after every other.</summary>
    public static double Last(IEnumerable<TodoItem> items) => items.Select(i => i.Order).DefaultIfEmpty(0).Max() + 1;

    /// <summary>Tasks in their dragged order (stable: equal orders keep the order they came in).</summary>
    public static List<TodoItem> Sort(IEnumerable<TodoItem> items) => items.OrderBy(i => i.Order).ToList();

    /// <summary>
    /// Puts <paramref name="moved"/> between <paramref name="after"/> and <paramref name="before"/>
    /// (either may be null at the ends). When there's no room left between them, every task is
    /// numbered again first, keeping the order.
    /// </summary>
    public static void Place(IEnumerable<TodoItem> all, TodoItem moved, TodoItem? after, TodoItem? before)
    {
        if (after is null && before is null || moved == after || moved == before)
            return;
        if (Gap(after, before) is not { } order)
        {
            var i = 0;
            foreach (var item in Sort(all))
                item.Order = ++i;
            order = Gap(after, before)!.Value;
        }
        moved.Order = order;
    }

    private static double? Gap(TodoItem? after, TodoItem? before)
    {
        var low = after?.Order ?? before!.Order - 2;
        var high = before?.Order ?? after!.Order + 2;
        var middle = (low + high) / 2;
        return high - low > 1e-9 && middle > low && middle < high ? middle : null;
    }

    /// <summary>Whether tasks can be dragged into another order in <paramref name="view"/>.</summary>
    public static bool CanReorder(ViewKind view) => view is not (ViewKind.Logbook or ViewKind.Trash);

    /// <summary>Whether tasks can be dropped on <paramref name="view"/>'s item in the side menu.</summary>
    public static bool Accepts(ViewKind view) => view is not (ViewKind.Upcoming or ViewKind.Logbook);

    /// <summary>
    /// Drops tasks on a list of the side menu: a "Quando" list gives them that "Quando", one of
    /// the user's lists puts them in it. The Trash is the caller's (it needs "Desfazer").
    /// </summary>
    public static void Drop(IEnumerable<TodoItem> all, IReadOnlyCollection<TodoItem> items, ViewKind view, Guid? project, DateOnly today)
    {
        switch (view)
        {
            case ViewKind.Favorites:
                foreach (var item in items)
                    item.IsFavorite = true;
                break;
            case ViewKind.Inbox:
                BulkOps.Choose(items, WhenChoice.Inbox, null, today);
                break;
            case ViewKind.Today:
                BulkOps.Choose(items, WhenChoice.Today, null, today);
                break;
            case ViewKind.Anytime:
                BulkOps.Choose(items, WhenChoice.Anytime, null, today);
                break;
            case ViewKind.Someday:
                BulkOps.Choose(items, WhenChoice.Someday, null, today);
                break;
            case ViewKind.Project when project is not null:
                BulkOps.AssignProject(all, items, project);
                break;
        }
    }

    /// <summary>
    /// Drops tasks on another task: they become its subtasks, where that's allowed (one level).
    /// Returns those that did.
    /// </summary>
    public static IReadOnlyList<TodoItem> DropOnTask(IEnumerable<TodoItem> all, IReadOnlyCollection<TodoItem> items, TodoItem parent)
    {
        var everyone = all.ToList();
        var nested = new List<TodoItem>();
        foreach (var item in items)
        {
            if (!Subtasks.CanNest(everyone, item, parent))
                continue;
            Subtasks.SetParent(item, parent);
            nested.Add(item);
        }
        return nested;
    }
}
