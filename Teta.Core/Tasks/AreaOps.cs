using Teta.Models;

namespace Teta.Tasks;

/// <summary>What can be done with areas and with the headings of a list.</summary>
public static class AreaOps
{
    /// <summary>Deletes <paramref name="area"/>; its lists stay, without an area.</summary>
    public static void Delete(Area area, ICollection<Area> areas, IEnumerable<Project> projects)
    {
        foreach (var project in projects)
            if (project.AreaId == area.Id)
                project.AreaId = null;
        areas.Remove(area);
    }

    /// <summary>The lists of an area, in the order given (null: the lists that have none).</summary>
    public static List<Project> ListsOf(IEnumerable<Project> projects, Area? area) =>
        projects.Where(p => p.AreaId == area?.Id).ToList();

    /// <summary>A list's area is one that exists; anything else means none.</summary>
    public static Guid? Valid(Guid? areaId, IEnumerable<Area> areas) => areaId is { } id && areas.Any(a => a.Id == id) ? id : null;
}

/// <summary>Headings: blocks inside a list.</summary>
public static class HeadingOps
{
    /// <summary>The headings of a list, in the order they were made.</summary>
    public static List<Heading> Of(IEnumerable<Heading> headings, Guid? projectId) =>
        projectId is null ? [] : headings.Where(h => h.ProjectId == projectId).ToList();

    /// <summary>
    /// Puts tasks under a heading (null: under none). A task only goes under a heading of its own
    /// list. Returns the tasks that moved.
    /// </summary>
    public static IReadOnlyList<TodoItem> Assign(IEnumerable<TodoItem> tasks, Heading? heading)
    {
        var moved = new List<TodoItem>();
        foreach (var task in tasks)
        {
            if (heading is not null && task.ProjectId != heading.ProjectId)
                continue;
            if (task.HeadingId != heading?.Id)
            {
                task.HeadingId = heading?.Id;
                moved.Add(task);
            }
        }
        return moved;
    }

    /// <summary>Deletes <paramref name="heading"/>; its tasks stay in the list, under none.</summary>
    public static void Delete(Heading heading, ICollection<Heading> headings, IEnumerable<TodoItem> items)
    {
        foreach (var item in items)
            if (item.HeadingId == heading.Id)
                item.HeadingId = null;
        headings.Remove(heading);
    }

    /// <summary>A task that left the list of its heading (or whose heading is gone) is under none.</summary>
    public static void Tidy(TodoItem item, IEnumerable<Heading> headings)
    {
        if (item.HeadingId is not { } id)
            return;
        var heading = headings.FirstOrDefault(h => h.Id == id);
        if (heading is null || heading.ProjectId != item.ProjectId)
            item.HeadingId = null;
    }
}
