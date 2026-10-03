using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Teta.ViewModels;
using Windows.Graphics;
using Windows.System;

namespace Teta;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        App.ApplyTheme(Root);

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
        ConnectSearch(page.ViewModel);

        PlaceWindow();
        Closed += (_, _) => App.Store.Flush();
    }

    // The box in the title bar drives the page's search, and follows it when the page clears it
    // (changing lists, Ctrl+N). Ctrl+F reaches it from anywhere; Esc empties it.
    private void ConnectSearch(MainViewModel viewModel)
    {
        SearchBox.TextChanged += (_, _) => viewModel.SearchText = SearchBox.Text;
        SearchBox.QuerySubmitted += (_, _) => viewModel.SearchNow();
        SearchBox.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Escape || SearchBox.Text.Length == 0)
                return;
            SearchBox.Text = "";
            e.Handled = true;
        };
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.SearchText) && SearchBox.Text != viewModel.SearchText)
                SearchBox.Text = viewModel.SearchText;
        };

        var find = new KeyboardAccelerator { Key = VirtualKey.F, Modifiers = VirtualKeyModifiers.Control };
        find.Invoked += (_, e) =>
        {
            SearchBox.Focus(FocusState.Keyboard);
            e.Handled = true;
        };
        Root.KeyboardAccelerators.Add(find);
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

    /// <summary>Shows the window in front, restored if it was minimized: someone tried to open the app again.</summary>
    public void BringToFront()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
            presenter.Restore();
        Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);
}
