using Teta.Models;
using Teta.Persistence;
using Teta.Tasks;

namespace Teta.Tests;

public class SubtaskTests
{
    private static readonly DateOnly Today = new(2026, 10, 1);
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 30, 0, TimeSpan.FromHours(1));

    private static (TodoItem Parent, TodoItem A, TodoItem B) Family(WhenKind when = WhenKind.Today)
    {
        var parent = new TodoItem { Title = "Mudança", When = when };
        return (parent, Subtasks.Create(parent, " Caixas ", Now), Subtasks.Create(parent, "Carrinha", Now));
    }

    [Fact]
    public void A_new_subtask_starts_where_its_parent_is()
    {
        var list = Guid.NewGuid();
        var parent = new TodoItem { Title = "p", When = WhenKind.Upcoming, ScheduledDate = Today.AddDays(3), ProjectId = list };

        var child = Subtasks.Create(parent, " filho ", Now);

        Assert.Equal((parent.Id, list, WhenKind.Upcoming, Today.AddDays(3)), (child.ParentId!.Value, child.ProjectId!.Value, child.When, child.ScheduledDate!.Value));
        Assert.Equal("filho", child.Title);
        Assert.Equal(Now, child.CreatedAt);
    }

    [Fact]
    public void Only_one_level_and_no_loops()
    {
        var (parent, a, _) = Family();
        TodoItem[] items = [parent, a];
        var other = new TodoItem();

        Assert.True(Subtasks.CanNest(items, other, parent));
        Assert.False(Subtasks.CanNest(items, parent, parent));
        Assert.False(Subtasks.CanNest(items, other, a));     // a subtask can't have subtasks
        Assert.False(Subtasks.CanNest(items, parent, other)); // a task with subtasks can't become one
    }

    [Fact]
    public void Completing_the_parent_completes_its_subtasks_but_reopening_leaves_them()
    {
        var (parent, a, b) = Family();
        a.SetDone(true, Now.AddHours(-1));
        TodoItem[] items = [parent, a, b];

        Subtasks.SetDone(items, parent, true, Now);
        Assert.True(b.IsDone);
        Assert.Equal(Now.AddHours(-1), a.CompletedAt); // already done: untouched

        Subtasks.SetDone(items, parent, false, Now);
        Assert.False(parent.IsDone);
        Assert.True(b.IsDone);
    }

    [Fact]
    public void Trashing_and_restoring_take_the_subtasks_along()
    {
        var (parent, a, b) = Family();
        TodoItem[] items = [parent, a, b];

        Assert.Equal([parent, a, b], Subtasks.Trash(items, parent, Now));
        Assert.All(items, i => Assert.True(i.IsTrashed));

        Subtasks.Restore(items, parent);
        Assert.All(items, i => Assert.False(i.IsTrashed));

        Subtasks.Trash(items, parent, Now);
        Subtasks.Restore(items, a); // a subtask brings its parent back, not its siblings
        Assert.False(a.IsTrashed);
        Assert.False(parent.IsTrashed);
        Assert.True(b.IsTrashed);
    }

    [Fact]
    public void Subtasks_follow_their_parent_to_another_list()
    {
        var (parent, a, _) = Family(WhenKind.Inbox);
        var list = Guid.NewGuid();
        TaskSchedule.AssignProject(parent, list);

        Subtasks.FollowList([parent, a], parent);

        Assert.Equal(list, a.ProjectId);
        Assert.Equal(WhenKind.Anytime, a.When); // a task in a list isn't in the Inbox
    }

    [Fact]
    public void Labels_name_the_parent_and_count_the_subtasks()
    {
        var (parent, a, b) = Family();
        a.SetDone(true, Now);
        var trashed = Subtasks.Create(parent, "x", Now);
        trashed.MoveToTrash(Now);

        Subtasks.Describe([parent, a, b, trashed]);

        Assert.Equal("1/2", parent.SubtaskSummary);
        Assert.True(parent.HasSubtasks);
        Assert.Equal("Mudança", a.ParentName);
        Assert.True(a.ShowsParent);
        a.IsNested = true;
        Assert.False(a.ShowsParent);
        Assert.Equal("", a.SubtaskSummary);
    }

    [Fact]
    public void Subtasks_sit_under_their_parent_and_come_along_to_its_view()
    {
        var (parent, a, b) = Family();
        b.When = WhenKind.Someday;              // its own "Quando" is elsewhere
        var other = new TodoItem { Title = "outra", When = WhenKind.Today };
        TodoItem[] all = [a, other, parent, b];

        var (sections, nested) = Arranged(all, ViewKind.Today);

        Assert.Equal([other, parent, a, b], Assert.Single(sections).Items);
        Assert.Equal([a, b], nested.OrderBy(i => i.Title));

        // In its own view, without its parent, a subtask stands alone.
        var (someday, alone) = Arranged(all, ViewKind.Someday);
        Assert.Equal([b], Assert.Single(someday).Items);
        Assert.Empty(alone);
    }

    [Fact]
    public void The_filter_applies_to_subtasks_too()
    {
        var (parent, a, b) = Family();
        parent.Tags = a.Tags = "#casa";
        TodoItem[] all = [parent, a, b];

        var (sections, _) = Arranged(all, ViewKind.Today, i => TagText.Has(i.Tags, "casa"));

        Assert.Equal([parent, a], Assert.Single(sections).Items);
    }

    [Fact]
    public void A_task_is_finished_when_all_its_subtasks_and_checklist_items_are()
    {
        var (parent, a, b) = Family();
        TodoItem[] all = [parent, a, b];
        var list = new Checklist { Title = "Caixas" };
        list.Items.Add(new ChecklistItem { Text = "Livros", IsDone = true });
        list.Items.Add(new ChecklistItem { Text = "Loiça" });
        parent.Checklists.Add(list);

        a.SetDone(true, Now);
        b.SetDone(true, Now);
        Assert.False(Subtasks.CompleteIfFinished(all, parent, Now));       // an item is still open

        list.Items[1].IsDone = true;
        Assert.True(Subtasks.CompleteIfFinished(all, parent, Now));
        Assert.True(parent.IsDone);
        // Already done: nothing more to do. And a task with nothing inside is never finished this way.
        Assert.False(Subtasks.CompleteIfFinished(all, parent, Now));
        Assert.False(Subtasks.AllPartsDone([], new TodoItem()));
    }

    [Fact]
    public void A_trashed_subtask_does_not_hold_the_parent_back()
    {
        var (parent, a, b) = Family();
        TodoItem[] all = [parent, a, b];
        b.MoveToTrash(Now);
        a.SetDone(true, Now);

        Assert.True(Subtasks.CompleteIfFinished(all, parent, Now));
    }

    [Fact]
    public void A_done_subtask_stays_under_its_open_parent_in_the_list()
    {
        var (parent, a, b) = Family();
        (parent.Order, a.Order, b.Order) = (1, 2, 3);
        TodoItem[] all = [parent, a, b];
        a.SetDone(true, Now);

        var (sections, _) = Arranged(all, ViewKind.Today);

        Assert.Equal([parent, a, b], Assert.Single(sections).Items);
        // A completed task on its own is in the Logbook only.
        Assert.Equal([a], TaskViews.InView(all, ViewKind.Logbook, Today));
    }

    [Fact]
    public void The_tag_bar_counts_the_subtasks_that_come_along()
    {
        var (parent, a, b) = Family();
        b.When = WhenKind.Someday;              // in Today only because its parent is
        parent.Tags = b.Tags = "#casa";
        a.Tags = "#praia";
        TodoItem[] all = [parent, a, b];

        var gathered = Subtasks.Gather(TaskViews.InView(all, ViewKind.Today, Today), all, ViewKind.Today, Today);

        Assert.Equal([("casa", 2), ("praia", 1)], TaskViews.TagCounts(gathered));
        // What the count says is what the filter leaves.
        var (sections, _) = Subtasks.Arrange(gathered, ViewKind.Today, Today, i => TagText.Has(i.Tags, "casa"));
        Assert.Equal(2, sections.Sum(s => s.Items.Count));
    }

    private static (IReadOnlyList<TaskSection> Sections, HashSet<TodoItem> Nested) Arranged(
        TodoItem[] all, ViewKind view, Func<TodoItem, bool>? keep = null) =>
        Subtasks.Arrange(Subtasks.Gather(TaskViews.InView(all, view, Today), all, view, Today), view, Today, keep);

    [Fact]
    public void Odd_parents_are_repaired_on_load()
    {
        var folder = Path.Combine(Path.GetTempPath(), "teta-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(folder, "teta.json");
            var list = Guid.NewGuid();
            Guid parent = Guid.NewGuid(), child = Guid.NewGuid(), self = Guid.NewGuid();
            Directory.CreateDirectory(folder);
            File.WriteAllText(path, $$"""
                {"SchemaVersion":1,"Projects":[{"Id":"{{list}}","Name":"Casa"}],"Items":[
                  {"Id":"{{parent}}","Title":"pai","When":"Anytime","ProjectId":"{{list}}"},
                  {"Id":"{{child}}","Title":"filho","When":"Inbox","ParentId":"{{parent}}"},
                  {"Title":"neto","ParentId":"{{child}}"},
                  {"Id":"{{self}}","Title":"eu","ParentId":"{{self}}"},
                  {"Title":"órfão","ParentId":"{{Guid.NewGuid()}}"}
                ]}
                """);

            var items = new TodoRepository(path).Load().Items;

            Assert.Equal(parent, items[1].ParentId);
            Assert.Equal(list, items[1].ProjectId);      // takes the parent's list
            Assert.Equal(WhenKind.Anytime, items[1].When);
            Assert.Null(items[2].ParentId);              // one level only
            Assert.Null(items[3].ParentId);
            Assert.Null(items[4].ParentId);

            var repository = new TodoRepository(path);
            repository.Save(repository.Snapshot(items, []));
            Assert.Equal(parent, new TodoRepository(path).Load().Items[1].ParentId);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
