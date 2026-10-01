using CommunityToolkit.Mvvm.ComponentModel;
using Windows.UI;

namespace Teta.ViewModels;

public enum ViewKind { Inbox, Today, Upcoming, Anytime, Someday, Logbook, Trash }

/// <summary>
/// State behind the main page. Only navigation between the lists is left: the task
/// features are being rebuilt from scratch, starting with creating tasks.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    public static readonly Color Blue = Rgb(0x2C72DC);
    public static readonly Color Yellow = Rgb(0xE09B13);
    public static readonly Color Red = Rgb(0xE0433E);
    public static readonly Color Teal = Rgb(0x1DB3A4);
    public static readonly Color Brown = Rgb(0xA97545);
    public static readonly Color Green = Rgb(0x3FA557);
    public static readonly Color Gray = Rgb(0x8A909A);

    public MainViewModel()
    {
        Title = Glyph = Subtitle = "";
        IsEmpty = true;
        Navigate(ViewKind.Today);
    }

    [ObservableProperty]
    public partial ViewKind View { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial string Glyph { get; set; }

    [ObservableProperty]
    public partial Color Color { get; set; }

    [ObservableProperty]
    public partial string Subtitle { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial int InboxCount { get; set; }

    [ObservableProperty]
    public partial int TodayCount { get; set; }

    public void Navigate(ViewKind view)
    {
        View = view;
        (Title, Glyph, Color, Subtitle) = view switch
        {
            ViewKind.Inbox => ("Entrada", "", Blue, ""),
            ViewKind.Today => ("Hoje", "", Yellow, ""),
            ViewKind.Upcoming => ("Próximos", "", Red, ""),
            ViewKind.Anytime => ("A qualquer altura", "", Teal, ""),
            ViewKind.Someday => ("Algum dia", "", Brown, ""),
            ViewKind.Logbook => ("Registo", "", Green, ""),
            _ => ("Lixo", "", Gray, ""),
        };
    }

    private static Color Rgb(uint rgb) =>
        Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
