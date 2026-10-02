using Teta.Models;

namespace Teta.Tasks;

/// <summary>What happens to tasks when one of the user's lists goes away, and other things done to a whole list.</summary>
public static class ProjectOps
{
    /// <summary>
    /// A task becomes a list: its subtasks become tasks of <paramref name="project"/> (open ones
    /// keep their day, or "A qualquer altura" if they had none), and the task itself goes to the Trash.
    /// Returns the subtasks that moved.
    /// </summary>
    public static IReadOnlyList<TodoItem> FromTask(IEnumerable<TodoItem> items, TodoItem task, Project project, DateTimeOffset now)
    {
        var moved = Subtasks.ChildrenOf(items, task).Where(c => !c.IsTrashed).ToList();
        foreach (var child in moved)
        {
            child.ParentId = null;
            TaskSchedule.AssignProject(child, project.Id);
        }
        task.MoveToTrash(now);
        return moved;
    }

    /// <summary>Completes every open task of <paramref name="project"/> (with its open subtasks). Returns all that were completed.</summary>
    public static IReadOnlyList<TodoItem> CompleteAll(IEnumerable<TodoItem> items, Project project, DateTimeOffset now)
    {
        var all = items.ToList();
        var open = all.Where(i => i.ProjectId == project.Id && TaskViews.IsOpen(i)).ToList();
        foreach (var task in open.Where(i => !i.IsSubtask))
            Subtasks.SetDone(all, task, true, now);
        foreach (var rest in open.Where(i => i.IsSubtask && !i.IsDone))
            rest.SetDone(true, now);
        return open;
    }

    /// <summary>
    /// Deletes <paramref name="project"/> from <paramref name="lists"/> and sends all its tasks, done
    /// or not, to the Trash. They leave the list on the way, so restoring one brings it back
    /// without a list. Returns how many tasks went to the Trash.
    /// </summary>
    public static int Delete(Project project, ICollection<Project> lists, IEnumerable<TodoItem> items, DateTimeOffset now, ICollection<Heading>? headings = null)
    {
        var trashed = 0;
        foreach (var item in items)
        {
            if (item.ProjectId != project.Id)
                continue;
            item.HeadingId = null;
            item.ProjectId = null;
            if (!item.IsTrashed)
            {
                item.MoveToTrash(now);
                trashed++;
            }
        }
        if (headings is not null)
            foreach (var heading in headings.Where(h => h.ProjectId == project.Id).ToList())
                headings.Remove(heading);
        lists.Remove(project);
        return trashed;
    }
}
