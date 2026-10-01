using System.ComponentModel;
using Teta.Models;

namespace Teta.Tests;

public class PtDatesTests
{
    private static readonly DateOnly Today = new(2026, 10, 1);

    [Fact]
    public void Long_and_short_forms()
    {
        Assert.Equal("quinta-feira, 1 de outubro", PtDates.Long(Today, Today));
        Assert.Equal("qui, 1 out", PtDates.Short(Today, Today));
        Assert.Equal("sexta-feira, 1 de janeiro de 2027", PtDates.Long(new DateOnly(2027, 1, 1), Today));
        Assert.Equal("sex, 1 jan 2027", PtDates.Short(new DateOnly(2027, 1, 1), Today));
    }

    [Fact]
    public void Relative_names_the_nearby_days()
    {
        Assert.Equal("Hoje", PtDates.Relative(Today, Today));
        Assert.Equal("Amanhã", PtDates.Relative(Today.AddDays(1), Today));
        Assert.Equal("Ontem", PtDates.Relative(Today.AddDays(-1), Today));
        Assert.Equal("sáb, 3 out", PtDates.Relative(Today.AddDays(2), Today));
        Assert.Equal("sábado, 3 de outubro", PtDates.Relative(Today.AddDays(2), Today, longForm: true));
    }

    [Fact]
    public void Capitalize_only_touches_the_first_letter()
    {
        Assert.Equal("Quinta-feira, 1 de outubro", PtDates.Capitalize("quinta-feira, 1 de outubro"));
        Assert.Equal("", PtDates.Capitalize(""));
    }
}

public class TagTextTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("casa", "#casa")]
    [InlineData("#trabalho #casa", "#trabalho #casa")]
    [InlineData("trabalho, casa; lazer", "#trabalho #casa #lazer")]
    [InlineData("##casa #Casa CASA", "#casa")]
    [InlineData("#a#b", "#a #b")]
    [InlineData("  #  # ", "")]
    [InlineData("#férias", "#férias")]
    public void Normalize(string typed, string expected)
    {
        Assert.Equal(expected, TagText.Normalize(typed));
    }

    [Fact]
    public void Long_tags_are_cut()
    {
        Assert.Equal("#" + new string('x', TagText.MaxLength), TagText.Normalize(new string('x', 100)));
    }
}

public class TodoItemTests
{
    [Fact]
    public void Details_follow_notes_tags_and_checklist()
    {
        var item = new TodoItem { Title = "x" };
        var changed = new List<string?>();
        item.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.False(item.HasDetails);

        item.Checklist.Add(new ChecklistItem { Text = "a" });
        Assert.True(item.HasDetails);
        Assert.Equal("0/1", item.ChecklistSummary);
        Assert.Contains(nameof(TodoItem.HasDetails), changed);

        changed.Clear();
        item.Checklist[0].IsDone = true;
        Assert.Equal("1/1", item.ChecklistSummary);
        Assert.Contains(nameof(TodoItem.ChecklistSummary), changed);
    }

    [Fact]
    public void An_empty_title_still_shows_something()
    {
        Assert.Equal("Sem título", new TodoItem().DisplayTitle);
        Assert.Equal("x", new TodoItem { Title = "x" }.DisplayTitle);
    }

    [Fact]
    public void Deadline_labels()
    {
        var today = PtDates.Today();
        var item = new TodoItem { Deadline = today };
        Assert.Equal("Hoje", item.DeadlineText);
        Assert.True(item.IsDeadlineDue);

        item.Deadline = today.AddDays(1);
        Assert.Equal("Amanhã", item.DeadlineText);
        Assert.False(item.IsDeadlineDue);

        item.Deadline = null;
        Assert.False(item.HasDeadline);
        Assert.Equal("", item.DeadlineText);
    }

    [Fact]
    public void Changing_the_deadline_notifies_its_labels()
    {
        var item = new TodoItem();
        var changed = new List<string?>();
        ((INotifyPropertyChanged)item).PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        item.Deadline = new DateOnly(2030, 1, 1);

        Assert.Contains(nameof(TodoItem.HasDeadline), changed);
        Assert.Contains(nameof(TodoItem.DeadlineText), changed);
        Assert.Contains(nameof(TodoItem.IsDeadlineDue), changed);
    }
}
