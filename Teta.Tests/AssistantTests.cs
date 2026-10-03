using System.Net;
using System.Text;
using System.Text.Json;
using Teta.Assistant;
using Teta.Models;
using Teta.Tasks;

namespace Teta.Tests;

public class AssistantTests
{
    // Wednesday 7 October 2026, 10:00 on this computer's clock.
    private static readonly DateTimeOffset Now = TaskReminders.At(new DateOnly(2026, 10, 7), new TimeOnly(10, 0));
    private static readonly DateOnly Today = new(2026, 10, 7);

    private sealed class FakeHandler(Func<HttpRequestMessage, string?, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Request = request;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancel);
            return respond(request, Body);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static string Candidate(string answer) =>
        JsonSerializer.Serialize(new { candidates = new[] { new { content = new { parts = new[] { new { text = answer } } } } } });

    // ---- the request ----

    [Fact]
    public async Task The_request_goes_to_the_model_with_the_key_in_a_header_and_asks_for_json()
    {
        var handler = new FakeHandler((_, _) => Json(HttpStatusCode.OK, Candidate("{\"reply\":\"Olá\"}")));
        var client = new GeminiClient(new HttpClient(handler), "CHAVE-SECRETA");

        var result = await client.GenerateAsync("SISTEMA", [new ChatTurn(true, "oi"), new ChatTurn(false, "olá")], "pedido novo");

        Assert.True(result.Ok);
        Assert.Equal("{\"reply\":\"Olá\"}", result.Text);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash-lite:generateContent", handler.Request!.RequestUri!.ToString());
        Assert.Equal("CHAVE-SECRETA", Assert.Single(handler.Request.Headers.GetValues("x-goog-api-key")));
        Assert.DoesNotContain("CHAVE-SECRETA", handler.Body!);          // never in the address or the body
        Assert.DoesNotContain("CHAVE-SECRETA", handler.Request.RequestUri.Query);

        using var body = JsonDocument.Parse(handler.Body!);
        var root = body.RootElement;
        Assert.Equal("SISTEMA", root.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString());
        var contents = root.GetProperty("contents");
        Assert.Equal(["user", "model", "user"], contents.EnumerateArray().Select(c => c.GetProperty("role").GetString()));
        Assert.Equal("pedido novo", contents[2].GetProperty("parts")[0].GetProperty("text").GetString());
        var config = root.GetProperty("generationConfig");
        Assert.Equal("application/json", config.GetProperty("responseMimeType").GetString());
        Assert.Equal("OBJECT", config.GetProperty("responseSchema").GetProperty("type").GetString());
    }

    [Fact]
    public void The_schema_spells_out_the_choices_the_answer_may_use()
    {
        using var body = JsonDocument.Parse(GeminiClient.BuildRequest("s", [], "u"));
        var properties = body.RootElement.GetProperty("generationConfig").GetProperty("responseSchema").GetProperty("properties");
        var task = properties.GetProperty("tasks").GetProperty("items").GetProperty("properties");

        Assert.Equal(["Inbox", "Today", "Evening", "Tomorrow", "Date", "Anytime", "Someday"], task.GetProperty("when").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["None", "Daily", "Weekly", "Monthly", "Yearly"], task.GetProperty("repeat").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["complete", "reschedule"], properties.GetProperty("actions").GetProperty("items").GetProperty("properties").GetProperty("type").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task A_different_address_and_model_can_be_given()
    {
        var handler = new FakeHandler((_, _) => Json(HttpStatusCode.OK, Candidate("{}")));

        await new GeminiClient(new HttpClient(handler), "k", "http://localhost:9999/v1/", "outro-modelo").GenerateAsync("s", [], "u");

        Assert.Equal("http://localhost:9999/v1/models/outro-modelo:generateContent", handler.Request!.RequestUri!.ToString());
    }

    // ---- the answers and what goes wrong ----

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "chave")]
    [InlineData(HttpStatusCode.Forbidden, "chave")]
    [InlineData(HttpStatusCode.TooManyRequests, "limite")]
    [InlineData(HttpStatusCode.InternalServerError, "problemas")]
    [InlineData(HttpStatusCode.NotFound, "modelo")]
    public void Errors_are_explained_in_portuguese(HttpStatusCode status, string word)
    {
        var result = GeminiClient.ReadResponse(status, "{\"error\":{\"message\":\"x\"}}");

        Assert.False(result.Ok);
        Assert.Contains(word, result.Error);
    }

    [Fact]
    public void A_bad_key_is_told_apart_from_other_bad_requests()
    {
        var badKey = GeminiClient.ReadResponse(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"API key not valid. Please pass a valid API key.\"}}");
        var other = GeminiClient.ReadResponse(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"Invalid JSON payload\"}}");

        Assert.Contains("chave", badKey.Error);
        Assert.Contains("Invalid JSON payload", other.Error);
    }

    [Theory]
    [InlineData("{\"candidates\":[]}")]
    [InlineData("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"  \"}]}}]}")]
    [InlineData("{}")]
    public void An_empty_answer_is_an_error_and_not_a_crash(string body)
    {
        Assert.False(GeminiClient.ReadResponse(HttpStatusCode.OK, body).Ok);
    }

    [Fact]
    public void A_blocked_prompt_and_unreadable_bodies_are_explained()
    {
        Assert.Contains("bloqueado", GeminiClient.ReadResponse(HttpStatusCode.OK, "{\"promptFeedback\":{\"blockReason\":\"SAFETY\"}}").Error);
        Assert.False(GeminiClient.ReadResponse(HttpStatusCode.OK, "<html>").Ok);
        Assert.False(GeminiClient.ReadResponse(HttpStatusCode.BadGateway, "<html>").Ok);
    }

    [Fact]
    public async Task A_network_failure_or_a_timeout_comes_back_as_an_error()
    {
        var down = new GeminiClient(new HttpClient(new FakeHandler((_, _) => throw new HttpRequestException("no network"))), "k");
        var slow = new GeminiClient(new HttpClient(new FakeHandler((_, _) => throw new TaskCanceledException("timeout"))), "k");

        Assert.Contains("ligação", (await down.GenerateAsync("s", [], "u")).Error);
        Assert.Contains("demorou", (await slow.GenerateAsync("s", [], "u")).Error);
        Assert.Contains("chave", (await new GeminiClient(new HttpClient(), " ").GenerateAsync("s", [], "u")).Error);
    }

    // ---- what the assistant is told ----

    private static TodoItem Task(string title, WhenKind when = WhenKind.Anytime, DateOnly? deadline = null, string tags = "", Project? list = null)
    {
        var item = new TodoItem { Title = title, When = when, Deadline = deadline, Tags = tags, Order = 1 };
        if (list is not null)
            TaskSchedule.AssignProject(item, list.Id);
        item.ProjectName = list?.Name ?? "";
        return item;
    }

    [Fact]
    public void The_context_lists_the_open_tasks_with_short_ids_and_puts_late_ones_first()
    {
        var casa = new Project { Name = "Casa" };
        var late = Task("Pagar a renda", deadline: Today.AddDays(-2));
        var today = Task("Comprar pão", WhenKind.Today, tags: "#casa", list: casa);
        var someday = Task("Aprender | piano\nà noite", WhenKind.Someday);
        var done = Task("Feita");
        done.SetDone(true, Now);
        var trashed = Task("Apagada");
        trashed.MoveToTrash(Now);

        var context = AssistantContextBuilder.Build([someday, today, done, late, trashed], [casa], Now);

        Assert.StartsWith("Hoje é quarta-feira, 2026-10-07, 10:00.", context.Text);
        Assert.Contains("Listas: Casa.", context.Text);
        Assert.Equal(["t1", "t2", "t3"], context.Tasks.Keys);
        Assert.Same(late, context.Tasks["t1"]);
        Assert.Same(today, context.Tasks["t2"]);
        Assert.Contains("t1 | Pagar a renda | a qualquer altura | prazo 2026-10-05 (em atraso) | sem lista | sem etiquetas", context.Text);
        Assert.Contains("t2 | Comprar pão | hoje | sem prazo | Casa | #casa", context.Text);
        Assert.Contains("t3 | Aprender piano à noite | algum dia", context.Text);      // one line, none of our separators
        Assert.DoesNotContain("Feita", context.Text);
        Assert.DoesNotContain("Apagada", context.Text);
        Assert.DoesNotContain(late.Id.ToString(), context.Text);                        // real ids never leave the app
    }

    [Fact]
    public void A_big_list_is_cut_and_says_so()
    {
        var tasks = Enumerable.Range(0, AssistantContextBuilder.MaxTasks + 7).Select(i => Task($"Tarefa {i}")).ToList();

        var context = AssistantContextBuilder.Build(tasks, [], Now);

        Assert.Equal(AssistantContextBuilder.MaxTasks, context.Tasks.Count);
        Assert.Contains("mais 7 tarefas abertas não listadas", context.Text);
        Assert.Contains("Listas: nenhuma.", context.Text);
        Assert.Contains("Tarefas abertas: nenhuma.", AssistantContextBuilder.Build([], [], Now).Text);
    }

    // ---- what comes back ----

    private static AssistantProposal Parse(string json, AssistantContext? context = null, params Project[] lists) =>
        AssistantParser.Parse(json, context ?? new AssistantContext("", new Dictionary<string, TodoItem>()), lists, Now)!;

    [Fact]
    public void Tasks_come_with_their_day_reminder_tags_list_and_subtasks()
    {
        var casa = new Project { Name = "Casa" };
        var proposal = Parse("""
            {"reply":"Feito!","tasks":[{"title":"  Ligar à avó ","notes":"Perguntar da operação","when":"Date","date":"2026-10-08",
             "deadline":"2026-10-09","reminder":"2026-10-08T18:00","list":"casa","tags":["#família","avós"],"repeat":"Weekly",
             "subtasks":["Ver o número"," ",""]}]}
            """, null, casa);

        Assert.Equal("Feito!", proposal.Reply);
        var task = Assert.Single(proposal.Tasks);
        var draft = task.Draft;
        Assert.Equal(("Ligar à avó", "Perguntar da operação"), (draft.Title, draft.Notes));
        Assert.Equal((WhenChoice.Date, new DateOnly(2026, 10, 8), new DateOnly(2026, 10, 9)), (draft.When, draft.Date, draft.Deadline));
        Assert.Equal(TaskReminders.At(new DateOnly(2026, 10, 8), new TimeOnly(18, 0)), draft.Reminder);
        Assert.Equal(("#família #avós", casa.Id, RepeatKind.Weekly), (draft.Tags, draft.ProjectId, draft.Repeat));
        Assert.Equal(["Ver o número"], draft.CollectSubtasks());
        Assert.Equal("Ligar à avó · amanhã · prazo sex, 9 out · lembrete amanhã, 18:00 · todas as semanas · #família #avós · lista Casa · 1 subtarefa", task.Summary);
        Assert.NotNull(draft.TryCreate(Today, Now, out _));                        // and it makes a real task
    }

    [Fact]
    public void What_does_not_make_sense_is_put_right_or_dropped()
    {
        var proposal = Parse("""
            {"reply":"","tasks":[
              {"title":""},
              {"title":"Sem dia","when":"Date"},
              {"title":"Dia passado","when":"Date","date":"2026-10-01","deadline":"2026-09-01","reminder":"2026-10-01T09:00","list":"Inexistente","repeat":"Fortnightly"},
              {"title":"Só com data","date":"2026-10-12"},
              {"title":"Amanhã","when":"Tomorrow","date":"2026-12-01"}]}
            """);

        Assert.Equal(["Sem dia", "Dia passado", "Só com data", "Amanhã"], proposal.Tasks.Select(t => t.Draft.Title));
        Assert.Equal(WhenChoice.Inbox, proposal.Tasks[0].Draft.When);
        var past = proposal.Tasks[1].Draft;
        Assert.Equal((WhenChoice.Today, null, null, null, RepeatKind.None), (past.When, past.Date, past.Deadline, past.Reminder, past.Repeat));
        Assert.Null(past.ProjectId);
        Assert.Equal((WhenChoice.Date, new DateOnly(2026, 10, 12)), (proposal.Tasks[2].Draft.When, proposal.Tasks[2].Draft.Date));
        Assert.Null(proposal.Tasks[3].Draft.Date);
    }

    [Fact]
    public void Actions_only_work_on_tasks_the_assistant_was_shown()
    {
        var late = Task("Pagar a renda");
        var context = new AssistantContext("", new Dictionary<string, TodoItem> { ["t1"] = late });

        var proposal = Parse("""
            {"reply":"ok","actions":[
              {"type":"complete","taskId":"t1"},
              {"type":"complete","taskId":"t9"},
              {"type":"reschedule","taskId":"t1","when":"Tomorrow"},
              {"type":"reschedule","taskId":"t1","when":"Date","date":"2026-10-20"},
              {"type":"reschedule","taskId":"t1","when":"Date"},
              {"type":"reschedule","taskId":"t1"},
              {"type":"delete","taskId":"t1"},
              {"taskId":"t1"}]}
            """, context);

        Assert.Equal(
            ["Concluir «Pagar a renda»", "Mudar «Pagar a renda» para amanhã", "Mudar «Pagar a renda» para ter, 20 out"],
            proposal.Actions.Select(a => a.Summary));
        Assert.All(proposal.Actions, a => Assert.Same(late, a.Task));
        Assert.Equal(ProposedActionKind.Complete, proposal.Actions[0].Kind);
        Assert.Equal((WhenChoice.Date, new DateOnly(2026, 10, 20)), (proposal.Actions[2].When!.Value, proposal.Actions[2].Date!.Value));
        Assert.True(proposal.HasOffers);
    }

    [Fact]
    public void A_chat_answer_with_no_offers_has_none_and_nonsense_is_not_an_answer()
    {
        Assert.False(Parse("{\"reply\":\"Tens 2 tarefas em atraso.\"}").HasOffers);
        Assert.Null(AssistantParser.Parse("não é json", new AssistantContext("", new Dictionary<string, TodoItem>()), [], Now));
        Assert.Null(AssistantParser.Parse("[1,2]", new AssistantContext("", new Dictionary<string, TodoItem>()), [], Now));
        Assert.Equal("", Parse("{\"tasks\":null,\"actions\":null}").Reply);
    }

    [Fact]
    public void Too_many_offers_are_cut()
    {
        var tasks = string.Join(",", Enumerable.Range(0, 40).Select(i => $"{{\"title\":\"T{i}\"}}"));

        Assert.Equal(AssistantParser.MaxTasks, Parse($"{{\"reply\":\"\",\"tasks\":[{tasks}]}}").Tasks.Count);
    }

    [Fact]
    public void The_instructions_say_what_the_model_must_and_must_not_do()
    {
        var prompt = AssistantPrompt.System();

        Assert.Contains("JSON", prompt);
        Assert.Contains("nunca inventes ids", prompt);
        Assert.Contains("aceitar", prompt);
        Assert.Contains("Situação atual:\nCONTEXTO", AssistantPrompt.UserTurn("CONTEXTO", "PEDIDO").Replace("\r\n", "\n"));
    }
}
