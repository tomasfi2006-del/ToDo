using Teta.Models;

namespace Teta.Tasks;

/// <summary>
/// Reminders: a day and time for a task. While the app is open, a reminder that comes due is given
/// once (a Windows notification and a message in the app). One missed for longer than
/// <see cref="MissedAfter"/>, because the app was closed, is marked as given without a fuss.
/// </summary>
public static class TaskReminders
{
    /// <summary>The time a reminder gets when only its day is picked.</summary>
    public static readonly TimeOnly DefaultTime = new(9, 0);

    public static readonly TimeSpan MissedAfter = TimeSpan.FromHours(12);

    /// <summary>Open tasks whose reminder time has come and that haven't been reminded of it yet.</summary>
    public static List<TodoItem> Due(IEnumerable<TodoItem> items, DateTimeOffset now) =>
        items.Where(i => i.Reminder is { } at && at <= now && !(i.RemindedAt >= at) && !i.IsDone && !i.IsTrashed).ToList();

    /// <summary>Due recently enough to be worth a notification.</summary>
    public static bool IsRecent(TodoItem item, DateTimeOffset now) => item.Reminder is { } at && now - at <= MissedAfter;

    /// <summary>A day and a time on this computer's clock.</summary>
    public static DateTimeOffset At(DateOnly day, TimeOnly time) => new(day.ToDateTime(time));

    /// <summary>The reminder on another day, at the same time (or <see cref="DefaultTime"/> if there was none). No day: no reminder.</summary>
    public static DateTimeOffset? WithDay(DateTimeOffset? reminder, DateOnly? day) =>
        day is { } d ? At(d, reminder is { } r ? TimeOnly.FromDateTime(r.LocalDateTime) : DefaultTime) : null;

    /// <summary>
    /// The reminder at another time, on the same day. Without a day yet, the next time that time
    /// comes: today if it's still ahead, tomorrow otherwise.
    /// </summary>
    public static DateTimeOffset? WithTime(DateTimeOffset? reminder, TimeOnly? time, DateTimeOffset now)
    {
        if (time is not { } t)
            return reminder;
        if (reminder is { } r)
            return At(DateOnly.FromDateTime(r.LocalDateTime), t);
        var today = DateOnly.FromDateTime(now.LocalDateTime);
        var at = At(today, t);
        return at > now ? at : At(today.AddDays(1), t);
    }

    /// <summary>"Hoje, 09:00", "Amanhã, 18:30", "sex, 9 out, 09:00".</summary>
    public static string Describe(DateTimeOffset reminder, DateOnly today)
    {
        var local = reminder.LocalDateTime;
        return $"{PtDates.Relative(DateOnly.FromDateTime(local), today)}, {local:HH:mm}";
    }
}
