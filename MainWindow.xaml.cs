using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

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

        // Added directly rather than through a Frame, which would animate it in on startup.
        // Built in code rather than in the XAML so any error in the page keeps its details.
        var page = new MainPage();
        Grid.SetRow(page, 1);
        Root.Children.Add(page);

        PlaceWindow();
        Closed += (_, _) => App.Store.Flush();
    }

    // AppWindow works in physical pixels: scale the sizes so they mean the same at 150% as at
    // 100%, keep them on the screen, and centre the window.
    private void PlaceWindow()
    {
        var dpi = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
        var scale = dpi > 0 ? dpi / 96.0 : 1.0;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;

        int Fit(double size, int available) => Math.Min((int)(size * scale), available);
        var width = Fit(1120, area.Width * 95 / 100);
        var height = Fit(780, area.Height * 95 / 100);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = Fit(760, area.Width);
            presenter.PreferredMinimumHeight = Fit(480, area.Height);
        }
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
