using Teta.Models;

namespace Teta.Tasks;

/// <summary>
/// Identifies tasks that should be auto-deleted after 30 days:
/// Completed or trashed tasks that are NOT favorited and whose completion/trash date is older than the cutoff.
/// Open tasks and favorited tasks are NEVER deleted.
/// Also protects subtasks if their parent task is favorited.
/// </summary>
public static class TaskCleanup
{
    public static List<TodoItem> Expired(IEnumerable<TodoItem> items, DateTimeOffset now, int days = 30)
    {
        var cutoff = now.AddDays(-days);
        var all = items.ToList();
        var favParents = all.Where(i => i.IsFavorite).Select(i => i.Id).ToHashSet();

        return all.Where(i =>
        {
            if (i.IsFavorite)
                return false;

            // Never delete open tasks
            if (!i.IsDone && !i.IsTrashed)
                return false;

            // Protect subtask of a favorited parent
            if (i.ParentId is { } parentId && favParents.Contains(parentId))
                return false;

            if (i.IsDone)
            {
                var doneAt = i.CompletedAt ?? i.CreatedAt;
                if (doneAt is { } dt && dt < cutoff)
                    return true;
            }

            if (i.IsTrashed)
            {
                var trashedAt = i.TrashedAt ?? i.CreatedAt;
                if (trashedAt is { } tt && tt < cutoff)
                    return true;
            }

            return false;
        }).ToList();
    }
}
