using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Teta.Assistant;
using Teta.Services;

namespace Teta.ViewModels;

/// <summary>One thing said in the conversation. An assistant message may carry an offer, open until accepted or ignored.</summary>
public sealed partial class AssistantMessage : ObservableObject
{
    public AssistantMessage(bool isUser, string text, bool isError = false, AssistantProposal? proposal = null)
    {
        IsUser = isUser;
        Text = text;
        IsError = isError;
        Proposal = proposal;
        Offers = proposal is null
            ? []
            : proposal.Tasks.Select(t => t.Summary).Concat(proposal.Actions.Select(a => a.Summary)).Select(s => "• " + s).ToList();
        IsOpen = proposal?.HasOffers == true;
    }

    public bool IsUser { get; }

    public string Text { get; }

    public bool HasText => Text.Length > 0;

    public bool IsError { get; }

    public AssistantProposal? Proposal { get; }

    /// <summary>What it offers to do, one line each.</summary>
    public IReadOnlyList<string> Offers { get; }

    /// <summary>A question that got no answer: left out of what the assistant is told of the conversation.</summary>
    public bool Skip { get; set; }

    /// <summary>The offer is waiting for Aceitar or Ignorar.</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>What came of the offer ("2 tarefas criadas.", "Ignorado.").</summary>
    [ObservableProperty]
    public partial string Outcome { get; set; } = "";
}

/// <summary>The conversation with the assistant, the key and the consent it needs. The conversation lives only in memory.</summary>
public sealed partial class AssistantViewModel : ObservableObject
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(45) };

    private readonly MainViewModel _main;
    private string? _key;

    public AssistantViewModel(MainViewModel main)
    {
        _main = main;
        AssistantKey.Migrate(App.Settings, App.SettingsPath);
        _key = AssistantKey.Read(App.Settings);
        Consented = App.Settings.AssistantConsent;
        HasKey = _key is not null;
        Messages.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
    }

    public ObservableCollection<AssistantMessage> Messages { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSend))]
    public partial string Input { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSend), nameof(IsIdle))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsKey), nameof(NeedsConsent), nameof(IsChatting))]
    public partial bool HasKey { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsConsent), nameof(IsChatting))]
    public partial bool Consented { get; set; }

    [ObservableProperty]
    public partial string KeyError { get; set; } = "";

    public bool NeedsKey => !HasKey;

    public bool NeedsConsent => HasKey && !Consented;

    public bool IsChatting => HasKey && Consented;

    public bool IsIdle => !IsBusy;

    public bool CanSend => !IsBusy && Input.Trim().Length > 0;

    /// <summary>Shown while nothing has been said yet.</summary>
    public bool IsEmpty => Messages.Count == 0;

    public void Refresh()
    {
        HasKey = _key is not null;
        OnPropertyChanged(nameof(IsEmpty));
    }

    public void SaveKey(string key)
    {
        key = key.Trim();
        if (key.Length < 10 || key.Any(char.IsWhiteSpace))
        {
            KeyError = "Isso não parece uma chave da API. Copia-a inteira de aistudio.google.com/apikey.";
            return;
        }
        KeyError = AssistantKey.Store(App.Settings, App.SettingsPath, key) ? "" : "Não consegui guardar a chave. A app guarda-a só até fechar.";
        _key = key;
        Refresh();
    }

    public void ForgetKey()
    {
        AssistantKey.Store(App.Settings, App.SettingsPath, null);
        _key = null;
        Messages.Clear();
        Refresh();
    }

    public void Consent()
    {
        App.Settings.AssistantConsent = true;
        App.Settings.Save(App.SettingsPath);
        Consented = true;
    }

    public void NewConversation()
    {
        Messages.Clear();
        OnPropertyChanged(nameof(IsEmpty));
    }

    public async Task SendAsync()
    {
        var text = Input.Trim();
        if (text.Length == 0 || IsBusy || _key is null || !_main.Store.IsReady)
            return;
        Input = "";

        // Only questions that were answered, so the turns alternate.
        var history = new List<ChatTurn>();
        for (var i = 0; i + 1 < Messages.Count; i++)
            if (Messages[i] is { IsUser: true, Skip: false } question && Messages[i + 1] is { IsUser: false, IsError: false, HasText: true } answer)
            {
                history.Add(new ChatTurn(true, question.Text));
                history.Add(new ChatTurn(false, answer.Text));
            }

        var asked = new AssistantMessage(true, text);
        Messages.Add(asked);
        OnPropertyChanged(nameof(IsEmpty));
        IsBusy = true;
        try
        {
            var now = DateTimeOffset.Now;
            var context = AssistantContextBuilder.Build(_main.Store.Items, _main.Store.Projects, now);
            var client = new GeminiClient(Http, _key, Environment.GetEnvironmentVariable("TETA_ASSISTANT_URL"));
            var result = await client.GenerateAsync(AssistantPrompt.System(), history.TakeLast(20).ToList(), AssistantPrompt.UserTurn(context.Text, text));
            if (!result.Ok)
                Fail(asked, result.Error!);
            else if (AssistantParser.Parse(result.Text ?? "", context, _main.Store.Projects, now) is { } proposal)
                Messages.Add(new AssistantMessage(false, proposal.Reply, proposal: proposal));
            else
                Fail(asked, "Não percebi a resposta do Gemini. Tenta outra vez.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Fail(AssistantMessage asked, string error)
    {
        asked.Skip = true;
        Messages.Add(new AssistantMessage(false, error, isError: true));
    }

    public void Accept(AssistantMessage message)
    {
        if (!message.IsOpen || message.Proposal is not { } proposal)
            return;
        message.IsOpen = false;
        message.Outcome = _main.ApplyProposal(proposal);
    }

    public void Ignore(AssistantMessage message)
    {
        message.IsOpen = false;
        message.Outcome = "Ignorado.";
    }
}
