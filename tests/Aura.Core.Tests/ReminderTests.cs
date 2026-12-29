using Aura.Core.Assistant;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Reminders;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Tests;

public sealed class ReminderTests : IDisposable
{
    /// <summary>Quarta-feira, 6 de janeiro de 2027, 10 horas.</summary>
    private sealed class Clock : TimeProvider { public DateTime Now = new(2027, 1, 6, 10, 0, 0); public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero); public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc; }
    private readonly Clock _clock = new(); private readonly AuraDatabase _db = new(":memory:"); private readonly ReminderBook _book; private readonly ToolExecutor _tools; private readonly List<string> _toasts = []; private bool _alone = true;
    public ReminderTests() { _book = new(_db, _clock, (_, t) => _toasts.Add(t)); _tools = new([.. new ReminderTools(_book, () => _alone, _clock).Create()], new PermissionPolicy(), _db); }
    public void Dispose() => _db.Dispose();
    private async Task<ToolResult> Say(string said, bool yes = true) { var call = new IntentRouter().Interpret(said, "pt"); Assert.NotNull(call); Assert.StartsWith("reminder.", call.Tool); return await _tools.RunAsync(call with { Said = said }, "pt", (_, _) => Task.FromResult(yes), default); }

    [Theory]
    [InlineData("me lembra de ligar para o João às três", "2027-01-06 15:00", "ligar para o João")] [InlineData("Aura, me lembra às três de ligar para o João.", "2027-01-06 15:00", "ligar para o João")] [InlineData("me lembra amanhã às nove da daily", "2027-01-07 09:00", "daily")]
    [InlineData("daqui a dez minutos me lembra de tirar o bolo", "2027-01-06 10:10", "tirar o bolo")] [InlineData("me avisa em meia hora", "2027-01-06 10:30", "")] [InlineData("me lembra de beber água daqui a uma hora e meia", "2027-01-06 11:30", "beber água")]
    [InlineData("me lembra da reunião com o cliente na sexta às 14h30", "2027-01-08 14:30", "reunião com o cliente")] [InlineData("me lembra de mandar a ata sexta-feira às 9:15", "2027-01-08 09:15", "mandar a ata")] [InlineData("me lembre de pagar o boleto dia dez ao meio-dia", "2027-01-10 12:00", "pagar o boleto")]
    [InlineData("cria um lembrete para revisar o backlog no dia 5 de fevereiro às quatro e meia da tarde", "2027-02-05 16:30", "revisar o backlog")] [InlineData("põe um alarme para as sete da noite", "2027-01-06 19:00", "")] [InlineData("me acorda às seis", "2027-01-07 06:00", "")]
    [InlineData("me lembra de sair às quinze para as três", "2027-01-06 14:45", "sair")] [InlineData("me lembra dez minutos antes da reunião das três", "2027-01-06 14:50", "reunião")] [InlineData("me lembra de mandar as duas atas às cinco", "2027-01-06 17:00", "mandar as duas atas")]
    [InlineData("amanhã às oito e quarenta e cinco me lembra do café", "2027-01-07 08:45", "café")] [InlineData("me lembra amanhã de manhã de regar as plantas", "2027-01-07 09:00", "regar as plantas")] [InlineData("me lembra de tomar remédio às oito hoje à noite", "2027-01-06 20:00", "tomar remédio")]
    [InlineData("me lembra à meia-noite de desligar o forno", "2027-01-07 00:00", "desligar o forno")] [InlineData("me lembra às nove de tomar remédio", "2027-01-06 21:00", "tomar remédio")] [InlineData("me lembra segunda que vem às 10 da apresentação para a diretoria", "2027-01-11 10:00", "apresentação para a diretoria")]
    [InlineData("me lembra de revisar a segunda entrega às 16 horas", "2027-01-06 16:00", "revisar a segunda entrega")] [InlineData("me lembra de entregar o relatório 15/01 às 18h", "2027-01-15 18:00", "entregar o relatório")] [InlineData("me lembra daqui a três dias às nove de cobrar o Bruno", "2027-01-09 09:00", "cobrar o Bruno")]
    [InlineData("me lembra à uma de almoçar", "2027-01-06 13:00", "almoçar")] [InlineData("me lembra da reunião de uma hora às duas", "2027-01-06 14:00", "reunião de uma hora")] [InlineData("timer de cinco minutos", "2027-01-06 10:05", "")] [InlineData("coloca um timer de uma hora e vinte minutos para o bolo", "2027-01-06 11:20", "bolo")]
    [InlineData("marca um alarme para amanhã às seis e meia", "2027-01-07 06:30", "")] [InlineData("não esquece de me avisar às quatro da reunião", "2027-01-06 16:00", "reunião")] [InlineData("abre o Chrome e me lembra às três de ligar para a Ana", "2027-01-06 15:00", "ligar para a Ana")] [InlineData("me lembra de reservar uma sala para dez pessoas às quatro", "2027-01-06 16:00", "reservar uma sala para dez pessoas")]
    [InlineData("não posso esquecer de mandar a ata para o cliente amanhã às cinco da tarde", "2027-01-07 17:00", "mandar a ata para o cliente")]
    [InlineData("remind me to call John at 3 pm", "2027-01-06 15:00", "call John")] [InlineData("remind me in twenty minutes to stretch", "2027-01-06 10:20", "stretch")] [InlineData("remind me tomorrow at 9:30 am about the daily", "2027-01-07 09:30", "daily")] [InlineData("me lembra de comprar 3 pães às 17h", "2027-01-06 17:00", "comprar 3 pães")]
    public void ReadsTheTimeAndKeepsTheWords(string said, string at, string text)
    {
        Assert.Equal("reminder.add", new IntentRouter().InterpretAll(said, "pt")[^1].Tool); var w = SpokenWhen.Read(said, _clock.Now); Assert.Equal((at, text), (w.At?.ToString("yyyy-MM-dd HH:mm"), w.Text)); Assert.Null(w.Every);
    }

    [Theory]
    [InlineData("me lembra às seis da tarde de buscar a encomenda e coloca o som no mudo", "volume.set", "me lembra às seis da tarde de buscar a encomenda")] [InlineData("me lembra às três de sair, abre o Spotify", "programs.open", "me lembra às três de sair")]
    [InlineData("me lembra às seis de comprar pão e fechar a janela", null, null)] [InlineData("me lembra às três de buscar a Ana e o João", null, null)] [InlineData("me lembra às três de ligar para o João e o financeiro paga", null, null)]
    public void AnOrderAfterTheReminderIsDoneNow(string said, string? tool, string? words)
    {
        var calls = new IntentRouter().InterpretAll(said, "pt"); Assert.Equal("reminder.add", calls[0].Tool); if (tool is null) { Assert.Single(calls); Assert.False(calls[0].Arguments.ContainsKey("words")); return; }
        Assert.StartsWith(tool[..6], calls[1].Tool); Assert.Equal(words, calls[0].Arguments["words"]);
    }

    [Theory]
    [InlineData("me lembra da daily todo dia útil às nove", "u", "2027-01-07 09:00", "daily")] [InlineData("me lembra de segunda a sexta às 9h da daily", "u", "2027-01-07 09:00", "daily")] [InlineData("todo dia às oito da noite me lembra de tomar remédio", "d127", "2027-01-06 20:00", "tomar remédio")]
    [InlineData("me lembra toda segunda e quarta às dez e meia da planning", "d10", "2027-01-06 10:30", "planning")] [InlineData("me lembra toda sexta-feira às 16h de mandar o relatório", "d32", "2027-01-08 16:00", "mandar o relatório")] [InlineData("me lembra todo dia 5 às 10h de pagar o aluguel", "m5", "2027-02-05 10:00", "pagar o aluguel")]
    [InlineData("remind me every weekday at 9 am about the daily", "u", "2027-01-07 09:00", "daily")] [InlineData("me lembra todo dia nove horas da daily", "d127", "2027-01-07 09:00", "daily")]
    public void ReadsWhatRepeats(string said, string code, string at, string text) { var w = SpokenWhen.Read(said, _clock.Now); Assert.Equal((code, at, text), (w.Every?.Code, w.At?.ToString("yyyy-MM-dd HH:mm"), w.Text)); }

    [Theory]
    [InlineData("lembra que a reunião é às três", "memory.save")] [InlineData("anota que a entrega é dia dez", "memory.save")] [InlineData("coloca aprovação antes do envio", "diagram.edit")] [InlineData("a tarefa dois leva dez dias", "diagram.edit")] [InlineData("que horas são", "clock.now")] [InlineData("cancela", "session.end")] [InlineData("abaixa o volume para dez", "volume.set")]
    [InlineData("o cronograma começa dia dez de janeiro", "diagram.edit")] [InlineData("isso me lembra uma música", null)] [InlineData("não posso esquecer do cliente", null)] [InlineData("que horas mesmo você vai me avisar do bolo", "reminder.list")] [InlineData("que horas começa o jogo", null)] [InlineData("que dia é a entrega", null)] [InlineData("que dia é hoje", "clock.now")] [InlineData("me diz que horas são agora", "clock.now")] [InlineData("que dia da semana é hoje", "clock.now")] [InlineData("tem alguma coisa marcada para você me avisar hoje", "reminder.list")] [InlineData("a gente combinou que a entrega é dia dez de março", "memory.suggest")] [InlineData("me avisa quando terminar", null)] [InlineData("me lembra o que a gente decidiu", null)] [InlineData("adiciona um passo no fluxo", "diagram.change")]
    public void LeavesOtherRequestsAlone(string said, string? tool) => Assert.Equal(tool, new IntentRouter().Interpret(said, "pt")?.Tool);

    [Fact]
    public async Task AsksForWhatIsMissingAndUnderstandsTheAnswer()
    {
        Assert.Equal("Para quando?", (await Say("me lembra de ligar para a Ana")).Speech); Assert.Empty(_book.All); Assert.Equal("A que horas?", (await Say("amanhã")).Speech); Assert.Equal("Marcado amanhã às nove e meia da manhã: ligar para a Ana.", (await Say("às nove e meia")).Speech);
        Assert.True((await Say("às dez")).AskMind);                                       // ninguém perguntou nada
        Assert.Equal("Esse horário já passou. Me diga outro.", (await Say("me lembra hoje às 8 da manhã de ligar para o Bruno")).Speech); Assert.Equal("Marcado hoje às cinco da tarde: ligar para o Bruno.", (await Say("às cinco")).Speech);
        Assert.True((await Say("me lembra disso amanhã às dez")).AskMind); Assert.False((await Say("me lembra a cada duas horas de beber água")).Ok); Assert.False((await Say("me lembra de dez em dez minutos de levantar")).Ok); Assert.False((await Say("me lembra todo dia às nove e às dezoito de bater o ponto")).Ok); Assert.False((await Say("me lembra às três da senha 4111 1111 1111 1111")).Ok); Assert.Equal(2, _book.All.Count);
    }

    [Fact]
    public async Task TheBrainChoosesTheSubjectButNeverTheTime()
    {
        var call = new ToolCall("reminder.add", new Dictionary<string, object> { ["text"] = "ligar para o João às oito da noite" }) { Said = "ele pediu para eu ligar às três", Origin = CallOrigin.LanguageModel };
        Assert.Equal("Marcado hoje às três da tarde: ligar para o João.", (await _tools.RunAsync(call, "pt", (_, _) => Task.FromResult(true), default)).Speech);
    }

    [Fact]
    public async Task ListsMovesAndCancels()
    {
        Assert.Equal("Nenhum lembrete marcado.", (await Say("quais são meus lembretes")).Speech); _alone = false;
        Assert.Equal("Marcado todo dia útil às nove da manhã, a partir de amanhã: daily. Preciso estar aberta na hora.", (await Say("me lembra da daily todo dia útil às nove")).Speech); Assert.Equal("Marcado hoje às três da tarde: ligar para o João.", (await Say("me lembra de ligar para o João às três")).Speech); _alone = true;
        Assert.Equal("Marcado daqui a 10 minutos: tirar o bolo.", (await Say("me lembra de tirar o bolo daqui a dez minutos")).Speech); Assert.Equal("São 3 lembretes. O próximo é hoje às dez e 10 da manhã, tirar o bolo.", (await Say("quais são meus lembretes")).Speech);
        Assert.Equal("Mudei: todo dia útil às dez da manhã, daily.", (await Say("muda o lembrete da daily para as dez")).Speech); Assert.Equal("Mudei: hoje às quatro da tarde, ligar para o João.", (await Say("passa o lembrete das três para as quatro")).Speech);
        var unsure = await Say("cancela o lembrete"); Assert.False(unsure.Ok); Assert.Equal(3, _book.All.Count); Assert.NotNull(unsure.Panel);
        Assert.StartsWith("Cancelado", (await Say("cancela o lembrete do João")).Speech); Assert.StartsWith("Cancelado", (await Say("cancela o primeiro lembrete")).Speech); Assert.Equal("daily", _book.All.Single().Text);
        await Say("cancela todos os lembretes", yes: false); Assert.Single(_book.All); await Say("cancela todos os lembretes"); Assert.Empty(_book.All);
    }

    [Fact]
    public async Task RingsOnceRepeatsAndTellsWhenItIsLate()
    {
        await Say("me lembra da daily todo dia útil às onze"); await Say("me lembra de ligar para o João às onze"); Assert.Null(_book.Take()); _clock.Now = new(2027, 1, 6, 11, 0, 1);
        Assert.Equal("Você tem 2 lembretes. Daily. Ligar para o João.", _book.Take()!.Speech); Assert.Null(_book.Take()); Assert.Equal(new(2027, 1, 7, 11, 0, 0), _book.All.Single().At); Assert.Single(_toasts);
        // Quinta e sexta com o computador desligado, e a segunda é o próximo dia útil.
        _clock.Now = new(2027, 1, 8, 14, 0, 0); Assert.Equal("Lembrete atrasado: daily, que era quinta-feira, 7 de janeiro, às onze da manhã.".Replace("quinta-feira, ", ""), _book.Take()!.Speech); Assert.Equal(new(2027, 1, 11, 11, 0, 0), _book.All.Single().At);
        Assert.Equal("Aviso de novo daqui a 10 minutos.", (await Say("adia")).Speech); Assert.Equal(new(2027, 1, 8, 14, 10, 0), _book.All[0].At); Assert.True((await Say("adia")).AskMind);
        _clock.Now = new(2027, 1, 8, 14, 10, 0); _book.Take(); Assert.Equal("Aviso de novo daqui a 30 minutos.", (await Say("adia meia hora")).Speech); _clock.Now = new(2027, 1, 8, 14, 40, 0); _book.Take(); Assert.Equal("Aviso de novo hoje às quatro da tarde.", (await Say("adia para as quatro")).Speech);
        Assert.Equal("Marcado daqui a 90 segundos.", (await Say("bota um timer de 90 segundos")).Speech); Assert.Equal("acabou a contagem de 90 segundos", _book.All[0].Text); Assert.Equal(new(2027, 1, 8, 14, 41, 30), _book.All[0].At);
    }

    [Fact]
    public void SurvivesClosingTheProgram()
    {
        var file = Path.Combine(Path.GetTempPath(), $"aura-lembretes-{Guid.NewGuid():N}.db");
        try
        {
            using (var a = new AuraDatabase(file)) { a.AddReminder("daily", new(2027, 1, 7, 9, 0, 0), new(Workdays: true), "pt"); a.AddReminder("sigiloso", new(2027, 1, 7, 9, 0, 0), null, "pt"); a.DeleteReminder(2); }
            using (var b = new AuraDatabase(file)) Assert.Equal(new Reminder(1, "daily", new(2027, 1, 7, 9, 0, 0), new(Workdays: true), "pt"), b.Reminders.Single());
            Assert.DoesNotContain("sigiloso", System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(file)));
        }
        finally { foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(file) + "*")) File.Delete(f); }
    }

    [Fact]
    public async Task WaitsWithoutMissingWhatIsAddedLater()
    {
        using var db = new AuraDatabase(":memory:"); var book = new ReminderBook(db, TimeProvider.System); using var stop = new CancellationTokenSource(); var due = book.DueAsync(stop.Token); await Task.Delay(50); Assert.False(due.IsCompleted);
        book.Add("longe", DateTime.Now.AddDays(1), null, "pt"); book.Add("perto", DateTime.Now.AddMilliseconds(1200), null, "pt"); await due.WaitAsync(TimeSpan.FromSeconds(10)); Assert.Equal("Lembrete: perto.", book.Take()!.Speech);
        var next = book.DueAsync(stop.Token); await stop.CancelAsync(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next);
    }

    [Fact]
    public void ShortMonthsUseTheirLastDay() { Assert.Equal(new(2027, 2, 28, 9, 0, 0), new Repeat(MonthDay: 31).Next(TimeSpan.FromHours(9), new(2027, 2, 1))); Assert.Equal(new(2027, 3, 29, 9, 0, 0), new Repeat(Workdays: true).Next(TimeSpan.FromHours(9), new(2027, 3, 25, 10, 0, 0))); }
}
