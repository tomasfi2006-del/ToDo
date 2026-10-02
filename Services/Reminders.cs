using Microsoft.UI.Dispatching;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using Teta.Models;
using Teta.Tasks;

namespace Teta.Services;

/// <summary>
/// Gives the tasks' reminders while the app is open (see <see cref="TaskReminders"/>): a Windows
/// notification, and <see cref="Due"/> for the page to say it too. Clicking the notification
/// raises <see cref="Opened"/>, also when it started the app.
/// </summary>
public sealed class Reminders
{
    private const string TaskArgument = "task";

    private readonly TodoStore _store;
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _timer;
    private bool _notifications;

    public Reminders(TodoStore store)
    {
        _store = store;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _timer = _dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(15);
        _timer.Tick += (_, _) => Check();
    }

    /// <summary>A task's reminder came due.</summary>
    public event EventHandler<TodoItem>? Due;

    /// <summary>A notification was clicked: the task to show.</summary>
    public event EventHandler<TodoItem>? Opened;

    /// <summary>Signs up for notifications and starts watching once the tasks are read.</summary>
    public async Task StartAsync()
    {
        try
        {
            AppNotificationManager.Default.NotificationInvoked += (_, args) =>
                _dispatcher.TryEnqueue(() => Open(TaskIn(args.Arguments)));
            AppNotificationManager.Default.Register();
            _notifications = true;
        }
        catch (Exception)
        {
            // No Windows notifications here: the message in the app still shows.
        }
        var launchedFor = TaskIn(LaunchArguments());

        await _store.Ready;
        Open(launchedFor);
        Check();
        _timer.Start();
    }

    private void Check()
    {
        if (!_store.IsReady)
            return;
        var now = DateTimeOffset.Now;
        foreach (var item in TaskReminders.Due(_store.Items, now))
        {
            item.RemindedAt = now;
            if (!TaskReminders.IsRecent(item, now))
                continue;
            Notify(item);
            Due?.Invoke(this, item);
        }
    }

    private void Notify(TodoItem item)
    {
        if (!_notifications)
            return;
        try
        {
            var builder = new AppNotificationBuilder()
                .AddArgument(TaskArgument, item.Id.ToString())
                .AddText(item.DisplayTitle);
            if (item.HasNotes)
                builder.AddText(item.Notes.Split('\n', 2)[0].Trim());
            AppNotificationManager.Default.Show(builder.BuildNotification());
        }
        catch (Exception)
        {
            // A notification that can't be shown isn't worth a crash; the app says it anyway.
        }
    }

    private void Open(Guid? id)
    {
        if (id is { } key && _store.IsReady && _store.Items.FirstOrDefault(i => i.Id == key) is { } item)
            Opened?.Invoke(this, item);
    }

    // The arguments of the notification that started the app, if one did.
    private static IDictionary<string, string>? LaunchArguments()
    {
        try
        {
            var activation = Microsoft.Windows.AppLifecycle.AppInstance.GetCurrent().GetActivatedEventArgs();
            return activation.Kind == Microsoft.Windows.AppLifecycle.ExtendedActivationKind.AppNotification &&
                activation.Data is AppNotificationActivatedEventArgs notification
                ? notification.Arguments
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Guid? TaskIn(IDictionary<string, string>? arguments) =>
        arguments is not null && arguments.TryGetValue(TaskArgument, out var text) && Guid.TryParse(text, out var id) ? id : null;
}
