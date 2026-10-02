using Teta.Models;
using Teta.Tasks;

namespace Teta.Tests;

public class TaskDraftTests
{
    private static readonly DateOnly Today = new(2026, 10, 1);
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 30, 0, TimeSpan.FromHours(1));

    private static TodoItem Create(TaskDraft draft)
    {
        var item = draft.TryCreate(Today, Now, out var problem);
        Assert.Equal(DraftProblem.None, problem);
        return Assert.IsType<TodoItem>(item);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\r\n")]
    public void A_title_is_required(string title)
    {
        var draft = new TaskDraft { Title = title };

        Assert.Null(draft.TryCreate(Today, Now, out var problem));
        Assert.Equal(DraftProblem.MissingTitle, problem);
    }

    [Fact]
    public void The_title_is_trimmed_and_kept_on_one_line()
    {
        var item = Create(new TaskDraft { Title = "  Comprar pão\r\n e leite  " });

        Assert.Equal("Comprar pão e leite", item.Title);
    }

    [Fact]
    public void Urls_and_hash_numbers_in_the_title_are_left_alone()
    {
        var item = Create(new TaskDraft { Title = "Ver https://example.com // e o issue #42" });

        Assert.Equal("Ver https://example.com // e o issue #42", item.Title);
        Assert.Equal("", item.Notes);
        Assert.Equal("", item.Tags);
    }

    [Fact]
    public void Titles_over_the_limit_are_refused()
    {
        var draft = new TaskDraft { Title = new string('a', TaskDraft.MaxTitleLength + 1) };

        Assert.Equal(DraftProblem.TitleTooLong, draft.Check(Today));
        draft.Title = new string('a', TaskDraft.MaxTitleLength);
        Assert.Equal(DraftProblem.None, draft.Check(Today));
    }

    [Fact]
    public void Everything_typed_ends_up_on_the_task()
    {
        var draft = new TaskDraft
        {
            Title = "Preparar a reunião",
            Notes = "  Levar o portátil.\n",
            Tags = "trabalho, #casa ##Casa",
            Deadline = Today.AddDays(3),
        };
        var slides = new DraftChecklist { Title = " Apresentação ", PendingItem = "Ensaiar" };
        slides.Items.Add(new DraftChecklistItem("  Slides "));
        slides.Items.Add(new DraftChecklistItem("   "));
        slides.Items.Add(new DraftChecklistItem("Agenda"));
        draft.Checklists.Add(slides);
        draft.Checklists.Add(new DraftChecklist { Title = "   " });
        var untitled = new DraftChecklist();
        untitled.Items.Add(new DraftChecklistItem("Café"));
        draft.Checklists.Add(untitled);

        var item = Create(draft);

        Assert.Equal("Levar o portátil.", item.Notes);
        Assert.Equal("#trabalho #casa", item.Tags);
        Assert.Equal(Today.AddDays(3), item.Deadline);
        // Blank checklists and items go; the item still in the "add" box stays.
        Assert.Equal(["Apresentação", ""], item.Checklists.Select(c => c.Title));
        Assert.Equal(["Slides", "Agenda", "Ensaiar"], item.Checklists[0].Items.Select(c => c.Text));
        Assert.Equal(["Café"], item.Checklists[1].Items.Select(c => c.Text));
        Assert.All(item.Checklists.SelectMany(c => c.Items), c => Assert.False(c.IsDone));
        Assert.Equal(Now, item.CreatedAt);
        Assert.False(item.IsDone);
        Assert.False(item.IsTrashed);
    }

    [Theory]
    [InlineData(WhenChoice.Inbox, WhenKind.Inbox, false, null)]
    [InlineData(WhenChoice.Today, WhenKind.Today, false, null)]
    [InlineData(WhenChoice.Evening, WhenKind.Today, true, null)]
    [InlineData(WhenChoice.Tomorrow, WhenKind.Upcoming, false, 1)]
    [InlineData(WhenChoice.Anytime, WhenKind.Anytime, false, null)]
    [InlineData(WhenChoice.Someday, WhenKind.Someday, false, null)]
    public void When_choices_map_to_lists(WhenChoice choice, WhenKind when, bool evening, int? daysAhead)
    {
        var item = Create(new TaskDraft { Title = "x", When = choice });

        Assert.Equal(when, item.When);
        Assert.Equal(evening, item.IsEvening);
        Assert.Equal(daysAhead is { } d ? Today.AddDays(d) : null, item.ScheduledDate);
    }

    [Fact]
    public void A_picked_date_schedules_the_task()
    {
        var item = Create(new TaskDraft { Title = "x", When = WhenChoice.Date, Date = Today.AddDays(9) });

        Assert.Equal(WhenKind.Upcoming, item.When);
        Assert.Equal(Today.AddDays(9), item.ScheduledDate);
    }

    [Fact]
    public void Picking_today_puts_the_task_in_today()
    {
        var item = Create(new TaskDraft { Title = "x", When = WhenChoice.Date, Date = Today });

        Assert.Equal(WhenKind.Today, item.When);
        Assert.Null(item.ScheduledDate);
    }

    [Fact]
    public void Date_problems_show_even_before_a_title_is_typed()
    {
        var draft = new TaskDraft { When = WhenChoice.Date };
        Assert.Equal(DraftProblem.MissingDate, draft.Check(Today));

        draft.Date = Today.AddDays(-1);
        Assert.Equal(DraftProblem.DateInPast, draft.Check(Today));

        draft.Date = Today;
        draft.Deadline = Today.AddDays(-2);
        Assert.Equal(DraftProblem.DeadlineInPast, draft.Check(Today));

        draft.Deadline = Today;
        Assert.Equal(DraftProblem.MissingTitle, draft.Check(Today));
    }

    [Fact]
    public void A_picked_date_is_ignored_unless_the_date_choice_is_selected()
    {
        var item = Create(new TaskDraft { Title = "x", When = WhenChoice.Someday, Date = Today.AddDays(-5) });

        Assert.Equal(WhenKind.Someday, item.When);
        Assert.Null(item.ScheduledDate);
    }

    [Fact]
    public void Clear_empties_everything_and_selects_the_given_choice()
    {
        var draft = new TaskDraft { Title = "x", Notes = "n", Tags = "#t", When = WhenChoice.Date, Date = Today, Deadline = Today };
        draft.Checklists.Add(new DraftChecklist { Title = "c" });
        Assert.True(draft.IsDirty);

        draft.Clear(WhenChoice.Someday);

        Assert.False(draft.IsDirty);
        Assert.Equal(WhenChoice.Someday, draft.When);
        Assert.Empty(draft.Checklists);
        Assert.Null(draft.Date);
        Assert.Null(draft.Deadline);
    }

    [Fact]
    public void Choosing_when_alone_does_not_make_the_draft_dirty()
    {
        Assert.False(new TaskDraft { When = WhenChoice.Evening }.IsDirty);
        Assert.True(new TaskDraft { Tags = "#a" }.IsDirty);
    }

    [Theory]
    [InlineData(ViewKind.Inbox, WhenChoice.Inbox)]
    [InlineData(ViewKind.Today, WhenChoice.Today)]
    [InlineData(ViewKind.Upcoming, WhenChoice.Tomorrow)]
    [InlineData(ViewKind.Anytime, WhenChoice.Anytime)]
    [InlineData(ViewKind.Someday, WhenChoice.Someday)]
    [InlineData(ViewKind.Logbook, WhenChoice.Inbox)]
    [InlineData(ViewKind.Trash, WhenChoice.Inbox)]
    [InlineData(ViewKind.Project, WhenChoice.Anytime)]
    public void The_default_choice_keeps_the_task_in_the_current_list(ViewKind view, WhenChoice expected)
    {
        Assert.Equal(expected, TaskDraft.DefaultFor(view));
    }

    [Fact]
    public void A_task_created_with_the_default_choice_shows_in_that_list()
    {
        foreach (var view in new[] { ViewKind.Inbox, ViewKind.Today, ViewKind.Upcoming, ViewKind.Anytime, ViewKind.Someday })
        {
            var item = Create(new TaskDraft { Title = "x", When = TaskDraft.DefaultFor(view) });
            Assert.True(TaskViews.Shows(view, item, Today), $"{view}");
        }
    }

    [Fact]
    public void Picking_a_list_takes_the_draft_out_of_the_inbox()
    {
        var list = Guid.NewGuid();
        var draft = new TaskDraft { Title = "x", When = WhenChoice.Inbox };

        draft.ProjectId = list;
        Assert.Equal(WhenChoice.Anytime, draft.When);

        // Any other choice keeps the list.
        draft.When = WhenChoice.Someday;
        Assert.Equal(list, draft.ProjectId);

        var item = Create(draft);
        Assert.Equal(list, item.ProjectId);
        Assert.Equal(WhenKind.Someday, item.When);
    }

    [Fact]
    public void Picking_the_inbox_drops_the_list()
    {
        var draft = new TaskDraft { Title = "x", ProjectId = Guid.NewGuid() };

        draft.When = WhenChoice.Inbox;

        Assert.Null(draft.ProjectId);
        Assert.Null(Create(draft).ProjectId);
    }

    [Fact]
    public void Clear_can_start_the_next_task_in_a_list()
    {
        var list = Guid.NewGuid();
        var draft = new TaskDraft { Title = "x", When = WhenChoice.Today, ProjectId = Guid.NewGuid() };

        draft.Clear(WhenChoice.Anytime, list);
        Assert.Equal((WhenChoice.Anytime, (Guid?)list), (draft.When, draft.ProjectId));
        Assert.False(draft.IsDirty);

        draft.Clear(WhenChoice.Inbox, list);
        Assert.Equal((WhenChoice.Inbox, (Guid?)null), (draft.When, draft.ProjectId));
    }

    [Fact]
    public void An_empty_checklist_does_not_make_the_draft_dirty()
    {
        var draft = new TaskDraft();
        draft.Checklists.Add(new DraftChecklist());
        Assert.False(draft.IsDirty);

        draft.Checklists[0].PendingItem = "Pão";
        Assert.True(draft.IsDirty);

        draft.Checklists[0].AddPending();
        Assert.Equal("", draft.Checklists[0].PendingItem);
        Assert.Equal("Pão", Assert.Single(draft.Checklists[0].Items).Text);
    }

    [Fact]
    public void Subtasks_can_be_added_and_collected()
    {
        var draft = new TaskDraft();
        Assert.False(draft.IsDirty);

        draft.PendingSubtask = "Subtask 1";
        Assert.True(draft.IsDirty);

        draft.AddPendingSubtask();
        Assert.Equal("", draft.PendingSubtask);
        Assert.Single(draft.Subtasks);
        Assert.Equal("Subtask 1", draft.Subtasks[0].Title);

        draft.PendingSubtask = "Subtask 2";
        var collected = draft.CollectSubtasks();
        Assert.Equal(2, collected.Count);
        Assert.Equal(["Subtask 1", "Subtask 2"], collected);
    }

    [Fact]
    public void Clear_resets_subtasks()
    {
        var draft = new TaskDraft { Title = "Main Task" };
        draft.Subtasks.Add(new DraftSubtaskItem("Sub 1"));
        draft.HasSubtasksSection = true;

        draft.Clear(WhenChoice.Inbox, null);
        Assert.Empty(draft.Subtasks);
        Assert.False(draft.HasSubtasksSection);
        Assert.False(draft.IsDirty);
    }

    [Fact]
    public void Every_problem_has_a_message()
    {
        foreach (var problem in Enum.GetValues<DraftProblem>().Where(p => p != DraftProblem.None))
            Assert.NotEmpty(TaskDraft.Describe(problem));
    }
}
