using Teta.Models;
using Teta.Tasks;

namespace Teta.Tests;

public class TaskCleanupTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Open_tasks_are_never_expired()
    {
        var oldOpen = new TodoItem
        {
            Title = "Old open task",
            CreatedAt = Now.AddDays(-60),
            IsDone = false,
            IsTrashed = false,
            IsFavorite = false,
        };

        var expired = TaskCleanup.Expired([oldOpen], Now);
        Assert.Empty(expired);
    }

    [Fact]
    public void Favorited_tasks_are_never_expired_even_if_done_or_trashed()
    {
        var oldDoneFav = new TodoItem
        {
            Title = "Old done fav",
            CreatedAt = Now.AddDays(-100),
            CompletedAt = Now.AddDays(-60),
            IsDone = true,
            IsFavorite = true,
        };
        var oldTrashedFav = new TodoItem
        {
            Title = "Old trashed fav",
            CreatedAt = Now.AddDays(-100),
            TrashedAt = Now.AddDays(-60),
            IsTrashed = true,
            IsFavorite = true,
        };

        var expired = TaskCleanup.Expired([oldDoneFav, oldTrashedFav], Now);
        Assert.Empty(expired);
    }

    [Fact]
    public void Tasks_in_the_trash_for_more_than_30_days_are_expired()
    {
        var recentTrashed = new TodoItem
        {
            Title = "Recent trashed",
            TrashedAt = Now.AddDays(-10),
            IsTrashed = true,
        };
        var oldTrashed = new TodoItem
        {
            Title = "Old trashed",
            TrashedAt = Now.AddDays(-35),
            IsTrashed = true,
        };
        var oldDoneTrashed = new TodoItem
        {
            Title = "Old done, then trashed",
            CompletedAt = Now.AddDays(-60),
            IsDone = true,
            TrashedAt = Now.AddDays(-31),
            IsTrashed = true,
        };

        var expired = TaskCleanup.Expired([recentTrashed, oldTrashed, oldDoneTrashed], Now);

        Assert.Equal([oldTrashed, oldDoneTrashed], expired);
    }

    [Fact]
    public void Completed_tasks_stay_in_the_logbook_for_good()
    {
        var oldDone = new TodoItem
        {
            Title = "Done a year ago",
            CreatedAt = Now.AddDays(-400),
            CompletedAt = Now.AddDays(-365),
            IsDone = true,
        };
        var doneWithoutDate = new TodoItem
        {
            Title = "Done, old file without a date",
            CreatedAt = Now.AddDays(-400),
            IsDone = true,
        };

        Assert.Empty(TaskCleanup.Expired([oldDone, doneWithoutDate], Now));
    }

    [Fact]
    public void A_trashed_task_without_dates_stays()
    {
        var trashed = new TodoItem { Title = "No dates", IsTrashed = true };

        Assert.Empty(TaskCleanup.Expired([trashed], Now));
    }

    [Fact]
    public void Subtasks_of_favorited_parents_are_protected()
    {
        var parentFav = new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Parent fav",
            IsFavorite = true,
        };
        var subtask = new TodoItem
        {
            Id = Guid.NewGuid(),
            ParentId = parentFav.Id,
            Title = "Subtask of fav",
            IsFavorite = false,
            IsTrashed = true,
            TrashedAt = Now.AddDays(-50),
        };

        var expired = TaskCleanup.Expired([parentFav, subtask], Now);
        Assert.Empty(expired);
    }
}
