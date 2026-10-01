using Teta.Models;
using Teta.Tasks;

namespace Teta.Tests;

public class TaskViewsTests
{
    private static readonly DateOnly Today = new(2026, 10, 1);

    private static TodoItem Task(string title, WhenKind when, DateOnly? scheduled = null, bool evening = false) =>
        new() { Title = title, When = when, ScheduledDate = scheduled, IsEvening = evening };

    [Fact]
    public void Each_open_task_shows_in_exactly_one_list()
    {
        var items = new[]
        {
            Task("inbox", WhenKind.Inbox),
            Task("today", WhenKind.Today),
            Task("tomorrow", WhenKind.Upcoming, Today.AddDays(1)),
            Task("anytime", WhenKind.Anytime),
            Task("someday", WhenKind.Someday),
        };
        var lists = new[] { ViewKind.Inbox, ViewKind.Today, ViewKind.Upcoming, ViewKind.Anytime, ViewKind.Someday, ViewKind.Logbook, ViewKind.Trash };

        foreach (var item in items)
            Assert.Single(lists, view => TaskViews.Shows(view, item, Today));
    }

    [Fact]
    public void A_scheduled_task_moves_to_today_when_its_day_comes()
    {
        var item = Task("x", WhenKind.Upcoming, Today.AddDays(1));

        Assert.Equal(ViewKind.Upcoming, TaskViews.ViewOf(item, Today));
        Assert.Equal(ViewKind.Today, TaskViews.ViewOf(item, Today.AddDays(1)));
        Assert.Equal(ViewKind.Today, TaskViews.ViewOf(item, Today.AddDays(5)));
    }

    [Fact]
    public void Done_and_trashed_tasks_are_not_shown()
    {
        var done = Task("done", WhenKind.Today);
        done.IsDone = true;
        var trashed = Task("trashed", WhenKind.Inbox);
        trashed.IsTrashed = true;

        Assert.False(TaskViews.Shows(ViewKind.Today, done, Today));
        Assert.False(TaskViews.Shows(ViewKind.Inbox, trashed, Today));
        Assert.Equal((0, 0), TaskViews.Counts([done, trashed], Today));
    }

    [Fact]
    public void Today_puts_evening_tasks_last_under_their_own_heading()
    {
        var evening = Task("evening", WhenKind.Today, evening: true);
        var morning = Task("morning", WhenKind.Today);
        var due = Task("due", WhenKind.Upcoming, Today);

        var sections = TaskViews.Sections([evening, morning, due], ViewKind.Today, Today);

        Assert.Equal(2, sections.Count);
        Assert.Null(sections[0].Title);
        Assert.Equal([morning, due], sections[0].Items);
        Assert.Equal("Esta noite", sections[1].Title);
        Assert.True(sections[1].IsEvening);
        Assert.Equal([evening], sections[1].Items);
    }

    [Fact]
    public void Today_without_evening_tasks_has_no_heading()
    {
        var sections = TaskViews.Sections([Task("a", WhenKind.Today)], ViewKind.Today, Today);

        Assert.Null(Assert.Single(sections).Title);
    }

    [Fact]
    public void Upcoming_groups_by_day_in_date_order()
    {
        var later = Task("later", WhenKind.Upcoming, new DateOnly(2026, 10, 9));
        var tomorrow1 = Task("tomorrow 1", WhenKind.Upcoming, Today.AddDays(1));
        var tomorrow2 = Task("tomorrow 2", WhenKind.Upcoming, Today.AddDays(1));
        var nextYear = Task("next year", WhenKind.Upcoming, new DateOnly(2027, 1, 4));

        var sections = TaskViews.Sections([later, tomorrow1, nextYear, tomorrow2], ViewKind.Upcoming, Today);

        Assert.Equal(["Amanhã", "Sexta-feira, 9 de outubro", "Segunda-feira, 4 de janeiro de 2027"], sections.Select(s => s.Title));
        Assert.Equal([tomorrow1, tomorrow2], sections[0].Items);
        Assert.Equal(sections.Select(s => s.Key).Distinct().Count(), sections.Count);
    }

    [Fact]
    public void Other_lists_are_one_untitled_section_or_none()
    {
        var a = Task("a", WhenKind.Anytime);
        var b = Task("b", WhenKind.Anytime);

        var section = Assert.Single(TaskViews.Sections([a, b], ViewKind.Anytime, Today));
        Assert.Null(section.Title);
        Assert.Equal([a, b], section.Items);
        Assert.Empty(TaskViews.Sections([a, b], ViewKind.Someday, Today));
    }

    [Fact]
    public void An_upcoming_task_without_a_date_counts_as_anytime()
    {
        Assert.Equal(ViewKind.Anytime, TaskViews.ViewOf(Task("x", WhenKind.Upcoming), Today));
    }

    [Fact]
    public void Counts_include_due_scheduled_tasks_in_today()
    {
        var items = new[]
        {
            Task("inbox 1", WhenKind.Inbox),
            Task("inbox 2", WhenKind.Inbox),
            Task("today", WhenKind.Today, evening: true),
            Task("due", WhenKind.Upcoming, Today.AddDays(-1)),
            Task("later", WhenKind.Upcoming, Today.AddDays(2)),
        };

        Assert.Equal((2, 2), TaskViews.Counts(items, Today));
    }
}
