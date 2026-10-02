using Teta.Models;
using Teta.Tasks;

namespace Teta.Tests;

public class DuplicateAndListTests
{
    private static readonly DateOnly Today = new(2026, 10, 7);
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 9, 0, 0, TimeSpan.Zero);

    private static TodoItem Planned(string title, Guid? list = null)
    {
        var item = new TodoItem { Title = title, Notes = "n", Tags = "#casa", IsFavorite = true, Deadline = Today.AddDays(4), Order = 3, Repeat = RepeatKind.Weekly, Reminder = Now.AddDays(1) };
        TaskSchedule.Apply(item, WhenChoice.Evening, null, Today);
        TaskSchedule.AssignProject(item, list);
        return item;
    }

    [Fact]
    public void A_duplicate_is_planned_the_same_way_with_a_fresh_checklist_and_no_reminder_or_repeat()
    {
        var list = Guid.NewGuid();
        var source = Planned("Arrumar", list);
        var checklist = new Checklist { Title = "Gavetas" };
        checklist.Items.Add(new ChecklistItem { Text = "Meias", IsDone = true });
        source.Checklists.Add(checklist);
        source.SetDone(true, Now);

        var copy = Assert.Single(TaskCopy.Duplicate([source], source, Now));

        Assert.NotEqual(source.Id, copy.Id);
        Assert.Equal(("Arrumar", "n", "#casa", true, list), (copy.Title, copy.Notes, copy.Tags, copy.IsFavorite, copy.ProjectId));
        Assert.Equal((WhenKind.Today, true, Today.AddDays(4), 3d), (copy.When, copy.IsEvening, copy.Deadline, copy.Order));
        Assert.False(copy.IsDone);
        Assert.Equal((RepeatKind.None, null), (copy.Repeat, copy.Reminder));
        var item = Assert.Single(Assert.Single(copy.Checklists).Items);
        Assert.Equal(("Meias", false), (item.Text, item.IsDone));
        Assert.Equal(Now, copy.CreatedAt);
    }

    [Fact]
    public void Duplicating_a_task_copies_its_open_subtasks_under_the_copy()
    {
        var parent = Planned("Viagem");
        var a = Subtasks.Create(parent, "Malas", Now);
        var gone = Subtasks.Create(parent, "Apagada", Now);
        gone.MoveToTrash(Now);

        var copies = TaskCopy.Duplicate([parent, a, gone], parent, Now);

        Assert.Equal(["Viagem", "Malas"], copies.Select(c => c.Title));
        Assert.Equal(copies[0].Id, copies[1].ParentId);
        Assert.NotEqual(a.Id, copies[1].Id);
    }

    [Fact]
    public void Duplicating_a_subtask_makes_another_subtask_of_the_same_parent()
    {
        var parent = Planned("Viagem");
        var a = Subtasks.Create(parent, "Malas", Now);

        var copy = Assert.Single(TaskCopy.Duplicate([parent, a], a, Now));

        Assert.Equal(parent.Id, copy.ParentId);
    }

    [Fact]
    public void A_task_becomes_a_list_with_its_subtasks_as_tasks()
    {
        var parent = Planned("Mudança");
        var open = Subtasks.Create(parent, "Caixas", Now);
        var done = Subtasks.Create(parent, "Orçamento", Now);
        done.SetDone(true, Now);
        var trashed = Subtasks.Create(parent, "Apagada", Now);
        trashed.MoveToTrash(Now);
        var project = new Project { Name = "Mudança" };

        var moved = ProjectOps.FromTask([parent, open, done, trashed], parent, project, Now);

        Assert.Equal([open, done], moved);
        Assert.All(moved, t =>
        {
            Assert.Null(t.ParentId);
            Assert.Equal(project.Id, t.ProjectId);
        });
        Assert.True(parent.IsTrashed);
        Assert.True(done.IsDone);
        Assert.Equal(parent.Id, trashed.ParentId);
    }

    [Fact]
    public void Completing_a_list_completes_every_open_task_in_it_and_nothing_else()
    {
        var project = new Project { Name = "Casa" };
        var other = new Project { Name = "Trabalho" };
        var a = new TodoItem { Title = "a", ProjectId = project.Id };
        var b = new TodoItem { Title = "b", ProjectId = project.Id };
        var sub = Subtasks.Create(b, "sub", Now);
        var already = new TodoItem { Title = "done", ProjectId = project.Id };
        already.SetDone(true, Now.AddDays(-1));
        var elsewhere = new TodoItem { Title = "elsewhere", ProjectId = other.Id };
        var trashed = new TodoItem { Title = "trashed", ProjectId = project.Id };
        trashed.MoveToTrash(Now);

        var completed = ProjectOps.CompleteAll([a, b, sub, already, elsewhere, trashed], project, Now);

        Assert.True(a.IsDone && b.IsDone && sub.IsDone);
        Assert.Equal(Now, a.CompletedAt);
        Assert.Equal(Now.AddDays(-1), already.CompletedAt);
        Assert.False(elsewhere.IsDone);
        Assert.False(trashed.IsDone);
        Assert.Equal(3, completed.Count);
    }
}
