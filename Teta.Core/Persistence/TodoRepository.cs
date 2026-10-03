using System.Globalization;
using System.Text.Json;
using Teta.Models;
using Teta.Tasks;

namespace Teta.Persistence;

public enum LoadStatus
{
    /// <summary>The data file was read.</summary>
    Loaded,

    /// <summary>There is no data file yet: a first run.</summary>
    Missing,

    /// <summary>The file was damaged. It was copied aside (<see cref="LoadResult.BackupPath"/>) and the list starts empty.</summary>
    Recovered,

    /// <summary>The file couldn't be read. Saving is off so nothing is written over it.</summary>
    Unreadable,

    /// <summary>A newer version of the app wrote the file. Saving is off so nothing it added is lost.</summary>
    NewerVersion,
}

public sealed record LoadResult(LoadStatus Status, IReadOnlyList<TodoItem> Items, string? BackupPath = null)
{
    /// <summary>The user's own lists.</summary>
    public IReadOnlyList<Project> Projects { get; init; } = [];

    /// <summary>The tags that have a colour picked.</summary>
    public IReadOnlyList<TagInfo> Tags { get; init; } = [];

    /// <summary>The groups of lists.</summary>
    public IReadOnlyList<Area> Areas { get; init; } = [];

    /// <summary>The headings inside lists.</summary>
    public IReadOnlyList<Heading> Headings { get; init; } = [];
}

public enum SaveResult { Saved, Skipped, Failed }

/// <summary>
/// Reads and writes the data file. Loading never throws and never loses data: a damaged file
/// is copied aside before anything replaces it, and one that can't be read is never written
/// over. Saving writes a temporary file and swaps it in, so a crash can't leave half a file.
/// </summary>
public sealed class TodoRepository
{
    public const int SchemaVersion = 1;

    public TodoRepository(string path)
    {
        FilePath = Path.GetFullPath(path);
    }

    public string FilePath { get; }

    /// <summary>Saving is off because the file on disk must not be replaced.</summary>
    public bool IsReadOnly { get; private set; }

    /// <summary>Reads the data file. Slow (disk), so call it off the UI thread.</summary>
    public LoadResult Load()
    {
        byte[] bytes;
        try
        {
            bytes = ReadAllBytes(FilePath);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return new(LoadStatus.Missing, []);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            IsReadOnly = true;
            return new(LoadStatus.Unreadable, []);
        }

        StoreData? data;
        try
        {
            var json = bytes.AsSpan();
            if (json.StartsWith("﻿"u8))
                json = json[3..];
            data = JsonSerializer.Deserialize(json, StoreJsonContext.Default.StoreData);
        }
        catch (JsonException)
        {
            data = null;
        }
        if (data is null)
            return SetAside();

        var areas = FromData(data.Areas ?? []);
        var projects = FromData(data.Projects ?? [], areas.Select(a => a.Id).ToHashSet());
        var tags = FromData(data.Tags ?? []);
        var headings = FromData(data.Headings ?? [], projects.Select(p => p.Id).ToHashSet());
        var items = FromData(data.Items ?? [], projects.Select(p => p.Id).ToHashSet());
        // A heading only holds tasks of its own list.
        foreach (var item in items)
            HeadingOps.Tidy(item, headings);
        Subtasks.Repair(items);
        TaskOrder.Repair(items);
        if (data.SchemaVersion > SchemaVersion)
        {
            IsReadOnly = true;
            return new(LoadStatus.NewerVersion, items) { Projects = projects, Tags = tags, Areas = areas, Headings = headings };
        }
        return new(LoadStatus.Loaded, items) { Projects = projects, Tags = tags, Areas = areas, Headings = headings };
    }

    /// <summary>Copies what to save. Call it on the thread that changes the items and lists.</summary>
    public StoreData Snapshot(
        IEnumerable<TodoItem> items, IEnumerable<Project> projects, IEnumerable<TagInfo>? tags = null,
        IEnumerable<Area>? areas = null, IEnumerable<Heading>? headings = null) => new()
    {
        Areas = areas?.Select(a => new AreaData { Id = a.Id, Name = a.Name }).ToList() is { Count: > 0 } areaList ? areaList : null,
        Headings = headings?.Select(h => new HeadingData { Id = h.Id, ProjectId = h.ProjectId, Title = h.Title }).ToList() is { Count: > 0 } headingList ? headingList : null,
        Tags = tags?.Select(t => new TagData { Name = t.Name, Color = t.Color }).ToList() is { Count: > 0 } list ? list : null,
        SchemaVersion = SchemaVersion,
        Projects = projects.Select(p => new ProjectData
        {
            Id = p.Id,
            Name = p.Name,
            CreatedAt = p.CreatedAt,
            Color = p.Color == Project.NoColor ? null : p.Color,
            Icon = p.Icon == ProjectIcons.Default ? null : p.Icon,
            AreaId = p.AreaId,
            TintTasks = p.TintTasks ? true : null,
        }).ToList(),
        Items = items.Select(ToData).ToList(),
    };

    /// <summary>Writes a snapshot. Fine off the UI thread, one call at a time.</summary>
    public SaveResult Save(StoreData data)
    {
        if (IsReadOnly)
            return SaveResult.Skipped;

        var temp = FilePath + ".tmp";
        try
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(data, StoreJsonContext.Default.StoreData);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(json);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, FilePath, overwrite: true);
            return SaveResult.Saved;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
            }
            return SaveResult.Failed;
        }
    }

    // Another program (antivirus, a sync client) can hold the file for a moment.
    private static byte[] ReadAllBytes(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return File.ReadAllBytes(path);
            }
            catch (IOException e) when (attempt < 3 && e is not (FileNotFoundException or DirectoryNotFoundException))
            {
                Thread.Sleep(100 * attempt);
            }
        }
    }

    private LoadResult SetAside()
    {
        try
        {
            var backup = BackupPath();
            File.Copy(FilePath, backup, overwrite: false);
            return new(LoadStatus.Recovered, [], backup);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            IsReadOnly = true;
            return new(LoadStatus.Unreadable, []);
        }
    }

    private string BackupPath()
    {
        var folder = Path.GetDirectoryName(FilePath)!;
        var name = Path.GetFileNameWithoutExtension(FilePath);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        for (var n = 1; ; n++)
        {
            var candidate = Path.Combine(folder, n == 1 ? $"{name}.corrupt-{stamp}.json" : $"{name}.corrupt-{stamp}-{n}.json");
            if (!File.Exists(candidate))
                return candidate;
        }
    }

    // Nameless areas go; a repeated id keeps the first.
    private static List<Area> FromData(List<AreaData> data)
    {
        var ids = new HashSet<Guid>();
        var areas = new List<Area>(data.Count);
        foreach (var d in data)
            if (d is not null && ListNames.Clean(d.Name ?? "") is { Length: > 0 } name)
                areas.Add(new Area { Id = UniqueId(d.Id, ids), Name = name });
        return areas;
    }

    // A heading of a list that isn't there goes; so does one without a title.
    private static List<Heading> FromData(List<HeadingData> data, HashSet<Guid> projects)
    {
        var ids = new HashSet<Guid>();
        var headings = new List<Heading>(data.Count);
        foreach (var d in data)
            if (d is not null && projects.Contains(d.ProjectId) && ListNames.Clean(d.Title ?? "") is { Length: > 0 } title)
                headings.Add(new Heading { Id = UniqueId(d.Id, ids), ProjectId = d.ProjectId, Title = title });
        return headings;
    }

    private static List<Project> FromData(List<ProjectData> data, HashSet<Guid> areas)
    {
        var ids = new HashSet<Guid>();
        var projects = new List<Project>(data.Count);
        foreach (var d in data)
        {
            if (d is null)
                continue;
            // A repeated id keeps its tasks with the first list that has it.
            var name = ListNames.Clean(d.Name ?? "");
            projects.Add(new Project
            {
                Id = UniqueId(d.Id, ids),
                CreatedAt = d.CreatedAt,
                Name = name.Length > 0 ? name : "Sem nome",
                Color = ProjectIcons.ClampColor(d.Color),
                Icon = ProjectIcons.Clamp(d.Icon),
                AreaId = d.AreaId is { } area && areas.Contains(area) ? area : null,
                TintTasks = d.TintTasks == true,
            });
        }
        return projects;
    }

    // Nameless entries go; a tag listed twice keeps its first colour.
    private static List<TagInfo> FromData(List<TagData> data)
    {
        var tags = new List<TagInfo>();
        foreach (var d in data)
        {
            if (d is null || TagText.Clean(d.Name ?? "") is not { Length: > 0 } name || TagOps.Find(tags, name) is not null)
                continue;
            tags.Add(new TagInfo(name, TagColors.Clamp(d.Color)));
        }
        return tags;
    }

    private static List<TodoItem> FromData(List<TodoData> data, HashSet<Guid> projects)
    {
        var ids = new HashSet<Guid>();
        var items = new List<TodoItem>(data.Count);
        foreach (var d in data)
            if (d is not null)
                items.Add(FromData(d, ids, projects));
        return items;
    }

    private static Guid UniqueId(Guid id, HashSet<Guid> ids)
    {
        while (id == Guid.Empty || !ids.Add(id))
            id = Guid.NewGuid();
        return id;
    }

    private static TodoItem FromData(TodoData d, HashSet<Guid> ids, HashSet<Guid> projects)
    {
        var id = UniqueId(d.Id, ids);

        var when = Enum.TryParse<WhenKind>(d.When, ignoreCase: true, out var w) && Enum.IsDefined(w) ? w : WhenKind.Inbox;
        var scheduled = ParseDate(d.ScheduledDate);
        if (when == WhenKind.Upcoming && scheduled is null)
            when = WhenKind.Anytime;
        if (when != WhenKind.Upcoming)
            scheduled = null;
        // A list that no longer exists is dropped, and a task in a list isn't in the Inbox.
        var project = d.ProjectId is { } p && projects.Contains(p) ? p : (Guid?)null;
        if (project is not null && when == WhenKind.Inbox)
            when = WhenKind.Anytime;

        var repeat = Enum.TryParse<RepeatKind>(d.Repeat, ignoreCase: true, out var r) && Enum.IsDefined(r) ? r : RepeatKind.None;

        var item = new TodoItem
        {
            Id = id,
            CreatedAt = d.CreatedAt,
            Title = d.Title ?? "",
            Notes = d.Notes ?? "",
            When = when,
            // Version 0 had morning, afternoon and evening; only the evening survives.
            IsEvening = when == WhenKind.Today && (d.IsEvening || string.Equals(d.DayPart, "Evening", StringComparison.OrdinalIgnoreCase)),
            ScheduledDate = scheduled,
            Deadline = ParseDate(d.Deadline),
            Tags = d.Tags ?? "",
            IsDone = d.IsDone,
            CompletedAt = d.CompletedAt,
            IsFavorite = d.IsFavorite,
            Repeat = repeat,
            RepeatedFrom = d.RepeatedFrom,
            Reminder = d.Reminder,
            RemindedAt = d.RemindedAt,
            IsTrashed = d.IsTrashed,
            TrashedAt = d.IsTrashed ? d.TrashedAt : null,
            ProjectId = project,
            HeadingId = d.HeadingId,
            ParentId = d.ParentId,
            Order = d.Order is { } order && double.IsFinite(order) ? order : double.NaN,
        };
        // The single checklist of older files becomes the first one, without a title.
        if (d.Checklist is { Count: > 0 } old)
            item.Checklists.Add(FromData(new ChecklistData { Items = old }));
        if (d.Checklists is not null)
            foreach (var c in d.Checklists)
                if (c is not null)
                    item.Checklists.Add(FromData(c));
        return item;
    }

    private static Checklist FromData(ChecklistData d)
    {
        var checklist = new Checklist { Title = d.Title ?? "" };
        if (d.Items is not null)
            foreach (var c in d.Items)
                if (c is not null)
                    checklist.Items.Add(new ChecklistItem { Text = c.Text ?? "", IsDone = c.IsDone });
        return checklist;
    }

    private static TodoData ToData(TodoItem i) => new()
    {
        Id = i.Id,
        CreatedAt = i.CreatedAt,
        Title = i.Title,
        Notes = i.Notes,
        When = i.When.ToString(),
        IsEvening = i.IsEvening,
        ScheduledDate = FormatDate(i.ScheduledDate),
        Deadline = FormatDate(i.Deadline),
        Tags = i.Tags,
        IsDone = i.IsDone,
        IsFavorite = i.IsFavorite,
        Repeat = i.IsRepeating ? i.Repeat.ToString() : null,
        RepeatedFrom = i.RepeatedFrom,
        Reminder = i.Reminder,
        RemindedAt = i.RemindedAt,
        CompletedAt = i.CompletedAt,
        IsTrashed = i.IsTrashed,
        TrashedAt = i.TrashedAt,
        ProjectId = i.ProjectId,
        HeadingId = i.HeadingId,
        ParentId = i.ParentId,
        Order = i.Order,
        Checklists = i.Checklists.Count == 0 ? null : i.Checklists.Select(c => new ChecklistData
        {
            Title = c.Title,
            Items = c.Items.Select(t => new ChecklistItemData { Text = t.Text, IsDone = t.IsDone }).ToList(),
        }).ToList(),
    };

    internal static DateOnly? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return date;
        // Version 0 stored local midnight as a timestamp: keep the calendar day it was written for.
        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var stamp))
            return DateOnly.FromDateTime(stamp.DateTime);
        return null;
    }

    internal static string? FormatDate(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
