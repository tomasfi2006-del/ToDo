using Teta.Models;
using Teta.Tasks;

namespace Teta.Tests;

public class LogbookStatisticsTests
{
    private static readonly DateOnly Today = new(2026, 10, 7);

    private static TodoItem DoneOn(DateOnly day, bool trashed = false)
    {
        var item = new TodoItem { Title = "x" };
        item.SetDone(true, new DateTimeOffset(day.ToDateTime(new TimeOnly(12, 0))));
        if (trashed)
            item.MoveToTrash(DateTimeOffset.UnixEpoch);
        return item;
    }

    private static TodoItem[] Many(DateOnly day, int n) => Enumerable.Range(0, n).Select(_ => DoneOn(day)).ToArray();

    [Fact]
    public void Nothing_done_is_all_zeros_with_a_row_of_days()
    {
        var stats = LogbookStatistics.Compute([], Today);

        Assert.Equal((0, 0, 0, 0, 0), (stats.Today, stats.Week, stats.Total, stats.Streak, stats.BestDay));
        Assert.Equal(14, stats.Days.Count);
        Assert.Equal(Today, stats.Days[^1].Day);
        Assert.Equal(Today.AddDays(-13), stats.Days[0].Day);
    }

    [Fact]
    public void Counts_are_per_day_and_for_the_last_seven_days()
    {
        TodoItem[] items = [.. Many(Today, 3), .. Many(Today.AddDays(-6), 2), .. Many(Today.AddDays(-7), 5)];

        var stats = LogbookStatistics.Compute(items, Today);

        Assert.Equal(3, stats.Today);
        Assert.Equal(5, stats.Week);          // the 7th day back is out
        Assert.Equal(10, stats.Total);
        Assert.Equal(5, stats.BestDay);
        Assert.Equal(3, stats.Days[^1].Count);
        Assert.Equal(5, stats.Days.First(d => d.Day == Today.AddDays(-7)).Count);
    }

    [Fact]
    public void Open_and_trashed_tasks_do_not_count()
    {
        TodoItem[] items = [new TodoItem { Title = "open" }, DoneOn(Today, trashed: true), DoneOn(Today)];

        Assert.Equal(1, LogbookStatistics.Compute(items, Today).Total);
    }

    [Fact]
    public void A_streak_counts_the_days_in_a_row_up_to_today()
    {
        TodoItem[] items = [DoneOn(Today), DoneOn(Today.AddDays(-1)), DoneOn(Today.AddDays(-2)), DoneOn(Today.AddDays(-4))];

        Assert.Equal(3, LogbookStatistics.Compute(items, Today).Streak);
    }

    [Fact]
    public void A_streak_alive_yesterday_survives_a_day_with_nothing_yet()
    {
        TodoItem[] items = [DoneOn(Today.AddDays(-1)), DoneOn(Today.AddDays(-2))];

        Assert.Equal(2, LogbookStatistics.Compute(items, Today).Streak);
    }

    [Fact]
    public void A_streak_ended_before_yesterday_is_over()
    {
        TodoItem[] items = [DoneOn(Today.AddDays(-2)), DoneOn(Today.AddDays(-3))];

        Assert.Equal(0, LogbookStatistics.Compute(items, Today).Streak);
    }
}
