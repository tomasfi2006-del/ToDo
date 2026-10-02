using Teta.Models;

namespace Teta.Tasks;

/// <summary>
/// Translates between the "Quando" choices shown to the user and how a task stores them
/// (<see cref="TodoItem.When"/>, <see cref="TodoItem.IsEvening"/>, <see cref="TodoItem.ScheduledDate"/>),
/// and keeps the rule that a task in a list is never in the Inbox, as in Things.
/// Creating and editing both go through here, so the rules live in one place.
/// </summary>
public static class TaskSchedule
{
    /// <summary>What a choice means for a task. A picked day of today (or none) means Today.</summary>
    public static (WhenKind When, bool IsEvening, DateOnly? ScheduledDate) Resolve(WhenChoice choice, DateOnly? date, DateOnly today) => choice switch
    {
        WhenChoice.Today => (WhenKind.Today, false, null),
        WhenChoice.Evening => (WhenKind.Today, true, null),
        WhenChoice.Tomorrow => (WhenKind.Upcoming, false, today.AddDays(1)),
        WhenChoice.Date when date is { } day && day > today => (WhenKind.Upcoming, false, day),
        WhenChoice.Date => (WhenKind.Today, false, null),
        WhenChoice.Anytime => (WhenKind.Anytime, false, null),
        WhenChoice.Someday => (WhenKind.Someday, false, null),
        _ => (WhenKind.Inbox, false, null),
    };

    /// <summary>Gives a task the choice. Choosing the Inbox takes it out of its list.</summary>
    public static void Apply(TodoItem item, WhenChoice choice, DateOnly? date, DateOnly today)
    {
        (item.When, item.IsEvening, item.ScheduledDate) = Resolve(choice, date, today);
        if (item.When == WhenKind.Inbox)
            item.ProjectId = null;
    }

    /// <summary>Puts a task in a list, or takes it out with null. A task leaving the Inbox for a list becomes "A qualquer altura".</summary>
    public static void AssignProject(TodoItem item, Guid? projectId)
    {
        item.ProjectId = projectId;
        if (projectId is not null && item.When == WhenKind.Inbox)
            item.When = WhenKind.Anytime;
    }

    /// <summary>The choice that describes a task as it is now, with the day when that choice is <see cref="WhenChoice.Date"/>.</summary>
    public static (WhenChoice Choice, DateOnly? Date) ChoiceOf(TodoItem item, DateOnly today) => item.When switch
    {
        WhenKind.Today => (item.IsEvening ? WhenChoice.Evening : WhenChoice.Today, null),
        WhenKind.Upcoming when item.ScheduledDate is { } day =>
            day <= today ? (WhenChoice.Today, null)
            : day == today.AddDays(1) ? (WhenChoice.Tomorrow, null)
            : (WhenChoice.Date, day),
        WhenKind.Upcoming or WhenKind.Anytime => (WhenChoice.Anytime, null),
        WhenKind.Someday => (WhenChoice.Someday, null),
        _ => (WhenChoice.Inbox, null),
    };
}
