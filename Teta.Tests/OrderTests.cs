using Teta.Models;
using Teta.Persistence;
using Teta.Tasks;

namespace Teta.Tests;

public class OrderTests
{
    private static readonly DateOnly Today = new(2026, 10, 1);

    private static TodoItem[] Three() =>
    [
        new() { Title = "a", When = WhenKind.Anytime, Order = 1 },
        new() { Title = "b", When = WhenKind.Anytime, Order = 2 },
        new() { Title = "c", When = WhenKind.Anytime, Order = 3 },
    ];

    private static string Titles(IEnumerable<TodoItem> all) =>
        string.Concat(TaskViews.InView(all, ViewKind.Anytime, Today).Select(i => i.Title));

    [Fact]
    public void Lists_follow_the_dragged_order()
    {
        var items = Three();
        Assert.Equal("abc", Titles(items));

        TaskOrder.Place(items, items[2], null, items[0]);  // c to the top
        Assert.Equal("cab", Titles(items));

        TaskOrder.Place(items, items[2], items[0], items[1]); // back between a and b
        Assert.Equal("acb", Titles(items));

        TaskOrder.Place(items, items[0], items[1], null); // a to the end
        Assert.Equal("cba", Titles(items));
    }

    [Fact]
    public void Without_room_between_two_tasks_the_list_is_numbered_again()
    {
        var items = Three();
        items[1].Order = items[0].Order;   // no gap between a and b

        TaskOrder.Place(items, items[2], items[0], items[1]);

        Assert.Equal("acb", Titles(items));
        Assert.Equal(3, items.Select(i => i.Order).Distinct().Count());
    }

    [Fact]
    public void Placing_next_to_itself_changes_nothing()
    {
        var items = Three();
        TaskOrder.Place(items, items[1], items[1], items[2]);
        Assert.Equal(2, items[1].Order);
    }

    [Fact]
    public void Tasks_from_older_files_keep_the_order_of_the_file()
    {
        var folder = Path.Combine(Path.GetTempPath(), "teta-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "teta.json");
            File.WriteAllText(path, """{"SchemaVersion":1,"Items":[{"Title":"x","When":"Anytime","Order":7},{"Title":"y","When":"Anytime"},{"Title":"z","When":"Anytime"}]}""");

            var items = new TodoRepository(path).Load().Items;

            Assert.Equal([7d, 8d, 9d], items.Select(i => i.Order));
            Assert.Equal(10, TaskOrder.Last(items));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(ViewKind.Inbox, true)]
    [InlineData(ViewKind.Today, true)]
    [InlineData(ViewKind.Someday, true)]
    [InlineData(ViewKind.Trash, true)]
    [InlineData(ViewKind.Project, true)]
    [InlineData(ViewKind.Upcoming, false)]
    [InlineData(ViewKind.Logbook, false)]
    public void Which_menu_items_take_a_drop(ViewKind view, bool accepts)
    {
        Assert.Equal(accepts, TaskOrder.Accepts(view));
    }

    [Fact]
    public void Dropping_on_a_list_moves_the_tasks_there()
    {
        var list = Guid.NewGuid();
        var inbox = new TodoItem { When = WhenKind.Inbox };
        var today = new TodoItem { When = WhenKind.Today, ProjectId = Guid.NewGuid() };
        TodoItem[] all = [inbox, today];

        TaskOrder.Drop(all, all, ViewKind.Someday, null, Today);
        Assert.All(all, i => Assert.Equal(WhenKind.Someday, i.When));

        TaskOrder.Drop(all, all, ViewKind.Project, list, Today);
        Assert.All(all, i => Assert.Equal(list, i.ProjectId));

        TaskOrder.Drop(all, all, ViewKind.Inbox, null, Today);
        Assert.All(all, i => Assert.Null(i.ProjectId)); // the Inbox has no lists
    }

    [Fact]
    public void Dropping_on_a_task_makes_subtasks_where_allowed()
    {
        var parent = new TodoItem { Title = "p" };
        var other = new TodoItem { Title = "o" };
        var withChildren = new TodoItem { Title = "w" };
        var child = Subtasks.Create(withChildren, "c", DateTimeOffset.Now);
        TodoItem[] all = [parent, other, withChildren, child];

        var nested = TaskOrder.DropOnTask(all, [other, withChildren, parent], parent);

        Assert.Equal([other], nested);
        Assert.Equal(parent.Id, other.ParentId);
        Assert.Null(withChildren.ParentId);
    }
}
