using System.Net;
using Aura.Core.Calendars;
using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Tests;

public sealed class CalendarTests : IDisposable
{
    /// <summary>Segunda-feira, 28 de dezembro de 2026, 8h50 em Brasília.</summary>
    private sealed class Clock : TimeProvider { public DateTime Local = new(2026, 12, 28, 8, 50, 0); public override DateTimeOffset GetUtcNow() => new(Local.AddHours(3), TimeSpan.Zero); public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone("Brasília", TimeSpan.FromHours(-3), null, null); }
    private sealed class Net : HttpMessageHandler
    {
        public readonly Dictionary<string, Func<HttpResponseMessage>> Answers = []; public readonly List<string> Seen = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) { Seen.Add(request.RequestUri!.Host); return Task.FromResult(Answers.TryGetValue(request.RequestUri.Host, out var a) ? a() : new(HttpStatusCode.NotFound)); }
    }
    private sealed class Opener : IOpener { public Uri? Page; public void OpenFile(string path) { } public void OpenFolder(string path) { } public void Reveal(string path) { } public void OpenSettings(string page) { } public void OpenPage(Uri page) => Page = page; }

    private const string Google = "https://calendar.google.com/calendar/ical/eu%40example.com/private-abc/basic.ics", Outlook = "https://outlook.live.com/owa/calendar/aaa/bbb/cid-1/calendar.ics", Teams = "https://teams.microsoft.com/l/meetup-join/19%3ameeting_x/0?context=1";
    private readonly Clock _clock = new(); private readonly Net _net = new(); private readonly Opener _opener = new(); private readonly AuraDatabase _db = new(":memory:"); private readonly CalendarReader _reader; private readonly List<CalendarAccount> _accounts = []; private readonly ToolExecutor _executor; private int _windows;
    public CalendarTests()
    {
        _reader = new(_net, _clock); _executor = new([.. new CalendarTools(_reader, () => [.. _accounts.Select(_reader.Of)], _opener, () => _windows++, s => _accounts.RemoveAll(a => a.Service == s), _clock).Create()], new PermissionPolicy(), _db);
    }
    public void Dispose() { _reader.Dispose(); _db.Dispose(); }

    private void Has(string address, params string[] events) { var a = CalendarAccount.Of(address)!; _accounts.Add(a); _net.Answers[a.Address.Host] = () => new(HttpStatusCode.OK) { Content = new StringContent("BEGIN:VCALENDAR\r\nVERSION:2.0\r\n" + string.Concat(events) + "END:VCALENDAR\r\n") }; }
    private static string Event(string title, string start, string end, string more = "", string uid = "") => $"BEGIN:VEVENT\r\nUID:{(uid.Length > 0 ? uid : title)}\r\nDTSTART;TZID=E. South America Standard Time:{start}\r\nDTEND;TZID=E. South America Standard Time:{end}\r\nSUMMARY:{title}\r\n{more}END:VEVENT\r\n";
    private async Task<ToolResult> Say(string said, bool yes = false) { var call = new IntentRouter().Interpret(said, "pt"); Assert.NotNull(call); return await _executor.RunAsync(call with { Said = said }, "pt", (_, _) => Task.FromResult(yes), default); }
    private Task<ToolResult> Show(string day) => _executor.RunAsync(new("calendar.show", new Dictionary<string, object> { ["day"] = day }), "pt", (_, _) => Task.FromResult(false), default);

    [Theory]
    [InlineData("qual é a minha agenda de hoje", "calendar.show", "today")] [InlineData("como está minha agenda", "calendar.show", "today")] [InlineData("quais reuniões eu tenho amanhã", "calendar.show", "tomorrow")]
    [InlineData("mostra a agenda da semana", "calendar.show", "week")] [InlineData("tenho reunião na quinta-feira", "calendar.show", "thursday")] [InlineData("qual é a próxima reunião", "calendar.show", "next")] [InlineData("que horas é a minha próxima reunião", "calendar.show", "next")]
    [InlineData("entra na reunião", "calendar.join", null)] [InlineData("abre a reunião do teams", "calendar.join", null)] [InlineData("conecta a minha agenda", "calendar.connect", null)] [InlineData("conecta com a agenda do google", "calendar.connect", null)] [InlineData("vincula minha agenda do outlook", "calendar.connect", null)]
    [InlineData("o que eu tenho hoje", "day.brief", "today")]
    public void KnowsTheClearPhrases(string said, string tool, string? day) { var call = new IntentRouter().Interpret(said, "pt"); Assert.Equal(tool, call?.Tool); if (day is not null) Assert.Equal(day, call!.Arguments["day"]); }

    [Theory]
    [InlineData("vale a pena fazer reunião todo dia")] [InlineData("como conduzir uma reunião difícil")] [InlineData("abre o Spotify")] [InlineData("qual é a próxima etapa do projeto")]
    public void LeavesTheRestAlone(string said) => Assert.False(new IntentRouter().Interpret(said, "pt")?.Tool.StartsWith("calendar.", StringComparison.Ordinal) ?? false);

    [Theory]
    [InlineData(Google, "google")] [InlineData(Outlook, "outlook")] [InlineData("webcal://outlook.live.com/owa/calendar/aaa/bbb/cid-1/calendar.ics", "outlook")] [InlineData("  " + Google + " ", "google")]
    [InlineData("http://calendar.google.com/calendar/ical/x/basic.ics", null)] [InlineData("https://exemplo.com/calendar/x.ics", null)] [InlineData("https://calendar.google.com.exemplo.com/calendar/x.ics", null)] [InlineData("https://calendar.google.com/calendar/u/0/r", null)] [InlineData("https://a:b@calendar.google.com/calendar/x.ics", null)] [InlineData("", null)]
    public void OnlyTakesACalendarAddress(string pasted, string? service) => Assert.Equal(service, CalendarAccount.Of(pasted)?.Service);

    [Fact]
    public async Task ReadsRepeatsMovesAndCancels()
    {
        Has(Google, Event("Daily", "20261221T093000", "20261221T094500", "RRULE:FREQ=WEEKLY;BYDAY=MO,TU,WE\r\nEXDATE;TZID=E. South America Standard Time:20261229T093000\r\n", "d"), Event("Daily", "20261230T150000", "20261230T151500", "RECURRENCE-ID;TZID=E. South America Standard Time:20261230T093000\r\n", "d"),
            Event("Cancelada", "20261228T110000", "20261228T120000", "STATUS:CANCELLED\r\n"), "BEGIN:VEVENT\r\nUID:f\r\nDTSTART;VALUE=DATE:20261220\r\nDTEND;VALUE=DATE:20270103\r\nSUMMARY:Férias da Marina\r\nEND:VEVENT\r\n", "BEGIN:VEVENT\r\nUID:z\r\nDTSTART:20261228T200000Z\r\nDTEND:20261228T210000Z\r\nSUMMARY:Review\r\nEND:VEVENT\r\n");
        var r = await Show("today"); Assert.Contains("2 compromissos para hoje", r.Speech); Assert.Contains("O dia todo: Férias da Marina.", r.Speech); Assert.Contains("O primeiro é Daily, às 9 e 30.", r.Speech); Assert.DoesNotContain("Cancelada", r.Notes!);
        Assert.Contains("17:00 às 18:00 Review", r.Notes!); Assert.Contains("Livre das 9h às 18h: 09:00 às 09:30, 09:45 às 17:00.", r.Notes!); Assert.IsType<AgendaBlock>(r.Panel!.Blocks[0]);
        Assert.DoesNotContain("Daily", (await Show("tomorrow")).Speech); Assert.Contains("Daily, às 15 horas", (await Show("wednesday")).Speech); Assert.Contains("segunda-feira", (await Show("monday")).Speech);
        Assert.Single(_net.Seen);                                                                  // a segunda pergunta usa o que já foi lido
    }

    [Fact]
    public async Task WarnsAboutAClashAndCountsTheSameInviteOnce()
    {
        Has(Google, Event("Planning", "20261228T100000", "20261228T113000"), Event("Cliente", "20261228T110000", "20261228T120000")); Has(Outlook, Event("Planning", "20261228T100000", "20261228T113000"));
        var r = await Say("como está minha agenda"); Assert.Contains("2 compromissos", r.Speech); Assert.Contains("Planning e Cliente batem de horário", r.Speech);
    }

    [Fact]
    public async Task JoinsTheMeetingThatIsStarting()
    {
        Has(Outlook, Event("Longa", "20261228T080000", "20261228T100000", "LOCATION:https://zoom.us/j/1\r\n"), Event("Daily", "20261228T090000", "20261228T091500", $"DESCRIPTION:Entre aqui <{Teams}>\\nou por telefone\r\n"));
        Assert.Contains("em 10 minutos", (await Say("qual é a próxima reunião")).Speech); var r = await Say("entra na reunião"); Assert.True(r.Ok); Assert.Equal("Abrindo Daily.", r.Speech); Assert.Equal(new Uri(Teams), _opener.Page);
    }

    [Fact]
    public async Task NeverOpensAnUnknownAddress()
    {
        Has(Google, Event("Golpe", "20261228T090000", "20261228T100000", "LOCATION:https://teams.microsoft.com.exemplo.net/entrar\r\nDESCRIPTION:https://exemplo.com/zoom.us\r\n")); var r = await Say("entra na reunião"); Assert.False(r.Ok); Assert.Null(_opener.Page); Assert.Contains("não tem endereço", r.Speech);
    }

    [Fact]
    public async Task OneCalendarDownDoesNotHideTheOther()
    {
        Has(Google, Event("Daily", "20261228T093000", "20261228T094500")); _accounts.Add(CalendarAccount.Of(Outlook)!); var r = await Show("today"); Assert.True(r.Ok); Assert.Contains("Daily", r.Speech); Assert.Contains("Não consegui abrir a agenda do Outlook", r.Speech);
        _accounts.RemoveAt(0); r = await Show("today"); Assert.False(r.Ok); Assert.Contains("não vale mais", r.Speech);
    }

    [Fact]
    public async Task DoesNotFollowTheSecretElsewhere()
    {
        Has(Google); _net.Answers["calendar.google.com"] = () => new(HttpStatusCode.Found) { Headers = { Location = new("https://exemplo.com/calendar/basic.ics") } }; Assert.False((await Show("today")).Ok); Assert.DoesNotContain("exemplo.com", _net.Seen);
    }

    [Fact]
    public async Task ConnectsByWindowAndOnlyDisconnectsAfterYes()
    {
        Assert.Contains("conecta a minha agenda", (await Say("qual é a minha agenda")).Speech); await Say("conecta a minha agenda"); Assert.Equal(1, _windows);
        Has(Google); await Say("desconecta a agenda do google"); Assert.Single(_accounts); await Say("desconecta a agenda do google", yes: true); Assert.Empty(_accounts);
    }
}
