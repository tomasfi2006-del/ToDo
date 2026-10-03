using System.Text.Json.Serialization;

namespace Teta.Persistence;

// The shape of teta.json. Version 0 (before "SchemaVersion" existed) used the same names,
// with timestamps for dates and "DayPart" for the time of day; TodoRepository reads both.
// Enums and dates are strings here so an unexpected value can't make the whole file unreadable.

public sealed class StoreData
{
    public int SchemaVersion { get; set; }
    public List<ProjectData>? Projects { get; set; } = [];
    public List<TodoData>? Items { get; set; } = [];

    /// <summary>Tags with a colour picked. Missing before round 4.</summary>
    public List<TagData>? Tags { get; set; }

    /// <summary>Groups of lists. Missing until one is made.</summary>
    public List<AreaData>? Areas { get; set; }

    /// <summary>Headings inside lists. Missing until one is made.</summary>
    public List<HeadingData>? Headings { get; set; }
}

public sealed class AreaData
{
    public Guid Id { get; set; }
    public string? Name { get; set; }
}

public sealed class HeadingData
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string? Title { get; set; }
}

public sealed class TagData
{
    public string? Name { get; set; }
    public int Color { get; set; }
}

public sealed class ProjectData
{
    public Guid Id { get; set; }
    public string? Name { get; set; }

    /// <summary>Missing in files from version 0.</summary>
    public DateTimeOffset? CreatedAt { get; set; }

    /// <summary>The colour picked for the list (an index); missing when it has none.</summary>
    public int? Color { get; set; }

    /// <summary>The icon picked for the list; missing for the default.</summary>
    public string? Icon { get; set; }

    /// <summary>The area the list is in; missing when it has none.</summary>
    public Guid? AreaId { get; set; }

    /// <summary>The list tints its tasks with its colour; missing when it doesn't.</summary>
    public bool? TintTasks { get; set; }
}

public sealed class TodoData
{
    public Guid Id { get; set; }
    public DateTimeOffset? CreatedAt { get; set; }
    public string? Title { get; set; }
    public string? Notes { get; set; }
    public string? When { get; set; }
    public bool IsEvening { get; set; }

    /// <summary>Version 0 only: "Morning", "Afternoon" or "Evening".</summary>
    public string? DayPart { get; set; }

    /// <summary>"yyyy-MM-dd" (version 0: a timestamp).</summary>
    public string? ScheduledDate { get; set; }

    /// <summary>"yyyy-MM-dd" (version 0: a timestamp).</summary>
    public string? Deadline { get; set; }

    public string? Tags { get; set; }
    public bool IsDone { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public bool IsTrashed { get; set; }
    public DateTimeOffset? TrashedAt { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? ParentId { get; set; }

    /// <summary>Its place in the lists. Missing before round 4: the order of the file is used.</summary>
    public double? Order { get; set; }

    public bool IsFavorite { get; set; }

    /// <summary>The heading of its list it sits under; missing when none.</summary>
    public Guid? HeadingId { get; set; }

    /// <summary>"Daily", "Weekly", "Monthly" or "Yearly"; missing when it doesn't repeat.</summary>
    public string? Repeat { get; set; }

    /// <summary>The completed task whose repeat made this one.</summary>
    public Guid? RepeatedFrom { get; set; }

    public DateTimeOffset? Reminder { get; set; }
    public DateTimeOffset? RemindedAt { get; set; }

    /// <summary>Before round 4: one checklist without a title. Read, never written.</summary>
    public List<ChecklistItemData>? Checklist { get; set; }

    public List<ChecklistData>? Checklists { get; set; }
}

public sealed class ChecklistData
{
    public string? Title { get; set; }
    public List<ChecklistItemData>? Items { get; set; }
}

public sealed class ChecklistItemData
{
    public string? Text { get; set; }
    public bool IsDone { get; set; }
}

[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault)]
[JsonSerializable(typeof(StoreData))]
internal sealed partial class StoreJsonContext : JsonSerializerContext;
