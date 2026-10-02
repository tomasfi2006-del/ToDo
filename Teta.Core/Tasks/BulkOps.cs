using Teta.Models;

namespace Teta.Tasks;

/// <summary>What the details pane does to several selected tasks at once.</summary>
public static class BulkOps
{
    /// <summary>All the selected tasks are done: the button reopens them; otherwise it completes them.</summary>
    public static bool AllDone(IReadOnlyCollection<TodoItem> selected) => selected.Count > 0 && selected.All(i => i.IsDone);

    /// <summary>Completes every selected task (with their open subtasks), or reopens them all.</summary>
    public static void SetDone(IEnumerable<TodoItem> all, IReadOnlyCollection<TodoItem> selected, bool done, DateTimeOffset now)
    {
        foreach (var item in selected.ToList())
            if (item.IsDone != done)
                Subtasks.SetDone(all, item, done, now);
    }

    /// <summary>Gives every selected task the same "Quando".</summary>
    public static void Choose(IReadOnlyCollection<TodoItem> selected, WhenChoice choice, DateOnly? date, DateOnly today)
    {
        foreach (var item in selected.ToList())
            TaskSchedule.Apply(item, choice, date, today);
    }

    /// <summary>The "Quando" the selected tasks share, or null when they differ.</summary>
    /// <summary>Puts the tasks in Today and moves a deadline that has passed to today (a later one stays).</summary>
    public static void Reschedule(IReadOnlyCollection<TodoItem> selected, DateOnly today)
    {
        Choose(selected, WhenChoice.Today, null, today);
        foreach (var item in selected)
            if (item.Deadline is { } d && d < today)
                item.Deadline = today;
    }

    public static WhenChoice? CommonChoice(IReadOnlyCollection<TodoItem> selected, DateOnly today)
    {
        var choices = selected.Select(i => TaskSchedule.ChoiceOf(i, today)).Distinct().ToList();
        return choices is [var only] ? only.Choice : null;
    }

    /// <summary>
    /// Puts every selected task in a list (or none). A selected subtask leaves its parent to go
    /// there; the subtasks of a selected task follow it.
    /// </summary>
    public static void AssignProject(IEnumerable<TodoItem> all, IReadOnlyCollection<TodoItem> selected, Guid? projectId)
    {
        var everyone = all.ToList();
        foreach (var item in selected.ToList())
        {
            if (item.IsSubtask && Subtasks.ParentOf(everyone, item)?.ProjectId != projectId)
                item.ParentId = null;
            TaskSchedule.AssignProject(item, projectId);
            Subtasks.FollowList(everyone, item);
        }
    }

    /// <summary>The list the selected tasks share, or null when they differ (or have none).</summary>
    public static Guid? CommonProject(IReadOnlyCollection<TodoItem> selected) =>
        selected.Select(i => i.ProjectId).Distinct().ToList() is [var only] ? only : null;

    public static void AddTag(IReadOnlyCollection<TodoItem> selected, string tag)
    {
        if (TagText.Split(tag).Count == 0)
            return;
        foreach (var item in selected.ToList())
            item.Tags = TagText.Add(item.Tags, tag);
    }

    public static void RemoveTag(IReadOnlyCollection<TodoItem> selected, string tag)
    {
        foreach (var item in selected.ToList())
            if (TagText.Has(item.Tags, tag))
                item.Tags = TagText.Remove(item.Tags, tag);
    }

    /// <summary>Every tag any selected task has, most common first.</summary>
    public static IReadOnlyList<string> TagsOf(IReadOnlyCollection<TodoItem> selected) => TaskViews.TagsIn(selected);

    /// <summary>Sends every selected task (and their subtasks) to the trash. Returns all that went, for "Desfazer".</summary>
    public static IReadOnlyList<TodoItem> Trash(IEnumerable<TodoItem> all, IReadOnlyCollection<TodoItem> selected, DateTimeOffset now)
    {
        var everyone = all.ToList();
        return selected.ToList().SelectMany(i => Subtasks.Trash(everyone, i, now)).ToList();
    }

    /// <summary>All selected tasks are favorited.</summary>
    public static bool AllFavorite(IReadOnlyCollection<TodoItem> selected) => selected.Count > 0 && selected.All(i => i.IsFavorite);

    /// <summary>Favorites or unfavorites every selected task.</summary>
    public static void SetFavorite(IReadOnlyCollection<TodoItem> selected, bool favorite)
    {
        foreach (var item in selected.ToList())
            item.IsFavorite = favorite;
    }
}
