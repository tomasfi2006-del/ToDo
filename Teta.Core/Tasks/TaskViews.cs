using System.Globalization;
using Teta.Models;

namespace Teta.Tasks;

/// <summary>The built-in lists, plus <see cref="Project"/> for a list of the user's own.</summary>
public enum ViewKind { Favorites, Inbox, Today, Upcoming, Anytime, Someday, Logbook, Trash, Project }

/// <summary>A run of tasks in a list, under a heading when <see cref="Title"/> is set.</summary>
public sealed record TaskSection(string Key, string? Title, bool IsEvening, IReadOnlyList<TodoItem> Items);

/// <summary>
/// Which tasks each list shows, and in what sections. Each task is in exactly one "Quando" list:
/// while open, and also on the day it was completed (struck through, like Things); from the next
/// day on, the Logbook. A task in a list of the user's own also shows there. Trashed tasks are only
/// in the Trash.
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

    /// <summary>
    /// The "Quando" list a task shows in, except that a scheduled task moves to Today when its day
    /// comes. The Inbox only has tasks without a list.
    /// </summary>
    public static ViewKind ViewOf(TodoItem item, DateOnly today) => item.When switch
    {
        WhenKind.Today => ViewKind.Today,
        WhenKind.Upcoming => item.ScheduledDate is not { } day ? ViewKind.Anytime
            : day <= today ? ViewKind.Today
            : ViewKind.Upcoming,
        WhenKind.Anytime => ViewKind.Anytime,
        WhenKind.Someday => ViewKind.Someday,
        _ => item.ProjectId is null ? ViewKind.Inbox : ViewKind.Anytime,
    };

    /// <summary>
    /// An open task whose deadline is today or past comes to Today as well as staying in its own list,
    /// unless it is in the Inbox or "Algum dia" (not yet planned).
    /// </summary>
    public static bool PullsIntoToday(TodoItem item, DateOnly today) =>
        IsOpen(item) && item.Deadline is { } d && d <= today && ViewOf(item, today) is not (ViewKind.Inbox or ViewKind.Someday or ViewKind.Today);

    /// <summary>An open task whose deadline has passed: Today lists it first, under "Em atraso".</summary>
    public static bool IsOverdue(TodoItem item, DateOnly today) => IsOpen(item) && item.Deadline is { } d && d < today;

    /// <summary>Whether <paramref name="view"/> shows the task; for <see cref="ViewKind.Project"/>, the list <paramref name="project"/>.</summary>
    public static bool Shows(ViewKind view, TodoItem item, DateOnly today, Guid? project = null, DateOnly? logbookDay = null) => view switch
    {
        ViewKind.Trash => item.IsTrashed,
        ViewKind.Logbook => IsInLogbook(item, today) && (logbookDay is null || item.CompletedOn == logbookDay),
        ViewKind.Favorites => !item.IsTrashed && (!item.IsDone || item.CompletedOn >= today) && item.IsFavorite,
        ViewKind.Project => IsInLists(item, today) && project is not null && item.ProjectId == project,
        ViewKind.Today => (IsInLists(item, today) && ViewOf(item, today) == ViewKind.Today) || PullsIntoToday(item, today),
        _ => IsInLists(item, today) && ViewOf(item, today) == view,
    };

    /// <summary>The tasks <paramref name="view"/> shows, in their dragged order (see <see cref="TaskOrder"/>).</summary>
    public static List<TodoItem> InView(IEnumerable<TodoItem> items, ViewKind view, DateOnly today, Guid? project = null, DateOnly? logbookDay = null) =>
        TaskOrder.Sort(items.Where(i => Shows(view, i, today, project, logbookDay)));

    /// <summary>The sections of <paramref name="view"/>, as <see cref="Group"/> makes them.</summary>
    public static IReadOnlyList<TaskSection> Sections(IEnumerable<TodoItem> items, ViewKind view, DateOnly today, Guid? project = null, DateOnly? logbookDay = null, IReadOnlyList<Heading>? headings = null) =>
        Group(InView(items, view, today, project, logbookDay), view, today, headings);

    /// <summary>
    /// Puts the tasks of <paramref name="view"/> (see <see cref="InView"/>) in sections. Lists keep
    /// the order they're given: Today puts evening tasks under "Esta noite", Upcoming groups by day, and a
    /// list of the user's own puts scheduled and Someday tasks after the rest. The Logbook groups by
    /// the day tasks were completed and the Trash lists the latest first. Empty sections are left out.
    /// </summary>
    public static IReadOnlyList<TaskSection> Group(IReadOnlyList<TodoItem> shown, ViewKind view, DateOnly today, IReadOnlyList<Heading>? headings = null)
    {
        switch (view)
        {
            case ViewKind.Today:
                return NonEmpty(
                    new("overdue", "Em atraso", false, shown.Where(i => IsOverdue(i, today)).ToList()),
                    new("today", null, false, shown.Where(i => !IsOverdue(i, today) && !i.IsEvening).ToList()),
                    new("evening", "Esta noite", true, shown.Where(i => !IsOverdue(i, today) && i.IsEvening).ToList()));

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

            case ViewKind.Project:
            {
                // Tasks under a heading go in its section, whatever their day; the rest are as before.
                var known = headings ?? [];
                var loose = shown.Where(i => i.HeadingId is not { } id || known.All(h => h.Id != id)).ToList();
                var sections = NonEmpty(new TaskSection("now", null, false, loose.Where(i => ViewOf(i, today) is not (ViewKind.Upcoming or ViewKind.Someday)).ToList())).ToList();
                // A heading stays even with nothing under it, so tasks can be dropped on it.
                sections.AddRange(known.Select(h => new TaskSection($"{HeadingKeyPrefix}{h.Id}", h.Title, false, shown.Where(i => i.HeadingId == h.Id).ToList())));
                sections.AddRange(NonEmpty(
                    new TaskSection("scheduled", "Agendadas", false, loose.Where(i => ViewOf(i, today) == ViewKind.Upcoming).OrderBy(i => i.ScheduledDate).ToList()),
                    new TaskSection("someday", "Algum dia", false, loose.Where(i => ViewOf(i, today) == ViewKind.Someday).ToList())));
                return sections;
            }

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
                return NonEmpty(new TaskSection("all", null, false, shown.OrderByDescending(i => i.TrashedAt ?? DateTimeOffset.MinValue).ToList()));

            default:
                return NonEmpty(new TaskSection("all", null, false, shown));
        }
    }

    /// <summary>A section of a list that is a heading has a key made of this and the heading's id.</summary>
    public const string HeadingKeyPrefix = "h:";

    /// <summary>The heading a section's key names, if it is a heading's.</summary>
    public static Guid? HeadingOf(TaskSection section) =>
        section.Key.StartsWith(HeadingKeyPrefix, StringComparison.Ordinal) && Guid.TryParse(section.Key[HeadingKeyPrefix.Length..], out var id) ? id : null;

    /// <summary>Open tasks in the Inbox, in Today, and Favorites, for the badges.</summary>
    public static (int Inbox, int Today, int Favorites) Counts(IEnumerable<TodoItem> items, DateOnly today)
    {
        int inbox = 0, todays = 0, favorites = 0;
        foreach (var item in items)
        {
            if (!IsOpen(item))
                continue;
            if (item.IsFavorite)
                favorites++;
            if (PullsIntoToday(item, today))
                todays++;
            switch (ViewOf(item, today))
            {
                case ViewKind.Inbox: inbox++; break;
                case ViewKind.Today: todays++; break;
            }
        }
        return (inbox, todays, favorites);
    }

    /// <summary>For each list of the user's own: how many of its tasks are done, out of how many. The trash doesn't count.</summary>
    public static Dictionary<Guid, (int Done, int Total)> ListProgress(IEnumerable<TodoItem> items)
    {
        var progress = new Dictionary<Guid, (int Done, int Total)>();
        foreach (var item in items)
        {
            if (item.IsTrashed || item.ProjectId is not { } id)
                continue;
            var (done, total) = progress.GetValueOrDefault(id);
            progress[id] = (done + (item.IsDone ? 1 : 0), total + 1);
        }
        return progress;
    }

    /// <summary>
    /// The tags used by <paramref name="items"/>, without the '#': the most used first, ties in
    /// alphabetical order. Spellings that differ only in case or accents count as one tag.
    /// </summary>
    public static IReadOnlyList<string> TagsIn(IEnumerable<TodoItem> items) => TagCounts(items).Select(t => t.Name).ToList();

    /// <summary>The tags of <see cref="TagsIn"/>, each with how many of <paramref name="items"/> have it.</summary>
    public static IReadOnlyList<(string Name, int Count)> TagCounts(IEnumerable<TodoItem> items)
    {
        var tags = new Dictionary<string, (string Name, int Count)>();
        foreach (var item in items)
            foreach (var tag in TagText.Split(item.Tags))
            {
                var key = TextFold.Fold(tag);
                tags[key] = tags.TryGetValue(key, out var seen) ? (seen.Name, seen.Count + 1) : (tag, 1);
            }
        return tags
            .OrderByDescending(t => t.Value.Count)
            .ThenBy(t => t.Key, StringComparer.Ordinal)
            .Select(t => t.Value)
            .ToList();
    }

    /// <summary>The name of a built-in list. A list of the user's own goes by its own name.</summary>
    public static string Title(ViewKind view) => view switch
    {
        ViewKind.Favorites => "Favoritos",
        ViewKind.Inbox => "Entrada",
        ViewKind.Today => "Hoje",
        ViewKind.Upcoming => "Próximos",
        ViewKind.Anytime => "A qualquer altura",
        ViewKind.Someday => "Algum dia",
        ViewKind.Logbook => "Registo",
        ViewKind.Trash => "Lixo",
        _ => "Lista",
    };

    private static List<TaskSection> NonEmpty(params TaskSection[] sections) => sections.Where(s => s.Items.Count > 0).ToList();
}
