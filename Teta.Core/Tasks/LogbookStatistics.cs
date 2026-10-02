using Teta.Models;

namespace Teta.Tasks;

/// <summary>How many tasks were completed on a day.</summary>
public readonly record struct DayCount(DateOnly Day, int Count);

/// <summary>What the Logbook says about how much got done.</summary>
/// <param name="Today">Completed today.</param>
/// <param name="Week">Completed in the last 7 days, today included.</param>
/// <param name="Total">Completed ever (and kept).</param>
/// <param name="Streak">Days in a row with something completed, up to today (or up to yesterday, if today has nothing yet).</param>
/// <param name="BestDay">The most completed in one day.</param>
/// <param name="Days">The last days, the oldest first, today last.</param>
public sealed record LogbookStats(int Today, int Week, int Total, int Streak, int BestDay, IReadOnlyList<DayCount> Days);

public static class LogbookStatistics
{
    public static LogbookStats Compute(IEnumerable<TodoItem> items, DateOnly today, int days = 14)
    {
        var perDay = items
            .Where(i => i.IsDone && !i.IsTrashed && i.CompletedOn is not null)
            .GroupBy(i => i.CompletedOn!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        int On(DateOnly day) => perDay.TryGetValue(day, out var n) ? n : 0;

        var last = Enumerable.Range(0, days).Select(back => today.AddDays(back - days + 1)).Select(d => new DayCount(d, On(d))).ToList();

        // A day without anything yet doesn't break a streak that was alive yesterday.
        var streak = 0;
        for (var day = On(today) > 0 ? today : today.AddDays(-1); On(day) > 0; day = day.AddDays(-1))
            streak++;

        return new LogbookStats(
            Today: On(today),
            Week: Enumerable.Range(0, 7).Sum(back => On(today.AddDays(-back))),
            Total: perDay.Values.Sum(),
            Streak: streak,
            BestDay: perDay.Values.DefaultIfEmpty(0).Max(),
            Days: last);
    }
}
