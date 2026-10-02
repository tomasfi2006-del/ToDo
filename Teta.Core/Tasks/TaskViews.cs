using System.Globalization;
using Teta.Models;

namespace Teta.Tasks;

public enum ViewKind { Inbox, Today, Upcoming, Anytime, Someday, Logbook, Trash }

/// <summary>A run of tasks in a list, under a heading when <see cref="Title"/> is set.</summary>
public sealed record TaskSection(string Key, string? Title, bool IsEvening, IReadOnlyList<TodoItem> Items);

/// <summary>
/// Which tasks each list shows, and in what sections. Each task is in exactly one list: its
/// "Quando" list while open, and also on the day it was completed (struck through, like Things);
/// from the next day on, the Logbook. Trashed tasks are only in the Trash.
/// </summary>
public static class TaskViews
{
    public static bool IsOpen(TodoItem item) => !item.IsDone && !item.IsTrashed;

    /// <summary>Shown in its "Quando" list: open, or completed today.</summary>
    public static bool IsInLists(TodoItem item, DateOnly today) =>
        !item.IsTrashed && (!item.IsDone || item.CompletedOn >= today);

    /// <summary>Completed before today. A completed task with no recorded day counts as old.</summary>
    public static bool IsInLogbook(TodoItem item, DateOnly today) =>
        !item.IsTrashed && item.IsDone && !(item.CompletedOn >= today);

    /// <summary>The list a task shows in: its "Quando", except that a scheduled task moves to Today when its day comes.</summary>
    public static ViewKind ViewOf(TodoItem item, DateOnly today) => item.When switch
    {
        WhenKind.Today => ViewKind.Today,
        WhenKind.Upcoming => item.ScheduledDate is not { } day ? ViewKind.Anytime
            : day <= today ? ViewKind.Today
            : ViewKind.Upcoming,
        WhenKind.Anytime => ViewKind.Anytime,
        WhenKind.Someday => ViewKind.Someday,
        _ => ViewKind.Inbox,
    };

    public static bool Shows(ViewKind view, TodoItem item, DateOnly today) => view switch
    {
        ViewKind.Trash => item.IsTrashed,
        ViewKind.Logbook => IsInLogbook(item, today),
        _ => IsInLists(item, today) && ViewOf(item, today) == view,
    };

    /// <summary>
    /// The sections of <paramref name="view"/>. Lists keep creation order: Today puts evening tasks
    /// under "Esta noite", Upcoming groups by day. The Logbook groups by the day tasks were completed
    /// and the Trash lists the latest first. Empty sections are left out.
    /// </summary>
    public static IReadOnlyList<TaskSection> Sections(IEnumerable<TodoItem> items, ViewKind view, DateOnly today)
    {
        var shown = items.Where(i => Shows(view, i, today)).ToList();
        switch (view)
        {
            case ViewKind.Today:
                var sections = new List<TaskSection>(2);
                var day = shown.Where(i => !i.IsEvening).ToList();
                var evening = shown.Where(i => i.IsEvening).ToList();
                if (day.Count > 0)
                    sections.Add(new("today", null, false, day));
                if (evening.Count > 0)
                    sections.Add(new("evening", "Esta noite", true, evening));
                return sections;

            case ViewKind.Upcoming:
                return shown
                    .GroupBy(i => i.ScheduledDate!.Value)
                    .OrderBy(g => g.Key)
                    .Select(g => new TaskSection(
                        g.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        PtDates.Capitalize(PtDates.Relative(g.Key, today, longForm: true)),
                        false,
                        g.ToList()))
                    .ToList();

            case ViewKind.Logbook:
                return shown
                    .OrderByDescending(i => i.CompletedAt ?? DateTimeOffset.MinValue)
                    .GroupBy(i => i.CompletedOn)
                    .Select(g => new TaskSection(
                        g.Key is { } done ? done.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "undated",
                        g.Key is { } d ? PtDates.Capitalize(PtDates.Relative(d, today, longForm: true)) : "Sem data",
                        false,
                        g.ToList()))
                    .ToList();

            case ViewKind.Trash:
                shown = shown.OrderByDescending(i => i.TrashedAt ?? DateTimeOffset.MinValue).ToList();
                return shown.Count > 0 ? [new TaskSection("all", null, false, shown)] : [];

            default:
                return shown.Count > 0 ? [new TaskSection("all", null, false, shown)] : [];
        }
    }

    /// <summary>Open tasks in the Inbox and in Today, for the badges.</summary>
    public static (int Inbox, int Today) Counts(IEnumerable<TodoItem> items, DateOnly today)
    {
        int inbox = 0, todays = 0;
        foreach (var item in items)
        {
            if (!IsOpen(item))
                continue;
            switch (ViewOf(item, today))
            {
                case ViewKind.Inbox: inbox++; break;
                case ViewKind.Today: todays++; break;
            }
        }
        return (inbox, todays);
    }
}
