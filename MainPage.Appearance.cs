using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Teta.Models;
using Teta.Persistence;

namespace Teta;

// "Aparência": row density, theme and accent colour, all shown at once.
public sealed partial class MainPage
{
    private async Task ShowAppearanceAsync()
    {
        var settings = App.Settings;

        var density = new RadioButtons { Header = "Densidade", Items = { "Larga", "Compacta" }, SelectedIndex = settings.Compact ? 1 : 0 };
        AutomationProperties.SetName(density, "Densidade");

        var theme = new RadioButtons { Header = "Tema", Items = { "Do Windows", "Claro", "Escuro" }, SelectedIndex = (int)settings.Theme };
        AutomationProperties.SetName(theme, "Tema");

        var accent = new ComboBox { Header = "Cor de destaque", MinWidth = 220 };
        accent.Items.Add("Do Windows");
        foreach (var name in Ui.TagColorNames)
            accent.Items.Add(name);
        AutomationProperties.SetName(accent, "Cor de destaque");
        accent.SelectedIndex = settings.Accent + 1;

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Aparência",
            Content = new StackPanel { MinWidth = 320, Spacing = 16, Children = { density, theme, accent } },
            PrimaryButtonText = "Guardar",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await Dialogs.ShowAsync(dialog) != ContentDialogResult.Primary)
            return;

        var compact = density.SelectedIndex == 1;
        settings.Theme = (ThemeChoice)Math.Max(0, theme.SelectedIndex);
        settings.Accent = Math.Max(0, accent.SelectedIndex) - 1;
        settings.Compact = compact;
        settings.Save(App.SettingsPath);

        // All of it is shown at once; the rows are drawn again to take the density and the theme.
        Ui.Compact = compact;
        App.ApplyAppearance();
        ViewModel.RebuildRows();
        UpdateHeaderIcon();
    }
}
