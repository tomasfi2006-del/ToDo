using Teta.Models;
using Teta.Tasks;

namespace Teta.Tests;

public class UndoTests
{
    private static readonly DateOnly Today = new(2026, 10, 7);
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 9, 0, 0, TimeSpan.Zero);

    private static TodoItem Task(string title = "x") => new() { Title = title, When = WhenKind.Upcoming, ScheduledDate = Today.AddDays(3), Deadline = Today.AddDays(5), Order = 4 };

    [Fact]
    public void Undoing_a_trash_brings_back_the_task_and_its_subtasks()
    {
        var parent = Task("parent");
        var child = Subtasks.Create(parent, "child", Now);
        TodoItem[] all = [parent, child];
        var stack = new UndoStack();
        stack.Remember("Tarefa apagada.", Subtasks.WithChildren(all, parent));

        Subtasks.Trash(all, parent, Now);
        Assert.True(parent.IsTrashed && child.IsTrashed);

        Assert.Equal("Tarefa apagada.", stack.UndoLatest()?.Label);
        Assert.False(parent.IsTrashed);
        Assert.False(child.IsTrashed);
        Assert.Null(parent.TrashedAt);
        Assert.Equal(parent.Id, child.ParentId);
    }

    [Fact]
    public void Undoing_a_creation_puts_the_new_tasks_in_the_trash()
    {
        var made = Task("made");
        var stack = new UndoStack();
        stack.RememberCreated("Tarefas criadas.", [made], Now);

        Assert.False(made.IsTrashed);
        Assert.Equal("Tarefas criadas.", stack.UndoLatest()?.Label);
        Assert.True(made.IsTrashed);
        Assert.Equal(Now, made.TrashedAt);
    }

    [Fact]
    public void Undoing_a_creation_also_restores_what_was_changed_with_it()
    {
        var old = Task("old");
        var made = Task("made");
        var stack = new UndoStack();
        var before = new[] { TaskSnapshot.Of(old) };
        old.SetDone(true, Now);
        stack.RememberCreated("Mudanças do assistente.", [made], Now, before);

        stack.UndoLatest();

        Assert.False(old.IsDone);
        Assert.True(made.IsTrashed);
    }

    [Fact]
    public void Undoing_a_move_restores_the_day_the_deadline_and_the_place()
    {
        var item = Task();
        var stack = new UndoStack();
        stack.Remember("Tarefa reagendada.", [item]);

        BulkOps.Reschedule([item], Today);
        item.Order = 99;
        stack.UndoLatest();

        Assert.Equal((WhenKind.Upcoming, Today.AddDays(3), Today.AddDays(5), 4d), (item.When, item.ScheduledDate, item.Deadline, item.Order));
    }

    [Fact]
    public void Undoing_a_completion_opens_the_task_again()
    {
        var item = Task();
        var stack = new UndoStack();
        stack.Remember("Tarefa concluída.", [item]);
        item.SetDone(true, Now);

        stack.UndoLatest();

        Assert.False(item.IsDone);
        Assert.Null(item.CompletedAt);
    }

    [Fact]
    public void The_latest_goes_first_and_each_can_only_be_undone_once()
    {
        var item = Task();
        var stack = new UndoStack();
        var first = stack.Remember("a", [item]);
        var second = stack.Remember("b", [item]);

        Assert.Equal(second, stack.UndoLatest());
        Assert.False(stack.Undo(second));
        Assert.Equal(first, stack.UndoLatest());
        Assert.Null(stack.UndoLatest());
    }

    [Fact]
    public void An_older_change_can_be_undone_on_its_own()
    {
        var item = Task();
        var stack = new UndoStack();
        var first = stack.Remember("a", [item]);
        stack.Remember("b", [item]);

        Assert.True(stack.Undo(first));
        Assert.Equal("b", stack.Latest?.Label);
    }

    [Fact]
    public void Only_the_last_changes_are_kept()
    {
        var item = Task();
        var stack = new UndoStack(capacity: 3);

        for (var i = 0; i < 5; i++)
            stack.Remember($"change {i}", [item]);

        Assert.Equal(3, stack.Count);
        Assert.Equal("change 4", stack.Latest?.Label);
    }
}
