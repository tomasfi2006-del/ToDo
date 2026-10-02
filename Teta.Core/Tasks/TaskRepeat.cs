using Teta.Models;

namespace Teta.Tasks;

/// <summary>
/// Repeating tasks. Completing one makes the next: a copy (subtasks too, checklists unticked) due
/// one step after the day the completed one was due, or after today for a task without a day. The
/// rule moves to the new task, so each repeat happens once. Reopening the completed task takes the
/// new one back, as long as nothing in it has been done yet.
/// </summary>
public static class TaskRepeat
{
    /// <summary>The choices offered, in order.</summary>
    public static readonly IReadOnlyList<RepeatKind> Choices =
        [RepeatKind.None, RepeatKind.Daily, RepeatKind.Weekly, RepeatKind.Monthly, RepeatKind.Yearly];

    public static string Describe(RepeatKind kind) => kind switch
    {
        RepeatKind.Daily => "Todos os dias",
        RepeatKind.Weekly => "Todas as semanas",
        RepeatKind.Monthly => "Todos os meses",
        RepeatKind.Yearly => "Todos os anos",
        _ => "Não repetir",
    };

    /// <summary>
    /// The day the next one is due: steps of <see cref="TodoItem.Repeat"/> from the day this one was
    /// due (today if it had none), the first that comes after today. Missed repeats are skipped.
    /// </summary>
    public static DateOnly NextDay(TodoItem item, DateOnly today)
    {
        var due = Due(item, today);
        for (var step = 1; ; step++)
            if (Advance(due, item.Repeat, step) is var next && next > today)
                return next;
    }

    /// <summary>
    /// The tasks to add for <paramref name="done"/>, just completed: the next one first, then copies
    /// of its subtasks. Empty if it doesn't repeat (a subtask never does).
    /// </summary>
    public static IReadOnlyList<TodoItem> Next(IEnumerable<TodoItem> items, TodoItem done, DateOnly today, DateTimeOffset now)
    {
        if (!done.IsRepeating || done.IsSubtask)
            return [];
        var day = NextDay(done, today);
        var shift = day.DayNumber - Due(done, today).DayNumber;

        var next = Copy(done, day, shift, today, now, parentId: null, repeatedFrom: done.Id);
        next.Repeat = done.Repeat;
        var copies = new List<TodoItem> { next };
        foreach (var child in Subtasks.ChildrenOf(items, done).Where(c => !c.IsTrashed).OrderBy(c => c.Order))
            copies.Add(Copy(child, day, shift, today, now, parentId: next.Id, repeatedFrom: null));
        return copies;
    }

    /// <summary>
    /// What reopening <paramref name="reopened"/> takes back: the task its repeat made, with its
    /// subtasks, if none of it has been completed, ticked or trashed. Empty otherwise.
    /// </summary>
    public static IReadOnlyList<TodoItem> TakeBack(IEnumerable<TodoItem> items, TodoItem reopened)
    {
        var all = items as IReadOnlyCollection<TodoItem> ?? items.ToList();
        var next = all.FirstOrDefault(i => i.RepeatedFrom == reopened.Id);
        if (next is null)
            return [];
        var family = Subtasks.WithChildren(all, next);
        return family.All(Untouched) ? family : [];
    }

    private static bool Untouched(TodoItem item) =>
        !item.IsDone && !item.IsTrashed && item.Checklists.All(c => c.Items.All(i => !i.IsDone));

    private static DateOnly Due(TodoItem item, DateOnly today) =>
        item.When == WhenKind.Upcoming && item.ScheduledDate is { } day ? day : today;

    // Counted from the due day, so skipping missed repeats keeps the weekday or the day of the
    // month (the 31st becomes the last day of a shorter month).
    private static DateOnly Advance(DateOnly from, RepeatKind kind, int steps) => kind switch
    {
        RepeatKind.Daily => from.AddDays(steps),
        RepeatKind.Weekly => from.AddDays(7 * steps),
        RepeatKind.Monthly => from.AddMonths(steps),
        RepeatKind.Yearly => from.AddYears(steps),
        _ => from.AddDays(steps),
    };

    private static TodoItem Copy(TodoItem source, DateOnly day, int shift, DateOnly today, DateTimeOffset now, Guid? parentId, Guid? repeatedFrom)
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
            Deadline = source.Deadline?.AddDays(shift),
            // Same time on the clock, even across a change to or from summer time.
            Reminder = source.Reminder is { } r
                ? TaskReminders.At(DateOnly.FromDateTime(r.LocalDateTime).AddDays(shift), TimeOnly.FromDateTime(r.LocalDateTime))
                : null,
        };
        TaskSchedule.Apply(copy, WhenChoice.Date, day, today);
        TaskSchedule.AssignProject(copy, source.ProjectId);
        foreach (var checklist in source.Checklists)
        {
            var fresh = new Checklist { Title = checklist.Title };
            foreach (var item in checklist.Items)
                fresh.Items.Add(new ChecklistItem { Text = item.Text });
            copy.Checklists.Add(fresh);
        }
        return copy;
    }
}
