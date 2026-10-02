using Microsoft.UI.Xaml;
using Teta.Services;

namespace Teta;

public partial class App : Application
{
    private static string? _dataFolder;

    /// <summary>The main application window.</summary>
    public static Window Window { get; private set; } = null!;

    /// <summary>All tasks, read from disk in the background at launch.</summary>
    public static TodoStore Store { get; private set; } = null!;

    /// <summary>Where teta.json and crash.log live.</summary>
    public static string DataFolder => _dataFolder ??= FindDataFolder();

    public App()
    {
        InitializeComponent();
        // WinUI's message often says more than the exception (e.g. the XAML line and position).
        UnhandledException += (_, e) => Log($"{e.Message}{Environment.NewLine}{e.Exception}");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log($"{e.ExceptionObject}");
        DebugSettings.XamlResourceReferenceFailed += (_, e) => Log($"Resource not found: {e.Message}");
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // The store starts reading the data file right away, while the window is being built.
        Store = new TodoStore(Path.Combine(DataFolder, "teta.json"));
        Window = new MainWindow();
        Window.Activate();
    }

    // Always %LOCALAPPDATA%\Teta, packaged or not: it survives updates and reinstalls (a package's
    // own folder goes with the package). Data an earlier packaged build kept in its own folder is
    // copied over the first time, if there is nothing here yet.
    private static string FindDataFolder()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Teta");
        try
        {
            var target = Path.Combine(folder, "teta.json");
            if (!File.Exists(target))
            {
                var old = Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, "teta.json");
                if (File.Exists(old))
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
