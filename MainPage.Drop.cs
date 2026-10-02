using Microsoft.UI.Xaml;
using Teta.Tasks;
using Windows.ApplicationModel.DataTransfer;

namespace Teta;

// Something dragged onto the window from outside (a text selection, a link, files) becomes a task.
public sealed partial class MainPage
{
    private static bool CarriesTaskContent(DataPackageView view) =>
        view.Contains(StandardDataFormats.StorageItems) || view.Contains(StandardDataFormats.WebLink) ||
        view.Contains(StandardDataFormats.Uri) || view.Contains(StandardDataFormats.Text);

    private void Page_DragOver(object sender, DragEventArgs e)
    {
        // Tasks being dragged around inside the window are the list's business.
        if (_dragged.Count > 0 || !ViewModel.CanAddTasks || !CarriesTaskContent(e.DataView))
            return;
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Criar tarefa";
        e.DragUIOverride.IsGlyphVisible = false;
        e.Handled = true;
    }

    private async void Page_Drop(object sender, DragEventArgs e)
    {
        if (_dragged.Count > 0 || !ViewModel.CanAddTasks || !CarriesTaskContent(e.DataView))
            return;
        e.Handled = true;

        string? text = null;
        Uri? link = null;
        var files = new List<string>();
        var deferral = e.GetDeferral();
        try
        {
            var view = e.DataView;
            if (view.Contains(StandardDataFormats.StorageItems))
                files.AddRange((await view.GetStorageItemsAsync()).Select(i => i.Path));
            if (view.Contains(StandardDataFormats.WebLink))
                link = await view.GetWebLinkAsync();
            else if (view.Contains(StandardDataFormats.Uri))
                link = await view.GetUriAsync();
            if (view.Contains(StandardDataFormats.Text))
                text = await view.GetTextAsync();
        }
        catch (Exception)
        {
            // Some sources hand over less than they promised: make a task of whatever did arrive.
        }
        finally
        {
            deferral.Complete();
        }

        var tasks = DropContent.ToTasks(text, link is { Scheme: "http" or "https" } ? link : null, files);
        switch (tasks.Count)
        {
            case 0:
                return;
            case 1:
                ViewModel.OpenComposerWith(tasks[0]);
                DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => ComposerTitle?.Focus(FocusState.Programmatic));
                return;
        }

        var names = string.Join(Environment.NewLine, tasks.Take(8).Select(t => "• " + t.Title)) + (tasks.Count > 8 ? $"{Environment.NewLine}… e mais {tasks.Count - 8}" : "");
        if (await Dialogs.ConfirmAsync(XamlRoot, $"Criar {tasks.Count} tarefas?", names, "Criar"))
            ViewModel.CreateFromDrop(tasks);
    }
}
