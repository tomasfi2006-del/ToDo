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
        UnhandledException += (_, e) => LogCrash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash(e.ExceptionObject as Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // The store starts reading the data file right away, while the window is being built.
        Store = new TodoStore(Path.Combine(DataFolder, "teta.json"));
        Window = new MainWindow();
        Window.Activate();
    }

    private static string FindDataFolder()
    {
        try
        {
            return Windows.Storage.ApplicationData.Current.LocalFolder.Path;
        }
        catch (Exception)
        {
            // No package identity (an unpackaged run): there is no app data folder to ask for.
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Teta");
        }
    }

    // Leaves a trace of what went wrong; the crash itself carries on as usual.
    private static void LogCrash(Exception? exception)
    {
        if (exception is null)
            return;
        try
        {
            Directory.CreateDirectory(DataFolder);
            File.AppendAllText(Path.Combine(DataFolder, "crash.log"), $"{DateTimeOffset.Now:O}{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
