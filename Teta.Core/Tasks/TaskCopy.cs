using Teta.Models;

namespace Teta.Tasks;

/// <summary>Making new tasks out of old ones: the next of a repeating task, and "Duplicar".</summary>
public static class TaskCopy
{
    /// <summary>
    /// A new task with what <paramref name="source"/> says about itself (title, notes, tags, list,
    /// deadline, favorite) and its checklists unticked. Nothing about where it is planned, done or trashed.
    /// </summary>
    public static TodoItem Fresh(TodoItem source, DateTimeOffset now, Guid? parentId = null, Guid? repeatedFrom = null)
    {
        var copy = new TodoItem
        {
            CreatedAt = now,
            RepeatedFrom = repeatedFrom,
            Title = source.Title,
            Notes = source.Notes,
            Tags = source.Tags,
            IsFavorite = source.IsFavorite,
            ParentId = parentId,
            Deadline = source.Deadline,
            ProjectId = source.ProjectId,
        };
        foreach (var checklist in source.Checklists)
        {
            var fresh = new Checklist { Title = checklist.Title };
            foreach (var item in checklist.Items)
                fresh.Items.Add(new ChecklistItem { Text = item.Text });
            copy.Checklists.Add(fresh);
        }
        return copy;
    }

    /// <summary>
    /// "Duplicar": the task again, planned the same way and in the same list, with copies of its
    /// subtasks under it, right after it. A subtask is copied as one more subtask of its parent.
    /// Reminders and the repeat don't come along. The copy of the task comes first.
    /// </summary>
    public static IReadOnlyList<TodoItem> Duplicate(IEnumerable<TodoItem> items, TodoItem source, DateTimeOffset now)
    {
        var copy = Fresh(source, now, source.ParentId);
        (copy.When, copy.IsEvening, copy.ScheduledDate) = (source.When, source.IsEvening, source.ScheduledDate);
        copy.Order = source.Order;
        var copies = new List<TodoItem> { copy };
        if (!source.IsSubtask)
            foreach (var child in Subtasks.ChildrenOf(items, source).Where(c => !c.IsTrashed).OrderBy(c => c.Order))
            {
                var childCopy = Fresh(child, now, copy.Id);
                (childCopy.When, childCopy.IsEvening, childCopy.ScheduledDate) = (child.When, child.IsEvening, child.ScheduledDate);
                childCopy.Order = child.Order;
                copies.Add(childCopy);
            }
        return copies;
    }
}
