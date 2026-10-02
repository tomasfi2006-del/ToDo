using Teta.Models;

namespace Teta.Tasks;

/// <summary>What happens to tasks when one of the user's lists goes away.</summary>
public static class ProjectOps
{
    /// <summary>
    /// Deletes <paramref name="project"/> from <paramref name="lists"/> and sends all its tasks, done
    /// or not, to the Trash. They leave the list on the way, so restoring one brings it back
    /// without a list. Returns how many tasks went to the Trash.
    /// </summary>
    public static int Delete(Project project, ICollection<Project> lists, IEnumerable<TodoItem> items, DateTimeOffset now)
    {
        var trashed = 0;
        foreach (var item in items)
        {
            if (item.ProjectId != project.Id)
                continue;
            item.ProjectId = null;
            if (!item.IsTrashed)
            {
                item.MoveToTrash(now);
                trashed++;
            }
        }
        lists.Remove(project);
        return trashed;
    }
}
