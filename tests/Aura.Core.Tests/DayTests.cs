using Aura.Core.Day;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Reminders;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Tests;

public sealed class DayTests : IDisposable
{
    /// <summary>Quarta-feira, 6 de janeiro de 2027, 8 horas.</summary>
    private sealed class Clock : TimeProvider { public DateTime Now = new(2027, 1, 6, 8, 0, 0); public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero); public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc; }
    private readonly Clock _clock = new(); private readonly AuraDatabase _db = new(":memory:"); private readonly ReminderBook _book; private readonly List<string> _ran = []; private bool _home = true, _board = true, _mail; private string? _slow, _broken;
    public DayTests() => _book = new(_db, _clock); public void Dispose() => _db.Dispose();

    private async Task<ToolResult> Say(string said, string language = "pt")
    {
        var call = new IntentRouter().Interpret(said, language); Assert.Equal("day.brief", call?.Tool);
        return await new ToolExecutor(_tools ??= [.. new DayTools(_book, Run, () => _home, () => _board, TimeSpan.FromMilliseconds(150), mail: () => _mail).Create()], new PermissionPolicy(), _db).RunAsync(call! with { Said = said }, language, (_, _) => Task.FromResult(false), default);
    }
    private ITool[]? _tools;
    private async Task<ToolResult> Run(ToolCall call, string language, CancellationToken ct)
    {
        _ran.Add(call.Tool); if (_slow == call.Tool) await Task.Delay(Timeout.Infinite, ct); if (_broken == call.Tool) return new(false, "Sem conexão.");
        return call.Tool switch
        {
            "weather.now" => new(true, call.Arguments["day"] is "tomorrow" ? "Amanhã em Porto Alegre, chuva." : "Em Porto Alegre faz 22 graus agora."),
            "work.advise" => new(true, "Portal tem 3 itens abertos.") { Notes = "texto só para o cérebro", Panel = new("work", "Portal", [new RowsBlock([new("Fazendo", "2")]), new RowsBlock([new("Erro no pagamento")])]) },
            "mail.list" => new(true, "2 e-mails não lidos. De Ana: Demissão do Caio.") { Panel = new("mail", "E-mails", [new RowsBlock([new("1. Demissão do Caio", "09:00", "Ana")])]) },
            _ => new(true, "tudo") { Panel = new("news", "Notícias", [new RowsBlock([.. Enumerable.Range(1, 6).Select(i => new Row($"{i}. Manchete {i}", Detail: "Jornal"))])]) },
        };
    }

    [Fact]
    public async Task PutsTheDayTogether()
    {
        _book.Add("mandar a ata", new(2027, 1, 6, 11, 0, 0), null, "pt"); _book.Add("dentista", new(2027, 1, 7, 15, 0, 0), null, "pt");
        var r = await Say("resume o meu dia"); Assert.True(r.Ok); Assert.Null(r.Notes);
        foreach (var part in new[] { "Bom dia.", "Um lembrete para hoje", "mandar a ata", "22 graus", "Portal tem 3 itens abertos.", "Nas notícias: Manchete 1." }) Assert.Contains(part, r.Speech); Assert.DoesNotContain("dentista", r.Speech); Assert.DoesNotContain("Não consegui", r.Speech);
        var rows = r.Panel!.Blocks.OfType<RowsBlock>().SelectMany(b => b.Items).Select(i => i.Label).ToArray(); Assert.Equal(["mandar a ata", "Erro no pagamento", "1. Manchete 1", "2. Manchete 2", "3. Manchete 3"], rows);
        Assert.True(_ran.IndexOf("news.today") > _ran.IndexOf("work.advise"));
    }

    [Fact]
    public async Task MailIsCountedAloudAndShownOnlyOnScreen()
    {
        _mail = true; var r = await Say("resume o meu dia"); Assert.Contains("2 e-mails não lidos.", r.Speech); Assert.DoesNotContain("Caio", r.Speech); Assert.Contains(r.Panel!.Blocks.OfType<RowsBlock>(), b => b.Items[0].Label == "Demissão do Caio"); Assert.True(_ran.IndexOf("news.today") > _ran.IndexOf("mail.list"));
        _ran.Clear(); await Say("o que eu tenho amanhã"); Assert.DoesNotContain("mail.list", _ran);
    }

    [Fact]
    public async Task TomorrowHasNoNews()
    {
        _book.Add("dentista", new(2027, 1, 7, 15, 0, 0), null, "pt"); var r = await Say("o que eu tenho amanhã"); Assert.Contains("Um lembrete para amanhã", r.Speech); Assert.Contains("Amanhã em Porto Alegre", r.Speech); Assert.DoesNotContain("news.today", _ran); Assert.Equal("Amanhã", r.Panel!.Title);
    }

    [Fact]
    public async Task ASlowOrBrokenPartIsSaidAndDoesNotHoldTheRest()
    {
        _slow = "weather.now"; _broken = "news.today"; var r = await Say("resumo do dia"); Assert.True(r.Ok); Assert.Contains("Portal", r.Speech); Assert.Contains("Não consegui ver", r.Speech); Assert.Contains("o tempo", r.Speech); Assert.Contains("as notícias", r.Speech);
    }

    [Fact]
    public async Task OnlyAsksForWhatThePersonSetUp()
    {
        _home = _board = false; var r = await Say("resumo do dia"); Assert.Equal(["news.today"], _ran); Assert.DoesNotContain("Não consegui", r.Speech); Assert.Contains("Nenhum lembrete para hoje.", r.Speech);
    }

    [Fact]
    public async Task GoodMorningBringsItOnceADay()
    {
        Assert.Contains("Portal", (await Say("bom dia, Aura")).Speech); var again = await Say("bom dia"); Assert.True(again.AskMind); Assert.Equal("Bom dia.", again.Speech); Assert.Equal(3, _ran.Count);
        _clock.Now = _clock.Now.AddDays(1); Assert.Contains("Portal", (await Say("bom dia")).Speech); _clock.Now = new(2027, 1, 8, 15, 0, 0); Assert.Equal("Boa tarde.", (await Say("bom dia")).Speech);
    }

    [Theory]
    [InlineData("me dá o resumo do dia", "today")] [InlineData("resumo de hoje", "today")] [InlineData("como está o meu dia", "today")] [InlineData("como vai ser meu dia amanhã", "tomorrow")] [InlineData("o que tenho para hoje", "today")] [InlineData("resumo de amanhã", "tomorrow")] [InlineData("what do I have tomorrow", "tomorrow")] [InlineData("give me my daily brief", null)]
    [InlineData("como está o dia", null)] [InlineData("bom dia para lançar o produto", null)] [InlineData("o que eu faço primeiro hoje", null)] [InlineData("resumo do projeto", null)] [InlineData("resume o dia do cliente", null)] [InlineData("como está o tempo hoje", null)] [InlineData("o que eu tenho marcado para hoje", null)]
    public void OnlyWhenTheWholeSentenceIsThat(string said, string? day)
    {
        var call = new IntentRouter().Interpret(said, "pt"); if (day is null) Assert.NotEqual("day.brief", call?.Tool); else { Assert.Equal("day.brief", call?.Tool); Assert.Equal(day, call!.Arguments["day"]); }
    }
}
