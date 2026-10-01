using Microsoft.UI.Xaml;
using Teta.Services;

namespace Teta;

public partial class App : Application
{
    /// <summary>The main application window.</summary>
    public static Window Window { get; private set; } = null!;

    /// <summary>All tasks and projects, loaded from disk at launch.</summary>
    public static TodoStore Store { get; private set; } = null!;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Store = new TodoStore();
        Store.Load();
        Window = new MainWindow();
        Window.Activate();
    }
}
