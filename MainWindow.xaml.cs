using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace Teta;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        // Absolute, so it's found whatever the working directory; the icon is cosmetic,
        // so a missing file (e.g. an unpackaged build without the assets) mustn't stop the app.
        var icon = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(icon))
            AppWindow.SetIcon(icon);

        AppWindow.Resize(new Windows.Graphics.SizeInt32(1120, 780));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = 760;
            presenter.PreferredMinimumHeight = 480;
        }

        Closed += (_, _) => App.Store.Flush();
    }
}
