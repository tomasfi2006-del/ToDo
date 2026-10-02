using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Teta.Models;
using Teta.Tasks;
using Teta.ViewModels;

namespace Teta;

// Headings: titles that divide one of the user's lists into blocks.
public sealed partial class MainPage
{
    private void NewHeading_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.CurrentProject is { } project)
            _ = NewHeadingAsync(project);
    }

    private async Task NewHeadingAsync(Project project)
    {
        var taken = HeadingOps.Of(ViewModel.Store.Headings, project.Id).Select(h => h.Title);
        if (await AskNameAsync("Novo cabeçalho", "Criar", taken, null, "Título do cabeçalho", "Por exemplo, Antes da viagem") is { } title)
            ViewModel.Store.AddHeading(project, title);
    }

    // Right-click on a heading of a list: rename it, or delete it (its tasks stay in the list).
    private void HeadingHeader_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (sender is not FrameworkElement { DataContext: GroupHeader { HeadingId: { } id } } element ||
            ViewModel.Store.Headings.FirstOrDefault(h => h.Id == id) is not { } heading)
            return;

        var rename = new MenuFlyoutItem { Text = "Mudar o nome do cabeçalho", Icon = new FontIcon { Glyph = "" } };
        rename.Click += (_, _) => _ = RenameHeadingAsync(heading);
        var delete = new MenuFlyoutItem { Text = "Eliminar cabeçalho", Icon = new FontIcon { Glyph = "" } };
        delete.Click += (_, _) => ViewModel.Store.DeleteHeading(heading);
        var menu = new MenuFlyout { Items = { rename, delete } };

        if (args.TryGetPosition(element, out var position))
            menu.ShowAt(element, new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions { Position = position });
        else
            menu.ShowAt(element);
        args.Handled = true;
    }

    private async Task RenameHeadingAsync(Heading heading)
    {
        var taken = HeadingOps.Of(ViewModel.Store.Headings, heading.ProjectId).Where(h => h != heading).Select(h => h.Title);
        if (await AskNameAsync("Mudar o nome do cabeçalho", "Guardar", taken, heading.Title, "Título do cabeçalho", "Por exemplo, Antes da viagem") is { } title && title != heading.Title)
            ViewModel.Store.RenameHeading(heading, title);
    }
}
