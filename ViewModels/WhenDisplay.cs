using Teta.Tasks;

namespace Teta.ViewModels;

/// <summary>How a "Quando" choice reads on a button: its name and its icon. Shared by the composer and the details pane.</summary>
public static class WhenDisplay
{
    public static string Label(WhenChoice choice, DateOnly? date) => choice switch
    {
        WhenChoice.Inbox => "Entrada",
        WhenChoice.Today => "Hoje",
        WhenChoice.Evening => "Esta noite",
        WhenChoice.Tomorrow => "Amanhã",
        WhenChoice.Date => date is { } d ? $"{d.Day:00}/{d.Month:00}" : "Escolher dia",
        WhenChoice.Anytime => "A qualquer altura",
        WhenChoice.Someday => "Algum dia",
        _ => "Quando",
    };

    public static string Glyph(WhenChoice choice) => choice switch
    {
        WhenChoice.Inbox => "",
        WhenChoice.Today => "",
        WhenChoice.Evening => "",
        WhenChoice.Tomorrow => "",
        WhenChoice.Date => "",
        WhenChoice.Anytime => "",
        WhenChoice.Someday => "",
        _ => "",
    };
}
