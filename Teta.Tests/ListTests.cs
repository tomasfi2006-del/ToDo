using System.ComponentModel;
using Teta.Models;
using Teta.Tasks;

namespace Teta.Tests;

public class ListTests
{
    private static readonly DateOnly Today = new(2026, 10, 1);
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 30, 0, TimeSpan.FromHours(1));

    private static readonly Project Casa = new() { Name = "Casa" };

    private static TodoItem Task(string title, WhenKind when, Project? project = null, DateOnly? scheduled = null) =>
        new() { Title = title, When = when, ProjectId = project?.Id, ScheduledDate = scheduled };

    [Fact]
    public void A_task_in_a_list_shows_there_and_in_its_quando_list()
    {
        var item = Task("Lavar loiça", WhenKind.Today, Casa);

        Assert.True(TaskViews.Shows(ViewKind.Project, item, Today, Casa.Id));
        Assert.True(TaskViews.Shows(ViewKind.Today, item, Today));
        Assert.False(TaskViews.Shows(ViewKind.Project, item, Today, Guid.NewGuid()));
        Assert.False(TaskViews.Shows(ViewKind.Project, item, Today));
    }

    [Fact]
    public void A_list_shows_tasks_done_today_but_not_older_ones_or_the_trash()
    {
        var doneToday = Task("hoje", WhenKind.Anytime, Casa);
        doneToday.SetDone(true, Now);
        var doneBefore = Task("antes", WhenKind.Anytime, Casa);
        doneBefore.SetDone(true, Now.AddDays(-2));
        var trashed = Task("lixo", WhenKind.Anytime, Casa);
        trashed.MoveToTrash(Now);

        Assert.Equal([doneToday], TaskViews.InView([doneToday, doneBefore, trashed], ViewKind.Project, Today, Casa.Id));
        Assert.Equal([doneBefore], TaskViews.InView([doneToday, doneBefore, trashed], ViewKind.Logbook, Today));
    }

    [Fact]
    public void The_inbox_only_has_tasks_without_a_list()
    {
        // Never written by the app, but a file could say so: the task counts as Anytime.
        var odd = Task("odd", WhenKind.Inbox, Casa);

        Assert.Equal(ViewKind.Anytime, TaskViews.ViewOf(odd, Today));
        Assert.False(TaskViews.Shows(ViewKind.Inbox, odd, Today));
        Assert.Equal((0, 0, 0), TaskViews.Counts([odd], Today));
    }

    [Fact]
    public void A_list_puts_scheduled_and_someday_tasks_last()
    {
        var later = Task("later", WhenKind.Upcoming, Casa, Today.AddDays(5));
        var anytime = Task("anytime", WhenKind.Anytime, Casa);
        var someday = Task("someday", WhenKind.Someday, Casa);
        var tomorrow = Task("tomorrow", WhenKind.Upcoming, Casa, Today.AddDays(1));
        var today = Task("today", WhenKind.Today, Casa);
        var due = Task("due", WhenKind.Upcoming, Casa, Today);
        var other = Task("other", WhenKind.Anytime);

        var sections = TaskViews.Sections([later, anytime, someday, tomorrow, today, due, other], ViewKind.Project, Today, Casa.Id);

        Assert.Equal([null, "Agendadas", "Algum dia"], sections.Select(s => s.Title));
        Assert.Equal([anytime, today, due], sections[0].Items);
        Assert.Equal([tomorrow, later], sections[1].Items);
        Assert.Equal([someday], sections[2].Items);
    }

    [Fact]
    public void A_list_with_only_open_tasks_has_no_headings()
    {
        var section = Assert.Single(TaskViews.Sections([Task("a", WhenKind.Anytime, Casa)], ViewKind.Project, Today, Casa.Id));

        Assert.Null(section.Title);
    }

    [Fact]
    public void Progress_counts_done_tasks_out_of_all_but_the_trash()
    {
        var trabalho = new Project { Name = "Trabalho" };
        var done = Task("done", WhenKind.Anytime, Casa);
        done.SetDone(true, Now.AddDays(-3));
        var trashed = Task("trashed", WhenKind.Anytime, Casa);
        trashed.MoveToTrash(Now);

        var progress = TaskViews.ListProgress([done, trashed, Task("open", WhenKind.Today, Casa), Task("work", WhenKind.Someday, trabalho), Task("none", WhenKind.Inbox)]);

        Assert.Equal((1, 2), progress[Casa.Id]);
        Assert.Equal((0, 1), progress[trabalho.Id]);
        Assert.Equal(2, progress.Count);
    }

    [Fact]
    public void Putting_an_inbox_task_in_a_list_makes_it_anytime()
    {
        var item = Task("x", WhenKind.Inbox);

        TaskSchedule.AssignProject(item, Casa.Id);

        Assert.Equal(Casa.Id, item.ProjectId);
        Assert.Equal(WhenKind.Anytime, item.When);
    }

    [Fact]
    public void Other_tasks_keep_their_quando_when_they_change_list()
    {
        var item = Task("x", WhenKind.Upcoming, scheduled: Today.AddDays(3));

        TaskSchedule.AssignProject(item, Casa.Id);
        Assert.Equal((WhenKind.Upcoming, Today.AddDays(3)), (item.When, item.ScheduledDate));

        TaskSchedule.AssignProject(item, null);
        Assert.Null(item.ProjectId);
        Assert.Equal(WhenKind.Upcoming, item.When);
    }

    [Fact]
    public void Choosing_the_inbox_takes_a_task_out_of_its_list()
    {
        var item = Task("x", WhenKind.Today, Casa);

        TaskSchedule.Apply(item, WhenChoice.Someday, null, Today);
        Assert.Equal(Casa.Id, item.ProjectId);

        TaskSchedule.Apply(item, WhenChoice.Inbox, null, Today);
        Assert.Null(item.ProjectId);
        Assert.Equal(ViewKind.Inbox, TaskViews.ViewOf(item, Today));
    }

    [Fact]
    public void Deleting_a_list_sends_its_tasks_to_the_trash_without_it()
    {
        var lists = new List<Project> { Casa, new() { Name = "Trabalho" } };
        var open = Task("open", WhenKind.Today, Casa);
        var done = Task("done", WhenKind.Anytime, Casa);
        done.SetDone(true, Now.AddDays(-1));
        var alreadyTrashed = Task("trashed", WhenKind.Anytime, Casa);
        alreadyTrashed.MoveToTrash(Now.AddDays(-1));
        var other = Task("other", WhenKind.Anytime);

        var trashed = ProjectOps.Delete(Casa, lists, [open, done, alreadyTrashed, other], Now);

        Assert.Equal(2, trashed);
        Assert.Equal(["Trabalho"], lists.Select(l => l.Name));
        Assert.All([open, done, alreadyTrashed], i => Assert.True(i.IsTrashed));
        Assert.All([open, done, alreadyTrashed], i => Assert.Null(i.ProjectId));
        Assert.Equal(Now, open.TrashedAt);
        Assert.Equal(Now.AddDays(-1), alreadyTrashed.TrashedAt);
        Assert.False(other.IsTrashed);

        // Restored, a task comes back where it was, just without the list.
        open.Restore();
        Assert.Equal(ViewKind.Today, TaskViews.ViewOf(open, Today));
    }

    [Fact]
    public void Built_in_lists_have_names()
    {
        foreach (var view in Enum.GetValues<ViewKind>())
            Assert.NotEmpty(TaskViews.Title(view));
        Assert.Equal("A qualquer altura", TaskViews.Title(ViewKind.Anytime));
    }
}

public class ListNamesTests
{
    private static readonly Project[] Lists = [new() { Name = "Casa" }, new() { Name = "Férias 2027" }];

    [Theory]
    [InlineData("Trabalho", ListNameProblem.None)]
    [InlineData("", ListNameProblem.Missing)]
    [InlineData("   ", ListNameProblem.Missing)]
    [InlineData("casa", ListNameProblem.Taken)]
    [InlineData("  CASÁ ", ListNameProblem.Taken)]
    [InlineData("ferias   2027", ListNameProblem.Taken)]
    [InlineData("Casas", ListNameProblem.None)]
    public void Names_are_checked(string name, ListNameProblem expected)
    {
        Assert.Equal(expected, ListNames.Check(name, Lists));
    }

    [Fact]
    public void Long_names_are_refused()
    {
        Assert.Equal(ListNameProblem.None, ListNames.Check(new string('x', ListNames.MaxLength), Lists));
        Assert.Equal(ListNameProblem.TooLong, ListNames.Check(new string('x', ListNames.MaxLength + 1), Lists));
    }

    [Fact]
    public void A_list_can_be_renamed_to_another_spelling_of_its_own_name()
    {
        Assert.Equal(ListNameProblem.None, ListNames.Check("CASA", Lists, self: Lists[0]));
        Assert.Equal(ListNameProblem.Taken, ListNames.Check("férias 2027", Lists, self: Lists[0]));
    }

    [Fact]
    public void Names_are_kept_on_one_line()
    {
        Assert.Equal("Casa de férias", ListNames.Clean("  Casa\r\n de   férias "));
    }

    [Fact]
    public void Every_problem_has_a_message()
    {
        foreach (var problem in Enum.GetValues<ListNameProblem>().Where(p => p != ListNameProblem.None))
            Assert.NotEmpty(ListNames.Describe(problem));
    }
}

public class WhenTextTests
{
    [Fact]
    public void Rows_in_a_list_say_when_their_task_is_planned()
    {
        var today = PtDates.Today();

        Assert.Equal("Hoje", new TodoItem { When = WhenKind.Today }.WhenText);
        Assert.Equal("Esta noite", new TodoItem { When = WhenKind.Today, IsEvening = true }.WhenText);
        Assert.Equal("Amanhã", new TodoItem { When = WhenKind.Upcoming, ScheduledDate = today.AddDays(1) }.WhenText);
        Assert.Equal(PtDates.Short(today.AddDays(5), today), new TodoItem { When = WhenKind.Upcoming, ScheduledDate = today.AddDays(5) }.WhenText);
        Assert.Equal("Hoje", new TodoItem { When = WhenKind.Upcoming, ScheduledDate = today.AddDays(-2) }.WhenText);
        Assert.Equal("", new TodoItem { When = WhenKind.Anytime }.WhenText);
        Assert.Equal("", new TodoItem { When = WhenKind.Someday }.WhenText);
        Assert.False(new TodoItem { When = WhenKind.Someday }.HasWhenText);
        Assert.True(new TodoItem { When = WhenKind.Today }.HasWhenText);
    }

    [Fact]
    public void Changing_when_or_the_day_notifies_the_label()
    {
        var item = new TodoItem { When = WhenKind.Upcoming, ScheduledDate = new DateOnly(2030, 1, 1) };
        var changed = new List<string?>();
        ((INotifyPropertyChanged)item).PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        item.RefreshDates();
        Assert.Contains(nameof(TodoItem.WhenText), changed);

        changed.Clear();
        item.IsEvening = true;
        Assert.Contains(nameof(TodoItem.WhenText), changed);

        changed.Clear();
        item.When = WhenKind.Anytime;
        Assert.Contains(nameof(TodoItem.HasWhenText), changed);
    }

    [Fact]
    public void The_list_name_is_shown_when_there_is_one()
    {
        var item = new TodoItem();
        Assert.False(item.HasProject);

        item.ProjectName = "Casa";

        Assert.True(item.HasProject);
    }
}
