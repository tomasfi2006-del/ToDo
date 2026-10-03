using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Teta.ViewModels;
using Windows.System;
using Windows.UI.Core;

namespace Teta;

/// <summary>The assistant's pane: its key and consent, then the conversation.</summary>
public sealed partial class AssistantPane : UserControl
{
    public AssistantPane(MainViewModel main)
    {
        ViewModel = new AssistantViewModel(main);
        InitializeComponent();
        // New messages come into view.
        ViewModel.Messages.CollectionChanged += (_, _) => DispatcherQueue.TryEnqueue(() => MessageScroll.ChangeView(null, MessageScroll.ScrollableHeight, null));
    }

    public AssistantViewModel ViewModel { get; }

    /// <summary>Puts the cursor where the person is next to type.</summary>
    public void FocusInput()
    {
        if (ViewModel.NeedsKey)
            KeyBox.Focus(FocusState.Programmatic);
        else if (ViewModel.IsChatting)
            InputBox.Focus(FocusState.Programmatic);
    }

    /// <summary>Asks the page to close the pane. The page sets it.</summary>
    public Action? Close { get; set; }

    private void Close_Click(object sender, RoutedEventArgs e) => Close?.Invoke();

    private void SaveKey_Click(object sender, RoutedEventArgs e) => SaveKey();

    private void KeyBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            SaveKey();
        }
    }

    private void SaveKey()
    {
        ViewModel.SaveKey(KeyBox.Password);
        if (!ViewModel.NeedsKey)
        {
            KeyBox.Password = "";
            DispatcherQueue.TryEnqueue(FocusInput);
        }
    }

    private void Consent_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.Consent();
        DispatcherQueue.TryEnqueue(FocusInput);
    }

    private void NewConversation_Click(object sender, RoutedEventArgs e) => ViewModel.NewConversation();

    private void ForgetKey_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.ForgetKey();
        DispatcherQueue.TryEnqueue(FocusInput);
    }

    private void Send_Click(object sender, RoutedEventArgs e) => _ = SendAsync();

    // Enter sends; Shift+Enter makes a new line.
    private void Input_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down))
            return;
        e.Handled = true;
        _ = SendAsync();
    }

    private async Task SendAsync()
    {
        await ViewModel.SendAsync();
        InputBox.Focus(FocusState.Programmatic);
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is AssistantMessage message)
            ViewModel.Accept(message);
    }

    private void Ignore_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is AssistantMessage message)
            ViewModel.Ignore(message);
    }
}
