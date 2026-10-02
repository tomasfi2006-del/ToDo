using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.UI.Dispatching;
using Teta.Models;

namespace Teta.Services;

/// <summary>
/// Owns every task and project. Any number of edits in one UI tick are coalesced
/// into a single <see cref="Changed"/> event; saving is debounced and the file is
/// written off the UI thread.
/// </summary>
public sealed class TodoStore
{
    // Only these trigger a save/refresh; derived and UI-only properties are ignored.
    private static readonly HashSet<string> StoredProperties =
    [
        nameof(TodoItem.IsDone), nameof(TodoItem.CompletedAt),
        nameof(TodoItem.When), nameof(TodoItem.DayPart), nameof(TodoItem.ScheduledDate), nameof(TodoItem.Deadline),
        nameof(TodoItem.ProjectId), nameof(TodoItem.IsTrashed), nameof(TodoItem.ChecklistSummary),
    ];

    // Free text is saved but doesn't change which rows are shown, so typing a title
    // doesn't rebuild the list on every keystroke.
    private static readonly HashSet<string> TextProperties =
    [
        nameof(TodoItem.Title), nameof(TodoItem.Notes), nameof(TodoItem.Tags),
    ];

    private readonly string _path;
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _saveTimer;
    private readonly DispatcherQueueTimer _dayTimer;
    private Task _writes = Task.CompletedTask;
    private bool _loading;
    private bool _flushQueued;
    private bool _unsaved;
    private bool _readOnly;

    public TodoStore()
    {
        _path = Path.Combine(DataFolder(), "teta.json");
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _saveTimer = _dispatcher.CreateTimer();
        _saveTimer.Interval = TimeSpan.FromMilliseconds(500);
        _saveTimer.IsRepeating = false;
        _saveTimer.Tick += (_, _) => Save();
        _dayTimer = _dispatcher.CreateTimer();
        _dayTimer.IsRepeating = false;
        _dayTimer.Tick += (_, _) => OnNewDay();
        Items.CollectionChanged += OnItemsChanged;
        Projects.CollectionChanged += OnProjectsChanged;
    }

    public ObservableCollection<TodoItem> Items { get; } = [];

    public ObservableCollection<Project> Projects { get; } = [];

    /// <summary>Raised at most once per UI tick after stored data changed.</summary>
    public event EventHandler? Changed;

    public void Load()
    {
        _loading = true;
        try
        {
            if (File.Exists(_path))
            {
                try
                {
                    if (JsonSerializer.Deserialize(File.ReadAllText(_path), StoreJsonContext.Default.StoreData) is { } data)
                        Apply(data);
                }
                catch (JsonException)
                {
                    // Keep the unreadable file instead of overwriting it on the next save.
                    // Timestamped, so a second bad load can't replace the first backup.
                    var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    File.Copy(_path, $"{_path}.{stamp}.bak", overwrite: true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // The file exists but can't be read: running on empty data and saving
                    // would destroy it, so don't write anything this session.
                    _readOnly = true;
                }
            }
        }
        finally
        {
            _loading = false;
        }

        PromoteDueItems();
        UpdateProgress();
        ScheduleNewDay();
    }

    /// <summary>True when the data file couldn't be read, so changes are not being saved.</summary>
    public bool IsReadOnly => _readOnly;

    // Rolls Today over at midnight so a window left open overnight doesn't show yesterday.
    private void ScheduleNewDay()
    {
        var wait = DateTime.Today.AddDays(1) - DateTime.Now + TimeSpan.FromSeconds(1);
        _dayTimer.Interval = wait > TimeSpan.Zero ? wait : TimeSpan.FromSeconds(1);
        _dayTimer.Start();
    }

    private void OnNewDay()
    {
        PromoteDueItems();
        Changed?.Invoke(this, EventArgs.Empty);
        ScheduleNewDay();
    }

    /// <summary>Moves scheduled tasks whose day has come into Today.</summary>
    public void PromoteDueItems()
    {
        var today = DateTime.Today;
        foreach (var item in Items)
            if (item.When == WhenKind.Upcoming && item.ScheduledDate is { } d && d.LocalDateTime.Date <= today)
            {
                item.When = WhenKind.Today;
                item.DayPart = DayPart.Morning;
                item.ScheduledDate = null;
            }
    }

    public Project AddProject(string name)
    {
        var project = new Project { Name = name };
        Projects.Add(project);
        return project;
    }

    public void DeleteProject(Project project)
    {
        foreach (var item in Items)
            if (item.ProjectId == project.Id)
                item.ProjectId = null;
        Projects.Remove(project);
    }

    public void EmptyTrash()
    {
        for (var i = Items.Count - 1; i >= 0; i--)
            if (Items[i].IsTrashed)
                Items.RemoveAt(i);
    }

    /// <summary>Writes any pending changes synchronously. Call on exit.</summary>
    public void Flush()
    {
        if (_unsaved)
            Save();
        try
        {
            _writes.Wait();
        }
        catch (AggregateException)
        {
            // The last write failed; there is nothing more to do while exiting.
        }
    }

    private void Save()
    {
        _saveTimer.Stop();
        if (_readOnly)
            return;
        _unsaved = false;
        // Serializing a snapshot is cheap; the disk write happens in the background, in order.
        var json = JsonSerializer.Serialize(Snapshot(), StoreJsonContext.Default.StoreData);
        _writes = _writes.ContinueWith(_ => Write(json), TaskScheduler.Default);
    }

    private void Write(string json)
    {
        try
        {
            var temp = _path + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Disk busy, locked or full: try again shortly with the latest state.
            _dispatcher.TryEnqueue(() =>
            {
                _unsaved = true;
                _saveTimer.Start();
            });
        }
    }

    private StoreData Snapshot() => new()
    {
        Version = StoreData.CurrentVersion,
        Projects = Projects.Select(p => new ProjectData { Id = p.Id, Name = p.Name }).ToList(),
        Items = Items.Select(i => new TodoData
        {
            Id = i.Id,
            Title = i.Title,
            Notes = i.Notes,
            IsDone = i.IsDone,
            CompletedAt = i.CompletedAt,
            When = i.When,
            DayPart = i.DayPart,
            ScheduledDate = i.ScheduledDate,
            Deadline = i.Deadline,
            ProjectId = i.ProjectId,
            IsTrashed = i.IsTrashed,
            Tags = i.Tags,
            Checklist = i.Checklist.Select(c => new ChecklistData { Text = c.Text, IsDone = c.IsDone }).ToList(),
        }).ToList(),
    };

    private void Apply(StoreData data)
    {
        foreach (var p in data.Projects)
            Projects.Add(new Project { Id = p.Id, Name = p.Name });

        foreach (var d in data.Items)
        {
            var item = new TodoItem
            {
                Id = d.Id,
                Title = d.Title,
                Notes = d.Notes,
                IsDone = d.IsDone,
                CompletedAt = d.CompletedAt, // after IsDone, which stamps "now"
                When = d.When,
                DayPart = d.DayPart,
                ScheduledDate = d.ScheduledDate,
                Deadline = d.Deadline,
                ProjectId = d.ProjectId,
                IsTrashed = d.IsTrashed,
                Tags = d.Tags,
            };
            foreach (var c in d.Checklist)
                item.Checklist.Add(new ChecklistItem { Text = c.Text, IsDone = c.IsDone });
            Items.Add(item);
        }
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
            foreach (TodoItem item in e.NewItems)
            {
                item.ProjectName = ProjectName(item.ProjectId);
                item.PropertyChanged += OnItemPropertyChanged;
            }
        if (e.OldItems is not null)
            foreach (TodoItem item in e.OldItems)
                item.PropertyChanged -= OnItemPropertyChanged;
        MarkChanged();
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not null && TextProperties.Contains(e.PropertyName))
        {
            MarkUnsaved();
            return;
        }
        if (e.PropertyName is null || !StoredProperties.Contains(e.PropertyName))
            return;
        if (e.PropertyName == nameof(TodoItem.ProjectId) && sender is TodoItem item)
            item.ProjectName = ProjectName(item.ProjectId);
        MarkChanged();
    }

    private void OnProjectsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
            foreach (Project p in e.NewItems)
                p.PropertyChanged += OnProjectPropertyChanged;
        if (e.OldItems is not null)
            foreach (Project p in e.OldItems)
                p.PropertyChanged -= OnProjectPropertyChanged;
        MarkChanged();
    }

    private void OnProjectPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Project.Name) || sender is not Project project)
            return;
        foreach (var item in Items)
            if (item.ProjectId == project.Id)
                item.ProjectName = project.Name;
        MarkChanged();
    }

    private void MarkUnsaved()
    {
        if (_loading)
            return;
        _unsaved = true;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void MarkChanged()
    {
        if (_loading)
            return;
        MarkUnsaved();
        if (_flushQueued)
            return;
        _flushQueued = true;
        _dispatcher.TryEnqueue(() =>
        {
            _flushQueued = false;
            UpdateProgress();
            Changed?.Invoke(this, EventArgs.Empty);
        });
    }

    private void UpdateProgress()
    {
        if (Projects.Count == 0)
            return;
        var totals = new Dictionary<Guid, (int Done, int All)>();
        foreach (var item in Items)
            if (item.ProjectId is { } id && !item.IsTrashed)
            {
                totals.TryGetValue(id, out var t);
                totals[id] = (t.Done + (item.IsDone ? 1 : 0), t.All + 1);
            }
        foreach (var project in Projects)
            project.Progress = totals.TryGetValue(project.Id, out var t) ? t.Done * 100 / t.All : -1;
    }

    private string ProjectName(Guid? id)
    {
        if (id is null)
            return "";
        foreach (var p in Projects)
            if (p.Id == id)
                return p.Name;
        return "";
    }

    private static string DataFolder()
    {
        try
        {
            return Windows.Storage.ApplicationData.Current.LocalFolder.Path;
        }
        catch (InvalidOperationException)
        {
            // Running without package identity.
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Teta");
            Directory.CreateDirectory(folder);
            return folder;
        }
    }
}

internal sealed class StoreData
{
    public const int CurrentVersion = 1;

    /// <summary>Schema version, so later format changes can migrate older files.</summary>
    public int Version { get; set; } = CurrentVersion;
    public List<ProjectData> Projects { get; set; } = [];
    public List<TodoData> Items { get; set; } = [];
}

internal sealed class ProjectData
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
}

internal sealed class TodoData
{
    public Guid Id { get; set; }
    public string Title { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool IsDone { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public WhenKind When { get; set; }
    public DayPart DayPart { get; set; }
    public DateTimeOffset? ScheduledDate { get; set; }
    public DateTimeOffset? Deadline { get; set; }
    public Guid? ProjectId { get; set; }
    public bool IsTrashed { get; set; }
    public string Tags { get; set; } = "";
    public List<ChecklistData> Checklist { get; set; } = [];
}

internal sealed class ChecklistData
{
    public string Text { get; set; } = "";
    public bool IsDone { get; set; }
}

[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(StoreData))]
internal sealed partial class StoreJsonContext : JsonSerializerContext;
