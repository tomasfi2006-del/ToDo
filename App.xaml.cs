using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Teta.Models;
using Teta.Persistence;
using Teta.Services;

namespace Teta;

public partial class App : Application
{
    private static string? _dataFolder;

    // Open while this copy runs; a second copy finds it and signals it (see ClaimInstance).
    private static EventWaitHandle? _instance;

    /// <summary>The main application window.</summary>
    public static Window Window { get; private set; } = null!;

    /// <summary>All tasks, read from disk in the background at launch.</summary>
    public static TodoStore Store { get; private set; } = null!;

    /// <summary>How the app looks (settings.json): density, theme and accent, all applied at once.</summary>
    public static AppSettings Settings { get; private set; } = new();

    /// <summary>Where settings.json lives.</summary>
    public static string SettingsPath => Path.Combine(DataFolder, "settings.json");

    /// <summary>Gives the tasks' reminders while the app is open.</summary>
    public static Reminders Reminders { get; private set; } = null!;

    /// <summary>Where teta.json and crash.log live.</summary>
    public static string DataFolder => _dataFolder ??= FindDataFolder();

    public App()
    {
        InitializeComponent();
        ApplySettings();
        // WinUI's message often says more than the exception (e.g. the XAML line and position).
        UnhandledException += (_, e) => Log($"{e.Message}{Environment.NewLine}{e.Exception}");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log($"{e.ExceptionObject}");
        DebugSettings.XamlResourceReferenceFailed += (_, e) => Log($"Resource not found: {e.Message}");
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // One copy at a time: two would each write teta.json over the other's changes.
        if (!ClaimInstance())
        {
            // Nothing was opened or read yet, so there is nothing to save or close.
            Process.GetCurrentProcess().Kill();
            return;
        }

        // The store starts reading the data file right away, while the window is being built.
        Store = new TodoStore(Path.Combine(DataFolder, "teta.json"));
        Reminders = new Reminders(Store);
        Window = new MainWindow();
        Window.Activate();
        _ = Reminders.StartAsync();
    }

    // The accent is set before the first window; theme and accent can also be changed while the app runs
    // (see ApplyAppearance), so "Aparência" takes effect at once.
    private void ApplySettings()
    {
        Settings = AppSettings.Load(SettingsPath);
        Ui.Compact = Settings.Compact;
        Ui.ThemeOverride = ThemeOf(Settings);
        try
        {
            SetAccent(Settings.Accent);
        }
        catch (Exception)
        {
            // A look that can't be applied is not worth stopping for: the app starts as Windows has it.
        }
    }

    private static ElementTheme ThemeOf(AppSettings settings) => settings.Theme switch
    {
        ThemeChoice.Dark => ElementTheme.Dark,
        ThemeChoice.Light => ElementTheme.Light,
        _ => ElementTheme.Default,
    };

    /// <summary>Gives the window's content the chosen theme (the system's own for "Do Windows"). The window calls it as it opens.</summary>
    public static void ApplyTheme(FrameworkElement root)
    {
        Ui.ThemeOverride = ThemeOf(Settings);
        root.RequestedTheme = Ui.ThemeOverride;
    }

    /// <summary>Puts the theme and accent colour in <see cref="Settings"/> on screen now, without a restart.</summary>
    public static void ApplyAppearance()
    {
        try
        {
            SetAccent(Settings.Accent);
            if (Window?.Content is not FrameworkElement root)
                return;
            ApplyTheme(root);
            // Brushes already made keep the old accent until the theme is worked out again: flip it and back.
            var theme = root.RequestedTheme;
            root.RequestedTheme = root.ActualTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
            root.RequestedTheme = theme;
        }
        catch (Exception)
        {
            // The choice is kept; the next start applies it.
        }
    }

    private static readonly string[] AccentKeys =
    [
        "SystemAccentColor", "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3",
        "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3",
    ];

    // The accent and its lighter and darker shades, which the controls take their states from.
    // No colour (-1) takes our own off, so Windows' accent shows again.
    private static void SetAccent(int index)
    {
        var resources = Current.Resources;
        if (index < 0 || index >= TagColors.Count)
        {
            foreach (var key in AccentKeys)
                resources.Remove(key);
            return;
        }

        static Windows.UI.Color Mix(Rgb from, byte to, double amount) => Windows.UI.Color.FromArgb(
            255,
            (byte)(from.R + (to - from.R) * amount),
            (byte)(from.G + (to - from.G) * amount),
            (byte)(from.B + (to - from.B) * amount));

        var accent = TagColors.Palette[index];
        resources["SystemAccentColor"] = Windows.UI.Color.FromArgb(255, accent.R, accent.G, accent.B);
        resources["SystemAccentColorLight1"] = Mix(accent, 255, 0.2);
        resources["SystemAccentColorLight2"] = Mix(accent, 255, 0.4);
        resources["SystemAccentColorLight3"] = Mix(accent, 255, 0.6);
        resources["SystemAccentColorDark1"] = Mix(accent, 0, 0.2);
        resources["SystemAccentColorDark2"] = Mix(accent, 0, 0.4);
        resources["SystemAccentColorDark3"] = Mix(accent, 0, 0.6);
    }

    // The first copy creates an event named after the data folder and waits on it. A later copy
    // finds the event, sets it (the first copy then comes to the front) and returns false.
    private static bool ClaimInstance()
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(DataFolder.ToUpperInvariant())))[..16];
        bool first;
        try
        {
            _instance = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\Teta-{key}", out first);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {
            // Can't tell whether another copy runs: better to open than to refuse.
            return true;
        }

        if (!first)
        {
            // Lets the first copy take the foreground, which Windows only allows the one in front.
            AllowSetForegroundWindow(AsfwAny);
            _instance.Set();
            return false;
        }

        var dispatcher = DispatcherQueue.GetForCurrentThread();
        ThreadPool.RegisterWaitForSingleObject(
            _instance,
            (_, _) => dispatcher.TryEnqueue(() => (Window as MainWindow)?.BringToFront()),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);
        return true;
    }

    private const int AsfwAny = -1;

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    // Always %LOCALAPPDATA%\Teta, packaged or not: it survives updates and reinstalls (a package's
    // own folder goes with the package; the manifest turns off the package's private copy of
    // AppData). Data an earlier packaged build kept in its own folder, or in that private copy,
    // is copied over the first time, if there is nothing here yet.
    private static string FindDataFolder()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Teta");
        try
        {
            var target = Path.Combine(folder, "teta.json");
            if (!File.Exists(target))
            {
                var data = Windows.Storage.ApplicationData.Current;
                var old = new[]
                    {
                        Path.Combine(data.LocalFolder.Path, "teta.json"),
                        Path.Combine(data.LocalCacheFolder.Path, "Local", "Teta", "teta.json"),
                    }
                    .Where(File.Exists)
                    .OrderByDescending(path => File.GetLastWriteTimeUtc(path))
                    .FirstOrDefault();
                if (old is not null)
                {
                    Directory.CreateDirectory(folder);
                    File.Copy(old, target);
                }
            }
        }
        catch (Exception)
        {
            // No package identity (an unpackaged run), or the copy failed: nothing to bring over.
        }
        return folder;
    }

    // Leaves a trace of what went wrong in crash.log; the crash itself carries on as usual.
    private static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            File.AppendAllText(Path.Combine(DataFolder, "crash.log"), $"{DateTimeOffset.Now:O}{Environment.NewLine}{message}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
