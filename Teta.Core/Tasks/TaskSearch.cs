using Teta.Models;

namespace Teta.Tasks;

/// <summary>
/// The search box. Every word typed has to appear in the task (title, notes, tags, checklists or
/// the name of its list), ignoring case and accents; a word starting with '#' has to be one of
/// its tags. The Logbook is searched too, the Trash isn't. Results are grouped by where the
/// tasks are, in the order of the side menu.
/// </summary>
public static class TaskSearch
{
    private static readonly ViewKind[] Places =
        [ViewKind.Inbox, ViewKind.Today, ViewKind.Upcoming, ViewKind.Anytime, ViewKind.Someday, ViewKind.Logbook];

    private static readonly char[] Spaces = [' ', '\t', '\r', '\n'];

    /// <summary>Whether <paramref name="query"/> has anything to look for.</summary>
    public static bool IsEmpty(string query) => Parse(query) is { Words.Count: 0, Tags.Count: 0 };

    public static IReadOnlyList<TaskSection> Find(IEnumerable<TodoItem> items, string query, DateOnly today)
    {
        var (words, tags) = Parse(query);
        if (words.Count == 0 && tags.Count == 0)
            return [];

        var found = new Dictionary<ViewKind, List<TodoItem>>();
        foreach (var item in items)
        {
            if (item.IsTrashed || !Matches(item, words, tags))
                continue;
            var place = TaskViews.IsInLogbook(item, today) ? ViewKind.Logbook : TaskViews.ViewOf(item, today);
            if (!found.TryGetValue(place, out var list))
                found[place] = list = [];
            list.Add(item);
        }

        var sections = new List<TaskSection>();
        foreach (var place in Places)
        {
            if (!found.TryGetValue(place, out var list))
                continue;
            IReadOnlyList<TodoItem> ordered = place switch
            {
                ViewKind.Upcoming => list.OrderBy(i => i.ScheduledDate).ToList(),
                ViewKind.Logbook => list.OrderByDescending(i => i.CompletedAt ?? DateTimeOffset.MinValue).ToList(),
                _ => list,
            };
            sections.Add(new TaskSection("search-" + place, TaskViews.Title(place), false, ordered));
        }
        return sections;
    }

    private static (List<string> Words, List<string> Tags) Parse(string query)
    {
        List<string> words = [], tags = [];
        foreach (var part in query.Split(Spaces, StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith('#'))
            {
                if (part.TrimStart('#') is { Length: > 0 } tag)
                    tags.Add(TextFold.Fold(tag));
            }
            else
            {
                words.Add(TextFold.Fold(part));
            }
        }
        return (words, tags);
    }

    private static bool Matches(TodoItem item, List<string> words, List<string> tags)
    {
        if (tags.Count > 0)
        {
            var own = TagText.Split(item.Tags).Select(TextFold.Fold).ToHashSet(StringComparer.Ordinal);
            if (!tags.All(own.Contains))
                return false;
        }
        if (words.Count == 0)
            return true;

        var text = TextFold.Fold(string.Join('\n',
            [item.Title, item.Notes, item.Tags, item.ProjectName,
             .. item.Checklists.Select(c => c.Title), .. item.Checklists.SelectMany(c => c.Items).Select(c => c.Text)]));
        return words.All(w => text.Contains(w, StringComparison.Ordinal));
    }
}
