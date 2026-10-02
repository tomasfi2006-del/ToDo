using Teta.Models;
using Teta.Tasks;

namespace Teta.Tests;

public class TaskRepeatTests
{
    private static readonly DateOnly Today = new(2026, 10, 7); // a Wednesday
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 18, 0, 0, TimeSpan.FromHours(1));

    private static TodoItem Repeating(RepeatKind repeat, DateOnly? due = null) => new()
    {
        Title = "Regar",
        Repeat = repeat,
        When = due is null ? WhenKind.Today : WhenKind.Upcoming,
        ScheduledDate = due,
    };

    [Theory]
    [InlineData(RepeatKind.Daily, 2026, 10, 8)]
    [InlineData(RepeatKind.Weekly, 2026, 10, 14)]
    [InlineData(RepeatKind.Monthly, 2026, 11, 7)]
    [InlineData(RepeatKind.Yearly, 2027, 10, 7)]
    public void A_task_without_a_day_comes_back_a_step_after_today(RepeatKind repeat, int year, int month, int day)
    {
        Assert.Equal(new DateOnly(year, month, day), TaskRepeat.NextDay(Repeating(repeat), Today));
    }

    [Fact]
    public void A_late_task_keeps_its_weekday_and_skips_the_missed_weeks()
    {
        var monday = new DateOnly(2026, 9, 21);

        Assert.Equal(new DateOnly(2026, 10, 12), TaskRepeat.NextDay(Repeating(RepeatKind.Weekly, monday), Today));
    }

    [Fact]
    public void The_31st_monthly_becomes_the_last_day_of_a_shorter_month()
    {
        var due = new DateOnly(2027, 1, 31);

        Assert.Equal(new DateOnly(2027, 2, 28), TaskRepeat.NextDay(Repeating(RepeatKind.Monthly, due), new DateOnly(2027, 1, 31)));
    }

    [Fact]
    public void The_next_one_is_a_fresh_copy_due_on_the_next_day()
    {
        var list = Guid.NewGuid();
        var done = Repeating(RepeatKind.Weekly);
        done.Notes = "Na varanda";
        done.Tags = "#casa";
        done.ProjectId = list;
        done.IsFavorite = true;
        done.Deadline = Today.AddDays(2);
        var checklist = new Checklist { Title = "Vasos" };
        checklist.Items.Add(new ChecklistItem { Text = "Sala", IsDone = true });
        done.Checklists.Add(checklist);
        done.SetDone(true, Now);

        var next = Assert.Single(TaskRepeat.Next([done], done, Today, Now));

        Assert.NotEqual(done.Id, next.Id);
        Assert.Equal(done.Id, next.RepeatedFrom);
        Assert.Equal(("Regar", "Na varanda", "#casa", list, true), (next.Title, next.Notes, next.Tags, next.ProjectId, next.IsFavorite));
        Assert.Equal(RepeatKind.Weekly, next.Repeat);
        Assert.False(next.IsDone);
        Assert.Equal(WhenKind.Upcoming, next.When);
        Assert.Equal(Today.AddDays(7), next.ScheduledDate);
        Assert.Equal(Today.AddDays(9), next.Deadline);                      // moved by as much
        var item = Assert.Single(Assert.Single(next.Checklists).Items);
        Assert.Equal(("Sala", false), (item.Text, item.IsDone));
        Assert.Equal(Now, next.CreatedAt);
    }

    [Fact]
    public void Its_subtasks_come_along_under_the_next_one()
    {
        var done = Repeating(RepeatKind.Daily);
        var a = Subtasks.Create(done, "Encher o regador", Now);
        var gone = Subtasks.Create(done, "Apagada", Now);
        gone.MoveToTrash(Now);
        Subtasks.SetDone([done, a, gone], done, true, Now);

        var copies = TaskRepeat.Next([done, a, gone], done, Today, Now);

        Assert.Equal(2, copies.Count);
        var (next, child) = (copies[0], copies[1]);
        Assert.Equal("Encher o regador", child.Title);
        Assert.Equal(next.Id, child.ParentId);
        Assert.False(child.IsDone);
        Assert.Equal(RepeatKind.None, child.Repeat);
        Assert.Null(child.RepeatedFrom);
        Assert.Equal(next.ScheduledDate, child.ScheduledDate);
    }

    [Fact]
    public void Tasks_that_do_not_repeat_and_subtasks_make_nothing()
    {
        var once = Repeating(RepeatKind.None);
        var parent = Repeating(RepeatKind.None);
        var sub = Subtasks.Create(parent, "Sub", Now);
        sub.Repeat = RepeatKind.Daily;

        Assert.Empty(TaskRepeat.Next([once], once, Today, Now));
        Assert.Empty(TaskRepeat.Next([parent, sub], sub, Today, Now));
    }

    [Fact]
    public void Reopening_takes_back_the_next_one_until_something_in_it_is_done()
    {
        var done = Repeating(RepeatKind.Daily);
        done.SetDone(true, Now);
        var copies = TaskRepeat.Next([done], done, Today, Now).ToList();
        var next = copies[0];
        next.Checklists.Add(new Checklist());
        next.Checklists[0].Items.Add(new ChecklistItem { Text = "x" });
        TodoItem[] all = [done, .. copies];

        Assert.Equal([next], TaskRepeat.TakeBack(all, done));

        next.Checklists[0].Items[0].IsDone = true;
        Assert.Empty(TaskRepeat.TakeBack(all, done));
        Assert.Empty(TaskRepeat.TakeBack(all, next));                        // nothing was made from it
    }

    [Fact]
    public void The_draft_passes_its_repeat_on_and_clearing_forgets_it()
    {
        var draft = new TaskDraft { Title = "Lixo", Repeat = RepeatKind.Weekly };
        Assert.True(new TaskDraft { Repeat = RepeatKind.Daily }.IsDirty);

        var item = draft.TryCreate(Today, Now, out _);

        Assert.Equal(RepeatKind.Weekly, item!.Repeat);
        draft.Clear(WhenChoice.Today);
        Assert.Equal(RepeatKind.None, draft.Repeat);
    }
}
