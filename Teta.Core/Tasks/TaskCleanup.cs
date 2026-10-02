using Teta.Models;

namespace Teta.Tasks;

/// <summary>
/// The trash empties itself: a task in it for more than 30 days goes for good. Completed tasks
/// are never removed, so the Logbook keeps every one. A favorite, or a subtask of one, stays.
/// </summary>
public static class TaskCleanup
{
    public const int TrashDays = 30;

    public static List<TodoItem> Expired(IEnumerable<TodoItem> items, DateTimeOffset now, int days = TrashDays)
    {
        var cutoff = now.AddDays(-days);
        var all = items.ToList();
        var favParents = all.Where(i => i.IsFavorite).Select(i => i.Id).ToHashSet();

        return all.Where(i =>
            i.IsTrashed &&
            !i.IsFavorite &&
            !(i.ParentId is { } parentId && favParents.Contains(parentId)) &&
            (i.TrashedAt ?? i.CreatedAt) is { } trashedAt && trashedAt < cutoff).ToList();
    }
}
