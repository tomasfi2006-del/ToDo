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
    public void Completed_or_trashed_tasks_older_than_30_days_are_expired()
    {
        var recentDone = new TodoItem
        {
            Title = "Recent done",
            CompletedAt = Now.AddDays(-10),
            IsDone = true,
            IsFavorite = false,
        };
        var oldDone = new TodoItem
        {
            Title = "Old done",
            CompletedAt = Now.AddDays(-31),
            IsDone = true,
            IsFavorite = false,
        };
        var oldTrashed = new TodoItem
        {
            Title = "Old trashed",
            TrashedAt = Now.AddDays(-35),
            IsTrashed = true,
            IsFavorite = false,
        };

        var expired = TaskCleanup.Expired([recentDone, oldDone, oldTrashed], Now);

        Assert.Equal(2, expired.Count);
        Assert.Contains(oldDone, expired);
        Assert.Contains(oldTrashed, expired);
        Assert.DoesNotContain(recentDone, expired);
    }

    [Fact]
    public void Subtasks_of_favorited_parents_are_protected()
    {
        var parentFav = new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Parent fav",
            IsFavorite = true,
            IsDone = true,
            CompletedAt = Now.AddDays(-50),
        };
        var subtask = new TodoItem
        {
            Id = Guid.NewGuid(),
            ParentId = parentFav.Id,
            Title = "Subtask of fav",
            IsFavorite = false,
            IsDone = true,
            CompletedAt = Now.AddDays(-50),
        };

        var expired = TaskCleanup.Expired([parentFav, subtask], Now);
        Assert.Empty(expired);
    }
}
