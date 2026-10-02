using System.Globalization;
using System.Text.Json;
using Teta.Models;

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

public sealed record LoadResult(LoadStatus Status, IReadOnlyList<TodoItem> Items, string? BackupPath = null);

public enum SaveResult { Saved, Skipped, Failed }

/// <summary>
/// Reads and writes the data file. Loading never throws and never loses data: a damaged file
/// is copied aside before anything replaces it, and one that can't be read is never written
/// over. Saving writes a temporary file and swaps it in, so a crash can't leave half a file.
/// </summary>
public sealed class TodoRepository
{
    public const int SchemaVersion = 1;

    // Lists aren't shown yet, but the ones in the file are written back untouched.
    private List<ProjectData> _projects = [];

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

        _projects = data.Projects?.Where(p => p is not null).ToList() ?? [];
        var items = FromData(data.Items ?? []);
        if (data.SchemaVersion > SchemaVersion)
        {
            IsReadOnly = true;
            return new(LoadStatus.NewerVersion, items);
        }
        return new(LoadStatus.Loaded, items);
    }

    /// <summary>Copies what to save. Call it on the thread that changes the items.</summary>
    public StoreData Snapshot(IEnumerable<TodoItem> items) => new()
    {
        SchemaVersion = SchemaVersion,
        Projects = _projects,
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

    private static List<TodoItem> FromData(List<TodoData> data)
    {
        var ids = new HashSet<Guid>();
        var items = new List<TodoItem>(data.Count);
        foreach (var d in data)
            if (d is not null)
                items.Add(FromData(d, ids));
        return items;
    }

    private static TodoItem FromData(TodoData d, HashSet<Guid> ids)
    {
        var id = d.Id;
        while (id == Guid.Empty || !ids.Add(id))
            id = Guid.NewGuid();

        var when = Enum.TryParse<WhenKind>(d.When, ignoreCase: true, out var w) && Enum.IsDefined(w) ? w : WhenKind.Inbox;
        var scheduled = ParseDate(d.ScheduledDate);
        if (when == WhenKind.Upcoming && scheduled is null)
            when = WhenKind.Anytime;
        if (when != WhenKind.Upcoming)
            scheduled = null;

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
            IsTrashed = d.IsTrashed,
            TrashedAt = d.IsTrashed ? d.TrashedAt : null,
            ProjectId = d.ProjectId,
        };
        if (d.Checklist is not null)
            foreach (var c in d.Checklist)
                if (c is not null)
                    item.Checklist.Add(new ChecklistItem { Text = c.Text ?? "", IsDone = c.IsDone });
        return item;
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
        CompletedAt = i.CompletedAt,
        IsTrashed = i.IsTrashed,
        TrashedAt = i.TrashedAt,
        ProjectId = i.ProjectId,
        Checklist = i.Checklist.Count == 0 ? null : i.Checklist.Select(c => new ChecklistData { Text = c.Text, IsDone = c.IsDone }).ToList(),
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
