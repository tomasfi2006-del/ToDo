using System.Collections.ObjectModel;
using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Teta.Models;
using Teta.Persistence;
using Teta.Tasks;

namespace Teta.Services;

public sealed class ItemChangedEventArgs(TodoItem item, string property) : EventArgs
{
    public TodoItem Item { get; } = item;

    /// <summary>The stored property that changed.</summary>
    public string Property { get; } = property;
}

/// <summary>
/// Owns every task and list. The data file is read off the UI thread as soon as the store is
/// created; saves are debounced, snapshotted on the UI thread and written in the background, in order.
/// </summary>
public sealed class TodoStore
{
    // Only these are stored; derived properties don't trigger a save.
    private static readonly HashSet<string> StoredProperties =
    [
        nameof(TodoItem.Title), nameof(TodoItem.Notes), nameof(TodoItem.When), nameof(TodoItem.IsEvening),
        nameof(TodoItem.ScheduledDate), nameof(TodoItem.Deadline), nameof(TodoItem.Tags), nameof(TodoItem.IsDone),
        nameof(TodoItem.IsFavorite), nameof(TodoItem.Repeat), nameof(TodoItem.Reminder), nameof(TodoItem.RemindedAt),
        nameof(TodoItem.CompletedAt), nameof(TodoItem.IsTrashed), nameof(TodoItem.TrashedAt), nameof(TodoItem.ProjectId),
        nameof(TodoItem.ParentId), nameof(TodoItem.Order), nameof(TodoItem.ChecklistSummary), nameof(TodoItem.HeadingId),
    ];

    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    private readonly TodoRepository _repository;
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _saveTimer;
    private readonly List<TodoItem> _items = [];
    private Task _writes = Task.CompletedTask;
    private bool _unsaved;
    private bool _readOnly;

    public TodoStore(string path)
    {
        _repository = new TodoRepository(path);
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _saveTimer = _dispatcher.CreateTimer();
        _saveTimer.IsRepeating = false;
        _saveTimer.Tick += (_, _) => Save();
        Ready = LoadAsync();
    }

    public IReadOnlyList<TodoItem> Items => _items;

    /// <summary>The user's own lists, in the order they were made. Change them through the methods below.</summary>
    public ObservableCollection<Project> Projects { get; } = [];

    /// <summary>The groups of lists in the side menu, in the order they were made. Change them through the methods below.</summary>
    public ObservableCollection<Area> Areas { get; } = [];

    /// <summary>The headings that divide lists. Change them through the methods below.</summary>
    public ObservableCollection<Heading> Headings { get; } = [];

    /// <summary>A heading was renamed.</summary>
    public event EventHandler? HeadingsChanged;

    /// <summary>The tags with a colour picked. Change them through the methods below.</summary>
    public List<TagInfo> TagInfos { get; } = [];

    /// <summary>A tag was renamed, recoloured or deleted.</summary>
    public event EventHandler? TagsChanged;

    /// <summary>Completes once the data file has been read, or found missing or damaged. Never faults.</summary>
    public Task Ready { get; }

    public bool IsReady { get; private set; }

    public LoadStatus LoadStatus { get; private set; }

    /// <summary>Where a damaged data file was copied, when <see cref="LoadStatus"/> is Recovered.</summary>
    public string? BackupPath { get; private set; }

    /// <summary>The last save failed; another attempt is scheduled.</summary>
    public bool SaveFailed { get; private set; }

    public event EventHandler<TodoItem>? ItemAdded;

    /// <summary>A stored property of a task changed.</summary>
    public event EventHandler<ItemChangedEventArgs>? ItemChanged;

    /// <summary>Tasks were deleted for good.</summary>
    public event EventHandler? ItemsRemoved;

    /// <summary>A repeating task was completed, and this is the next one, just added.</summary>
    public event EventHandler<TodoItem>? Repeated;

    /// <summary><see cref="SaveFailed"/> changed.</summary>
    public event EventHandler? SaveStateChanged;

    public void Add(TodoItem item)
    {
        if (!IsReady)
            throw new InvalidOperationException("Tasks can't be added before the data file is read.");
        Label(item);
        // New tasks go to the end of their list.
        if (item.Order == 0)
            item.Order = TaskOrder.Last(_items);
        item.PropertyChanged += OnItemPropertyChanged;
        _items.Add(item);
        ScheduleSave();
        ItemAdded?.Invoke(this, item);
    }

    /// <summary>The list with this id, if there is one.</summary>
    public Project? FindProject(Guid? id) => id is { } key ? Projects.FirstOrDefault(p => p.Id == key) : null;

    /// <summary>Makes a list. Check the name with <see cref="ListNames.Check"/> first.</summary>
    public Project AddProject(string name)
    {
        if (!IsReady)
            throw new InvalidOperationException("Lists can't be added before the data file is read.");
        var project = new Project { Name = ListNames.Clean(name), CreatedAt = DateTimeOffset.Now };
        project.PropertyChanged += OnProjectPropertyChanged;
        Projects.Add(project);
        ScheduleSave();
        return project;
    }

    /// <summary>Renames a list. Check the name with <see cref="ListNames.Check"/> first.</summary>
    public void RenameProject(Project project, string name) => project.Name = ListNames.Clean(name);

    /// <summary>Makes an area. Check the name with <see cref="ListNames.Check(string, IEnumerable{string})"/> first.</summary>
    public Area AddArea(string name)
    {
        if (!IsReady)
            throw new InvalidOperationException("Areas can't be added before the data file is read.");
        var area = new Area { Name = ListNames.Clean(name) };
        area.PropertyChanged += OnAreaPropertyChanged;
        Areas.Add(area);
        ScheduleSave();
        return area;
    }

    public void RenameArea(Area area, string name) => area.Name = ListNames.Clean(name);

    /// <summary>Deletes an area; its lists stay, without one.</summary>
    public void DeleteArea(Area area)
    {
        area.PropertyChanged -= OnAreaPropertyChanged;
        AreaOps.Delete(area, Areas, Projects);
        ScheduleSave();
    }

    /// <summary>Makes a heading in a list. Check the title with <see cref="ListNames.Check(string, IEnumerable{string})"/> first.</summary>
    public Heading AddHeading(Project project, string title)
    {
        if (!IsReady)
            throw new InvalidOperationException("Headings can't be added before the data file is read.");
        var heading = new Heading { ProjectId = project.Id, Title = ListNames.Clean(title) };
        heading.PropertyChanged += OnHeadingPropertyChanged;
        Headings.Add(heading);
        ScheduleSave();
        return heading;
    }

    public void RenameHeading(Heading heading, string title) => heading.Title = ListNames.Clean(title);

    /// <summary>Deletes a heading; its tasks stay in the list, under none.</summary>
    public void DeleteHeading(Heading heading)
    {
        heading.PropertyChanged -= OnHeadingPropertyChanged;
        HeadingOps.Delete(heading, Headings, _items);
        ScheduleSave();
    }

    /// <summary>Deletes a list; its tasks go to the trash. Returns how many did.</summary>
    public int DeleteProject(Project project)
    {
        project.PropertyChanged -= OnProjectPropertyChanged;
        foreach (var heading in Headings.Where(h => h.ProjectId == project.Id))
            heading.PropertyChanged -= OnHeadingPropertyChanged;
        var trashed = ProjectOps.Delete(project, Projects, _items, DateTimeOffset.Now, Headings);
        ScheduleSave();
        return trashed;
    }

    /// <summary>Deletes tasks for good.</summary>
    public void Remove(IReadOnlyCollection<TodoItem> items)
    {
        if (items.Count == 0)
            return;
        var gone = items.ToHashSet();
        foreach (var item in gone)
            item.PropertyChanged -= OnItemPropertyChanged;
        _items.RemoveAll(gone.Contains);
        // A subtask whose parent is gone for good becomes a task of its own.
        var ids = gone.Select(i => i.Id).ToHashSet();
        foreach (var orphan in _items.Where(i => i.ParentId is { } p && ids.Contains(p)).ToList())
            orphan.ParentId = null;
        ScheduleSave();
        ItemsRemoved?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The colour of a tag, one of <see cref="TagColors.Count"/>.</summary>
    public int ColorOf(string tag) => TagOps.ColorOf(TagInfos, tag);

    public void SetTagColor(string tag, int color)
    {
        TagOps.SetColor(TagInfos, tag, color);
        ScheduleSave();
        TagsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Renames a tag on every task (merging it into one that already has the name).</summary>
    public void RenameTag(string tag, string name)
    {
        TagOps.Rename(_items, TagInfos, tag, name);
        ScheduleSave();
        TagsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Takes a tag off every task.</summary>
    public void DeleteTag(string tag)
    {
        TagOps.Delete(_items, TagInfos, tag);
        ScheduleSave();
        TagsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Writes pending changes and waits for the disk. Call on exit.</summary>
    public void Flush()
    {
        if (_unsaved)
            Save();
        try
        {
            _writes.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // Writes report their own failures; closing must not crash.
        }
    }

    private async Task LoadAsync()
    {
        LoadResult result;
        try
        {
            result = await Task.Run(_repository.Load);
        }
        catch (Exception)
        {
            // Load reports problems instead of throwing; if it ever throws, keep the file untouched.
            _readOnly = true;
            result = new LoadResult(LoadStatus.Unreadable, []);
        }

        TagInfos.AddRange(result.Tags);
        foreach (var area in result.Areas)
        {
            area.PropertyChanged += OnAreaPropertyChanged;
            Areas.Add(area);
        }
        foreach (var heading in result.Headings)
        {
            heading.PropertyChanged += OnHeadingPropertyChanged;
            Headings.Add(heading);
        }
        foreach (var project in result.Projects)
        {
            project.PropertyChanged += OnProjectPropertyChanged;
            Projects.Add(project);
        }
        foreach (var item in result.Items)
        {
            Label(item);
            item.PropertyChanged += OnItemPropertyChanged;
        }
        _items.AddRange(result.Items);
        LoadStatus = result.Status;
        BackupPath = result.BackupPath;
        IsReady = true;

        // The trash empties itself after 30 days; the Logbook is kept.
        var expired = TaskCleanup.Expired(_items, DateTimeOffset.Now);
        if (expired.Count > 0)
            Remove(expired);
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not TodoItem item || e.PropertyName is null || !StoredProperties.Contains(e.PropertyName))
            return;
        if (e.PropertyName == nameof(TodoItem.ProjectId))
        {
            Label(item);
            Subtasks.FollowList(_items, item);
            HeadingOps.Tidy(item, Headings);
        }
        // A task whose subtasks and checklist items are all done is done itself.
        if (e.PropertyName == nameof(TodoItem.IsDone) && item.IsDone)
            Subtasks.CompleteIfFinished(_items, Subtasks.ParentOf(_items, item), DateTimeOffset.Now);
        else if (e.PropertyName == nameof(TodoItem.ChecklistSummary))
            Subtasks.CompleteIfFinished(_items, item, DateTimeOffset.Now);
        // Once whatever completed or reopened it is finished (it may be going through the list).
        if (e.PropertyName == nameof(TodoItem.IsDone))
            _dispatcher.TryEnqueue(() => FollowRepeat(item));
        ScheduleSave();
        ItemChanged?.Invoke(this, new ItemChangedEventArgs(item, e.PropertyName));
    }

    // A repeating task makes the next one when completed, handing it the rule, and takes it back
    // when reopened if nothing in it has been done yet (see TaskRepeat).
    private void FollowRepeat(TodoItem item)
    {
        if (!_items.Contains(item) || item.IsTrashed)
            return;
        if (item.IsDone)
        {
            var made = TaskRepeat.Next(_items, item, PtDates.Today(), DateTimeOffset.Now);
            if (made.Count == 0)
                return;
            item.Repeat = RepeatKind.None;
            foreach (var next in made)
                Add(next);
            Repeated?.Invoke(this, made[0]);
        }
        else
        {
            var back = TaskRepeat.TakeBack(_items, item);
            if (back.Count == 0)
                return;
            item.Repeat = back[0].Repeat;
            Remove(back);
        }
    }

    // A renamed list renames the label on each of its tasks.
    private void OnProjectPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not Project project)
            return;
        if (e.PropertyName is not (nameof(Project.Name) or nameof(Project.Color) or nameof(Project.Icon) or nameof(Project.AreaId) or nameof(Project.TintTasks)))
            return;
        if (e.PropertyName is nameof(Project.Name) or nameof(Project.Color) or nameof(Project.TintTasks))
            foreach (var item in _items)
                if (item.ProjectId == project.Id)
                    Label(item);
        ScheduleSave();
    }

    private void OnAreaPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Area.Name))
            ScheduleSave();
    }

    private void OnHeadingPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Heading.Title))
            return;
        ScheduleSave();
        HeadingsChanged?.Invoke(this, EventArgs.Empty);
    }

    // What a row shows of its list: the name and the colour.
    private void Label(TodoItem item)
    {
        var project = FindProject(item.ProjectId);
        item.ProjectName = project?.Name ?? "";
        item.ProjectColor = project is { TintTasks: true } ? project.Color : Project.NoColor;
    }

    private void ScheduleSave()
    {
        _unsaved = true;
        _saveTimer.Interval = SaveDelay;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void Save()
    {
        _saveTimer.Stop();
        if (!_unsaved || !IsReady || _readOnly)
            return;
        _unsaved = false;

        // Copying is cheap and must happen here, where the items change; the disk work isn't.
        var snapshot = _repository.Snapshot(_items, Projects, TagInfos, Areas, Headings);
        _writes = _writes.ContinueWith(_ =>
        {
            SaveResult result;
            try
            {
                result = _repository.Save(snapshot);
            }
            catch (Exception)
            {
                result = SaveResult.Failed;
            }
            _dispatcher.TryEnqueue(() => OnSaved(result));
        }, TaskScheduler.Default);
    }

    private void OnSaved(SaveResult result)
    {
        var failed = result == SaveResult.Failed;
        if (failed && !_unsaved)
        {
            // Try again later with whatever is current by then.
            _unsaved = true;
            _saveTimer.Interval = RetryDelay;
            _saveTimer.Start();
        }
        if (failed != SaveFailed)
        {
            SaveFailed = failed;
            SaveStateChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
