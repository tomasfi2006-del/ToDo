using Teta.Models;
using Teta.Tasks;

namespace Teta.Tests;

public class OverdueTests
{
    private static readonly DateOnly Today = new(2026, 10, 7);

    private static TodoItem Task(string title, WhenKind when, DateOnly? deadline, DateOnly? scheduled = null, bool evening = false) =>
        new() { Title = title, When = when, Deadline = deadline, ScheduledDate = scheduled, IsEvening = evening };

    [Fact]
    public void A_task_with_a_deadline_today_or_past_comes_to_today_and_stays_in_its_own_list()
    {
        var due = Task("due", WhenKind.Anytime, Today);
        var late = Task("late", WhenKind.Upcoming, Today.AddDays(-3), Today.AddDays(5));

        foreach (var item in new[] { due, late })
        {
            Assert.True(TaskViews.Shows(ViewKind.Today, item, Today));
            Assert.True(TaskViews.Shows(TaskViews.ViewOf(item, Today), item, Today));
        }
    }

    [Fact]
    public void The_inbox_and_someday_are_not_pulled_in_and_neither_is_the_future()
    {
        Assert.False(TaskViews.Shows(ViewKind.Today, Task("inbox", WhenKind.Inbox, Today.AddDays(-1)), Today));
        Assert.False(TaskViews.Shows(ViewKind.Today, Task("someday", WhenKind.Someday, Today.AddDays(-1)), Today));
        Assert.False(TaskViews.Shows(ViewKind.Today, Task("later", WhenKind.Anytime, Today.AddDays(1)), Today));
    }

    [Fact]
    public void Done_and_trashed_tasks_are_never_late()
    {
        var done = Task("done", WhenKind.Anytime, Today.AddDays(-2));
        done.SetDone(true, new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero));
        var trashed = Task("trashed", WhenKind.Anytime, Today.AddDays(-2));
        trashed.MoveToTrash(DateTimeOffset.UnixEpoch);

        Assert.All(new[] { done, trashed }, i =>
        {
            Assert.False(TaskViews.IsOverdue(i, Today));
            Assert.False(TaskViews.PullsIntoToday(i, Today));
        });
        Assert.False(TaskViews.Shows(ViewKind.Today, trashed, Today));
    }

    [Fact]
    public void Today_lists_the_late_ones_first_under_their_own_heading()
    {
        var late = Task("late", WhenKind.Anytime, Today.AddDays(-1));
        var lateToday = Task("late but planned for today", WhenKind.Today, Today.AddDays(-2));
        var plain = Task("plain", WhenKind.Today, null);
        var dueToday = Task("due today", WhenKind.Anytime, Today);
        var night = Task("night", WhenKind.Today, null, evening: true);

        var sections = TaskViews.Sections([plain, night, dueToday, late, lateToday], ViewKind.Today, Today);

        Assert.Equal(["overdue", "today", "evening"], sections.Select(s => s.Key));
        Assert.Equal("Em atraso", sections[0].Title);
        Assert.Equal([late, lateToday], sections[0].Items);
        Assert.Equal([plain, dueToday], sections[1].Items);
        Assert.Equal([night], sections[2].Items);
    }

    [Fact]
    public void Without_late_tasks_there_is_no_late_section()
    {
        var sections = TaskViews.Sections([Task("plain", WhenKind.Today, null)], ViewKind.Today, Today);

        Assert.Equal(["today"], sections.Select(s => s.Key));
    }

    [Fact]
    public void The_badge_for_today_counts_tasks_pulled_in_once()
    {
        TodoItem[] items =
        [
            Task("planned", WhenKind.Today, null),
            Task("planned and late", WhenKind.Today, Today.AddDays(-1)),
            Task("pulled in", WhenKind.Anytime, Today),
            Task("not yet", WhenKind.Anytime, Today.AddDays(1)),
            Task("inbox", WhenKind.Inbox, Today),
        ];

        Assert.Equal((1, 3, 0), TaskViews.Counts(items, Today));
    }

    [Fact]
    public void Rescheduling_moves_late_tasks_to_today_with_a_deadline_of_today()
    {
        var late = Task("late", WhenKind.Someday, Today.AddDays(-4));
        var planned = Task("planned late", WhenKind.Upcoming, Today.AddDays(-1), Today.AddDays(3));

        BulkOps.Reschedule([late, planned], Today);

        Assert.All(new[] { late, planned }, i =>
        {
            Assert.Equal(WhenKind.Today, i.When);
            Assert.Equal(Today, i.Deadline);
            Assert.False(TaskViews.IsOverdue(i, Today));
        });
        Assert.Equal(["today"], TaskViews.Sections([late, planned], ViewKind.Today, Today).Select(s => s.Key));
    }
}
