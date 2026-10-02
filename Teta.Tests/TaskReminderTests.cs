using Teta.Models;
using Teta.Persistence;
using Teta.Tasks;

namespace Teta.Tests;

public class TaskReminderTests
{
    private static readonly DateOnly Today = new(2026, 10, 7);
    private static readonly DateTimeOffset Now = TaskReminders.At(Today, new TimeOnly(10, 0));

    private static TodoItem WithReminder(DateTimeOffset at) => new() { Title = "Ligar à avó", Reminder = at };

    [Fact]
    public void A_reminder_is_due_once_its_time_comes_and_until_given()
    {
        var past = WithReminder(Now.AddMinutes(-1));
        var future = WithReminder(Now.AddMinutes(1));
        var given = WithReminder(Now.AddMinutes(-5));
        given.RemindedAt = Now.AddMinutes(-4);
        var done = WithReminder(Now.AddMinutes(-1));
        done.SetDone(true, Now);
        var trashed = WithReminder(Now.AddMinutes(-1));
        trashed.MoveToTrash(Now);

        Assert.Equal([past], TaskReminders.Due([past, future, given, done, trashed, new TodoItem()], Now));
    }

    [Fact]
    public void Moving_a_given_reminder_later_gives_it_again()
    {
        var item = WithReminder(Now.AddHours(-2));
        item.RemindedAt = Now.AddHours(-2);
        item.Reminder = Now.AddMinutes(-1);

        Assert.Equal([item], TaskReminders.Due([item], Now));
    }

    [Fact]
    public void Only_recent_reminders_are_worth_a_notification()
    {
        Assert.True(TaskReminders.IsRecent(WithReminder(Now.AddHours(-1)), Now));
        Assert.False(TaskReminders.IsRecent(WithReminder(Now.AddDays(-2)), Now));
    }

    [Fact]
    public void Picking_a_day_keeps_the_time_or_starts_at_nine()
    {
        var friday = new DateOnly(2026, 10, 9);

        Assert.Equal(TaskReminders.At(friday, new TimeOnly(9, 0)), TaskReminders.WithDay(null, friday));
        Assert.Equal(TaskReminders.At(friday, new TimeOnly(18, 30)), TaskReminders.WithDay(TaskReminders.At(Today, new TimeOnly(18, 30)), friday));
        Assert.Null(TaskReminders.WithDay(Now, null));
    }

    [Fact]
    public void Picking_a_time_keeps_the_day_or_takes_the_next_time_it_comes()
    {
        var friday = TaskReminders.At(new DateOnly(2026, 10, 9), new TimeOnly(9, 0));

        Assert.Equal(TaskReminders.At(new DateOnly(2026, 10, 9), new TimeOnly(20, 0)), TaskReminders.WithTime(friday, new TimeOnly(20, 0), Now));
        Assert.Equal(TaskReminders.At(Today, new TimeOnly(20, 0)), TaskReminders.WithTime(null, new TimeOnly(20, 0), Now));
        Assert.Equal(TaskReminders.At(Today.AddDays(1), new TimeOnly(8, 0)), TaskReminders.WithTime(null, new TimeOnly(8, 0), Now));
        Assert.Equal(friday, TaskReminders.WithTime(friday, null, Now));
    }

    [Fact]
    public void A_reminder_reads_as_day_and_time()
    {
        Assert.Equal("Hoje, 09:05", TaskReminders.Describe(TaskReminders.At(Today, new TimeOnly(9, 5)), Today));
        Assert.Equal("Amanhã, 18:30", TaskReminders.Describe(TaskReminders.At(Today.AddDays(1), new TimeOnly(18, 30)), Today));
    }

    [Fact]
    public void The_next_repeat_is_reminded_at_the_same_time_of_its_day()
    {
        var done = new TodoItem { Title = "Lixo", Repeat = RepeatKind.Weekly, When = WhenKind.Today, Reminder = TaskReminders.At(Today, new TimeOnly(20, 0)) };
        done.RemindedAt = done.Reminder;
        done.SetDone(true, Now);

        var next = Assert.Single(TaskRepeat.Next([done], done, Today, Now));

        Assert.Equal(TaskReminders.At(Today.AddDays(7), new TimeOnly(20, 0)), next.Reminder);
        Assert.Null(next.RemindedAt);
    }

    [Fact]
    public void The_draft_passes_its_reminder_on()
    {
        var at = TaskReminders.At(Today, new TimeOnly(12, 0));
        var draft = new TaskDraft { Title = "Almoço", Reminder = at };
        Assert.True(new TaskDraft { Reminder = at }.IsDirty);

        Assert.Equal(at, draft.TryCreate(Today, Now, out _)!.Reminder);
        draft.Clear(WhenChoice.Today);
        Assert.Null(draft.Reminder);
    }

    [Fact]
    public void Reminders_survive_save_and_load()
    {
        var folder = Path.Combine(Path.GetTempPath(), "teta-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var file = Path.Combine(folder, "teta.json");
            var item = WithReminder(Now.AddHours(3));
            item.RemindedAt = Now;
            var repository = new TodoRepository(file);
            repository.Save(repository.Snapshot([item], []));

            var loaded = Assert.Single(new TodoRepository(file).Load().Items);

            Assert.Equal(item.Reminder, loaded.Reminder);
            Assert.Equal(item.RemindedAt, loaded.RemindedAt);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
