using System.ComponentModel;
using Teta.Models;
using Teta.Persistence;
using Teta.Tasks;

namespace Teta.Tests;

public class CompletionTests
{
    private static readonly DateOnly Today = new(2026, 10, 1);

    // Midday local time on that day, so the local calendar day is the same in any time zone.
    private static DateTimeOffset At(DateOnly day, int hour = 12) =>
        new(DateTime.SpecifyKind(day.ToDateTime(new TimeOnly(hour, 0)), DateTimeKind.Local));

    private static TodoItem Done(string title, DateOnly day, WhenKind when = WhenKind.Today, int hour = 12)
    {
        var item = new TodoItem { Title = title, When = when };
        item.SetDone(true, At(day, hour));
        return item;
    }

    [Fact]
    public void SetDone_stamps_and_clears_the_completion_time()
    {
        var item = new TodoItem { Title = "x" };

        item.SetDone(true, At(Today));
        Assert.True(item.IsDone);
        Assert.Equal(Today, item.CompletedOn);

        item.SetDone(false, At(Today));
        Assert.False(item.IsDone);
        Assert.Null(item.CompletedAt);
        Assert.Null(item.CompletedOn);
    }

    [Fact]
    public void A_completed_task_goes_directly_to_the_logbook()
    {
        var item = Done("x", Today, WhenKind.Anytime);

        Assert.False(TaskViews.Shows(ViewKind.Anytime, item, Today));
        Assert.True(TaskViews.Shows(ViewKind.Logbook, item, Today));
    }

    [Fact]
    public void A_completed_task_in_inbox_leaves_inbox_and_goes_to_logbook()
    {
        var item = Done("inbox task", Today, WhenKind.Inbox);

        Assert.False(TaskViews.Shows(ViewKind.Inbox, item, Today));
        Assert.True(TaskViews.Shows(ViewKind.Logbook, item, Today));

        var shown = TaskViews.InView([item], ViewKind.Inbox, Today);
        Assert.Empty(shown);
    }

    [Fact]
    public void A_completed_task_without_a_day_goes_to_the_logbook()
    {
        var item = new TodoItem { Title = "old", When = WhenKind.Today, IsDone = true };

        Assert.False(TaskViews.Shows(ViewKind.Today, item, Today));
        Assert.True(TaskViews.Shows(ViewKind.Logbook, item, Today));
    }

    [Fact]
    public void Badges_count_only_open_tasks()
    {
        var open = new TodoItem { Title = "open", When = WhenKind.Today };
        var done = Done("done", Today);

        Assert.Equal((0, 1, 0), TaskViews.Counts([open, done], Today));
    }

    [Fact]
    public void The_logbook_groups_by_day_latest_first()
    {
        var yesterdayMorning = Done("a", Today.AddDays(-1), hour: 9);
        var yesterdayEvening = Done("b", Today.AddDays(-1), hour: 20);
        var monday = Done("c", new DateOnly(2026, 9, 28));
        var undated = new TodoItem { Title = "d", IsDone = true };
        var todays = Done("e", Today);

        var sections = TaskViews.Sections([monday, yesterdayMorning, undated, todays, yesterdayEvening], ViewKind.Logbook, Today);

        Assert.Equal(["Hoje", "Ontem", "Segunda-feira, 28 de setembro", "Sem data"], sections.Select(s => s.Title));
        Assert.Equal([todays], sections[0].Items);
        Assert.Equal([yesterdayEvening, yesterdayMorning], sections[1].Items);
        Assert.Equal([monday], sections[2].Items);
        Assert.Equal([undated], sections[3].Items);
    }

    [Fact]
    public void The_logbook_can_filter_by_day()
    {
        var todayItem = Done("today", Today);
        var yesterday = Done("yesterday", Today.AddDays(-1));

        var todaySections = TaskViews.Sections([todayItem, yesterday], ViewKind.Logbook, Today, logbookDay: Today);
        var singleSection = Assert.Single(todaySections);
        Assert.Equal("Hoje", singleSection.Title);
        Assert.Equal([todayItem], singleSection.Items);

        var yesterdaySections = TaskViews.Sections([todayItem, yesterday], ViewKind.Logbook, Today, logbookDay: Today.AddDays(-1));
        var ySection = Assert.Single(yesterdaySections);
        Assert.Equal("Ontem", ySection.Title);
        Assert.Equal([yesterday], ySection.Items);

        var otherDaySections = TaskViews.Sections([todayItem, yesterday], ViewKind.Logbook, Today, logbookDay: Today.AddDays(-5));
        Assert.Empty(otherDaySections);
    }

    [Fact]
    public void Trashed_tasks_are_only_in_the_trash_latest_first()
    {
        var older = new TodoItem { Title = "older", When = WhenKind.Today };
        older.MoveToTrash(At(Today, 9));
        var newer = Done("newer", Today);
        newer.MoveToTrash(At(Today, 15));

        foreach (var view in new[] { ViewKind.Inbox, ViewKind.Today, ViewKind.Upcoming, ViewKind.Anytime, ViewKind.Someday, ViewKind.Logbook })
        {
            Assert.False(TaskViews.Shows(view, older, Today), $"{view}");
            Assert.False(TaskViews.Shows(view, newer, Today), $"{view}");
        }
        var section = Assert.Single(TaskViews.Sections([older, newer], ViewKind.Trash, Today));
        Assert.Equal([newer, older], section.Items);
    }

    [Fact]
    public void Restoring_brings_a_task_back_to_its_list()
    {
        var item = new TodoItem { Title = "x", When = WhenKind.Someday };
        item.MoveToTrash(At(Today));
        item.Restore();

        Assert.False(item.IsTrashed);
        Assert.Null(item.TrashedAt);
        Assert.True(TaskViews.Shows(ViewKind.Someday, item, Today));
    }

    [Fact]
    public void RefreshDates_announces_the_date_labels()
    {
        var item = new TodoItem { Deadline = Today };
        var changed = new List<string?>();
        ((INotifyPropertyChanged)item).PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        item.RefreshDates();

        Assert.Contains(nameof(TodoItem.DeadlineText), changed);
        Assert.Contains(nameof(TodoItem.IsDeadlineDue), changed);
    }

    [Fact]
    public void Completion_and_trash_survive_saving()
    {
        var folder = Path.Combine(Path.GetTempPath(), "teta-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var done = Done("done", Today);
            var trashed = new TodoItem { Title = "trashed" };
            trashed.MoveToTrash(At(Today, 15));
            var repository = new TodoRepository(Path.Combine(folder, "teta.json"));
            repository.Save(repository.Snapshot([done, trashed], []));

            var items = new TodoRepository(Path.Combine(folder, "teta.json")).Load().Items;

            Assert.True(items[0].IsDone);
            Assert.Equal(done.CompletedAt, items[0].CompletedAt);
            Assert.True(items[1].IsTrashed);
            Assert.Equal(trashed.TrashedAt, items[1].TrashedAt);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}

public class TaskScheduleTests
{
    private static readonly DateOnly Today = new(2026, 10, 1);

    [Theory]
    [InlineData(WhenChoice.Inbox)]
    [InlineData(WhenChoice.Today)]
    [InlineData(WhenChoice.Evening)]
    [InlineData(WhenChoice.Tomorrow)]
    [InlineData(WhenChoice.Anytime)]
    [InlineData(WhenChoice.Someday)]
    public void Each_choice_reads_back_the_same(WhenChoice choice)
    {
        var item = new TodoItem();
        TaskSchedule.Apply(item, choice, null, Today);

        Assert.Equal((choice, (DateOnly?)null), TaskSchedule.ChoiceOf(item, Today));
    }

    [Fact]
    public void A_picked_day_reads_back_as_that_day()
    {
        var item = new TodoItem();
        TaskSchedule.Apply(item, WhenChoice.Date, Today.AddDays(9), Today);

        Assert.Equal(WhenKind.Upcoming, item.When);
        Assert.Equal((WhenChoice.Date, Today.AddDays(9)), TaskSchedule.ChoiceOf(item, Today));
    }

    [Fact]
    public void Picking_today_or_no_day_means_today()
    {
        Assert.Equal((WhenKind.Today, false, (DateOnly?)null), TaskSchedule.Resolve(WhenChoice.Date, Today, Today));
        Assert.Equal((WhenKind.Today, false, (DateOnly?)null), TaskSchedule.Resolve(WhenChoice.Date, null, Today));
    }

    [Fact]
    public void A_scheduled_day_reads_as_tomorrow_or_today_as_time_passes()
    {
        var item = new TodoItem { When = WhenKind.Upcoming, ScheduledDate = Today.AddDays(2) };

        Assert.Equal((WhenChoice.Date, Today.AddDays(2)), TaskSchedule.ChoiceOf(item, Today));
        Assert.Equal((WhenChoice.Tomorrow, (DateOnly?)null), TaskSchedule.ChoiceOf(item, Today.AddDays(1)));
        Assert.Equal((WhenChoice.Today, (DateOnly?)null), TaskSchedule.ChoiceOf(item, Today.AddDays(2)));
    }

    [Fact]
    public void Changing_the_choice_clears_what_no_longer_applies()
    {
        var item = new TodoItem();
        TaskSchedule.Apply(item, WhenChoice.Evening, null, Today);
        TaskSchedule.Apply(item, WhenChoice.Date, Today.AddDays(5), Today);
        Assert.False(item.IsEvening);

        TaskSchedule.Apply(item, WhenChoice.Someday, null, Today);
        Assert.Null(item.ScheduledDate);
        Assert.Equal(WhenKind.Someday, item.When);
    }
}
