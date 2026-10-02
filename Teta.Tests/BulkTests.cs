using Teta.Models;
using Teta.Tasks;

namespace Teta.Tests;

public class BulkTests
{
    private static readonly DateOnly Today = new(2026, 10, 1);
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 30, 0, TimeSpan.FromHours(1));

    [Fact]
    public void Completing_several_completes_them_all_and_their_subtasks()
    {
        var a = new TodoItem { Title = "a", When = WhenKind.Today };
        var b = new TodoItem { Title = "b", When = WhenKind.Today };
        var child = Subtasks.Create(b, "c", Now);
        TodoItem[] all = [a, b, child];
        a.SetDone(true, Now.AddHours(-1));

        Assert.False(BulkOps.AllDone([a, b]));
        BulkOps.SetDone(all, [a, b], true, Now);

        Assert.True(BulkOps.AllDone([a, b]));
        Assert.True(child.IsDone);
        Assert.Equal(Now.AddHours(-1), a.CompletedAt); // already done: untouched

        BulkOps.SetDone(all, [a, b], false, Now);
        Assert.False(a.IsDone || b.IsDone);
    }

    [Fact]
    public void Choosing_when_for_several()
    {
        var a = new TodoItem { When = WhenKind.Today };
        var b = new TodoItem { When = WhenKind.Someday };
        Assert.Null(BulkOps.CommonChoice([a, b], Today));

        BulkOps.Choose([a, b], WhenChoice.Tomorrow, null, Today);

        Assert.Equal(WhenChoice.Tomorrow, BulkOps.CommonChoice([a, b], Today));
        Assert.Equal(Today.AddDays(1), b.ScheduledDate);
    }

    [Fact]
    public void Moving_several_to_a_list()
    {
        var list = Guid.NewGuid();
        var inbox = new TodoItem { When = WhenKind.Inbox };
        var parent = new TodoItem { When = WhenKind.Today };
        var child = Subtasks.Create(parent, "c", Now);
        var otherParent = new TodoItem { When = WhenKind.Today };
        var movedChild = Subtasks.Create(otherParent, "m", Now);
        TodoItem[] all = [inbox, parent, child, otherParent, movedChild];

        BulkOps.AssignProject(all, [inbox, parent, movedChild], list);

        Assert.Equal(WhenKind.Anytime, inbox.When);       // a task in a list isn't in the Inbox
        Assert.Equal(list, child.ProjectId);               // follows its parent
        Assert.Null(movedChild.ParentId);                  // left its parent for the list
        Assert.Equal(list, movedChild.ProjectId);
        Assert.Equal(list, BulkOps.CommonProject([inbox, parent]));
        Assert.Null(BulkOps.CommonProject([inbox, otherParent]));
    }

    [Fact]
    public void Tags_for_several()
    {
        var a = new TodoItem { Tags = "#casa" };
        var b = new TodoItem { Tags = "#praia" };

        BulkOps.AddTag([a, b], "#ferias");
        Assert.Equal(["ferias", "casa", "praia"], BulkOps.TagsOf([a, b]));

        BulkOps.RemoveTag([a, b], "casa");
        Assert.Equal("#ferias", a.Tags);
        Assert.Equal("#praia #ferias", b.Tags);
    }

    [Fact]
    public void Trashing_several_returns_everything_for_undo()
    {
        var a = new TodoItem { Title = "a" };
        var b = new TodoItem { Title = "b" };
        var child = Subtasks.Create(b, "c", Now);

        var gone = BulkOps.Trash([a, b, child], [a, b], Now);

        Assert.Equal([a, b, child], gone);
        Assert.All(gone, i => Assert.True(i.IsTrashed));
    }
}
