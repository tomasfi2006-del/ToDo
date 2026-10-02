using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Teta.Models;
using Teta.Persistence;

namespace Teta.Services;

public sealed class ItemChangedEventArgs(TodoItem item, string property) : EventArgs
{
    public TodoItem Item { get; } = item;

    /// <summary>The stored property that changed.</summary>
    public string Property { get; } = property;
}

/// <summary>
/// Owns every task. The data file is read off the UI thread as soon as the store is created;
/// saves are debounced, snapshotted on the UI thread and written in the background, in order.
/// </summary>
public sealed class TodoStore
{
    // Only these are stored; derived properties don't trigger a save.
    private static readonly HashSet<string> StoredProperties =
    [
        nameof(TodoItem.Title), nameof(TodoItem.Notes), nameof(TodoItem.When), nameof(TodoItem.IsEvening),
        nameof(TodoItem.ScheduledDate), nameof(TodoItem.Deadline), nameof(TodoItem.Tags), nameof(TodoItem.IsDone),
        nameof(TodoItem.CompletedAt), nameof(TodoItem.IsTrashed), nameof(TodoItem.TrashedAt), nameof(TodoItem.ProjectId),
        nameof(TodoItem.ChecklistSummary),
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

    /// <summary><see cref="SaveFailed"/> changed.</summary>
    public event EventHandler? SaveStateChanged;

    public void Add(TodoItem item)
    {
        if (!IsReady)
            throw new InvalidOperationException("Tasks can't be added before the data file is read.");
        item.PropertyChanged += OnItemPropertyChanged;
        _items.Add(item);
        ScheduleSave();
        ItemAdded?.Invoke(this, item);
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
        ScheduleSave();
        ItemsRemoved?.Invoke(this, EventArgs.Empty);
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

        foreach (var item in result.Items)
            item.PropertyChanged += OnItemPropertyChanged;
        _items.AddRange(result.Items);
        LoadStatus = result.Status;
        BackupPath = result.BackupPath;
        IsReady = true;
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not TodoItem item || e.PropertyName is null || !StoredProperties.Contains(e.PropertyName))
            return;
        ScheduleSave();
        ItemChanged?.Invoke(this, new ItemChangedEventArgs(item, e.PropertyName));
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
        var snapshot = _repository.Snapshot(_items);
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
