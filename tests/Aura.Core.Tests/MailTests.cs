using System.Net;
using System.Text;
using System.Text.Json;
using Aura.Core.Calendars;
using Aura.Core.Desktop;
using Aura.Core.Intents;
using Aura.Core.Mail;
using Aura.Core.Storage;
using Aura.Core.Tools;
using Aura.Core.Work;
using Reading = Aura.Core.Documents.Reading;

namespace Aura.Core.Tests;

public sealed class MailTests : IDisposable
{
    /// <summary>Segunda-feira, 28 de dezembro de 2026, 10h em Brasília.</summary>
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 12, 28, 13, 0, 0, TimeSpan.Zero); public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone("Brasília", TimeSpan.FromHours(-3), null, null); }
    private sealed class Net : HttpMessageHandler
    {
        public readonly List<(HttpMethod Method, Uri Address, string? Key, string Body)> Seen = []; public Func<Uri, string, (HttpStatusCode, string)> Answer = (_, _) => (HttpStatusCode.NotFound, "{}");
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken cancellationToken)
        {
            var body = r.Content is null ? "" : await r.Content.ReadAsStringAsync(cancellationToken); lock (Seen) Seen.Add((r.Method, r.RequestUri!, r.Headers.Authorization?.Parameter, body)); var (code, text) = Answer(r.RequestUri!, body); return new(code) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
        }
    }
    private sealed class Opener : IOpener { public Uri? Page; public void OpenFile(string path) { } public void OpenFolder(string path) { } public void Reveal(string path) { } public void OpenSettings(string page) { } public void OpenPage(Uri page) => Page = page; }

    private const string Client = "11111111-1111-1111-1111-111111111111", Tenant = "22222222-2222-2222-2222-222222222222";
    private readonly Clock _clock = new(); private readonly Net _net = new(); private readonly Opener _opener = new(); private readonly AuraDatabase _db = new(":memory:"); private readonly MicrosoftSignIn _door; private readonly MicrosoftAccount _account; private readonly ToolExecutor _executor; private readonly Choices _choices; private MicrosoftKey? _key = new(Client, Tenant, "Eu", true, "velha"); private Reading? _studied; private int _tokens;
    public MailTests()
    {
        _door = new(_net); _account = new(_net, _door, () => _key, k => _key = k, _clock); _choices = new(_clock); _net.Answer = Microsoft;
        _executor = new([.. new MailTools([_account], _account, (_, r) => { _studied = r; return new(true, "lido") { Reading = r }; }, _opener, _choices, [new("microsoft", () => { }, () => { _key = null; _account.Forget(); }, () => _account.Connected), new("gmail", () => { }, () => { }, () => false)], _clock).Create(), .. DesktopTools.Programs(null!, _choices)], new PermissionPolicy(), _db);
    }
    public void Dispose() { _account.Dispose(); _door.Dispose(); _db.Dispose(); }

    private static string Letter(string id, string subject, string who, string at, string preview = "Olá") => $$$"""{"id":"{{{id}}}","subject":"{{{subject}}}","from":{"emailAddress":{"name":"{{{who}}}","address":"{{{who.ToLowerInvariant()}}}@example.com"}},"receivedDateTime":"{{{at}}}","isRead":false,"importance":"normal","bodyPreview":"{{{preview}}}","webLink":"https://outlook.office365.com/owa/?ItemID={{{id}}}"}""";
    private (HttpStatusCode, string) Microsoft(Uri u, string body)
    {
        if (u.Host == MicrosoftSignIn.Host) { _tokens++; return (HttpStatusCode.OK, """{"access_token":"passe","refresh_token":"nova","expires_in":3600}"""); }
        var path = Uri.UnescapeDataString(u.PathAndQuery); return (HttpStatusCode.OK, path switch
        {
            _ when path.Contains("unreadItemCount") => """{"unreadItemCount":12}""",
            _ when path.Contains("/messages/a%2Fb==") || path.Contains("/messages/a/b==") => """{"body":{"contentType":"text","content":"Preciso do orçamento até sexta.\r\nA senha do portal é: abc12345\r\n\r\n\r\n\r\nAna\r\n________________________________\r\nDe: Outro\r\nConversa antiga"}}""",
            _ when path.Contains("/chats/") => """{"value":[{"createdDateTime":"2026-12-28T12:30:00Z","from":{"user":{"id":"u2","displayName":"Marina"}},"body":{"contentType":"html","content":"<p>A <b>release</b> sai hoje?</p>"}},{"createdDateTime":"2026-12-28T12:20:00Z","from":{"user":{"id":"eu","displayName":"Eu"}},"body":{"content":"Bom dia"}},{"createdDateTime":"2026-12-28T12:00:00Z","from":null,"body":{"content":"<systemEventMessage/>"}}]}""",
            _ when path.Contains("/me/chats") => """{"value":[{"id":"19:x@thread.v2","topic":"Time do Portal","webUrl":"https://teams.microsoft.com/l/chat/1","members":[{"userId":"eu","displayName":"Eu"},{"userId":"u2","displayName":"Marina"}],"lastMessagePreview":{"createdDateTime":"2026-12-28T12:40:00Z","from":{"user":{"id":"u3","displayName":"Caio"}},"body":{"content":"Subi a correção"}}},{"id":"19:y","topic":null,"members":[{"userId":"eu","displayName":"Eu"},{"userId":"u2","displayName":"Marina"}],"lastMessagePreview":{"createdDateTime":"2026-12-28T12:30:00Z","from":{"user":{"id":"u2","displayName":"Marina"}},"body":{"content":"A release sai hoje?"}}}]}""",
            _ when path.Contains("/me/calendarView") => """{"value":[{"subject":"Daily","start":{"dateTime":"2026-12-28T13:30:00.0000000"},"end":{"dateTime":"2026-12-28T13:45:00.0000000"},"isAllDay":false,"isCancelled":false,"onlineMeeting":{"joinUrl":"https://teams.microsoft.com/l/meetup-join/1"}},{"subject":"Recesso","start":{"dateTime":"2026-12-28T00:00:00.0000000"},"end":{"dateTime":"2026-12-29T00:00:00.0000000"},"isAllDay":true},{"subject":"Recusada","start":{"dateTime":"2026-12-28T15:00:00"},"end":{"dateTime":"2026-12-28T16:00:00"},"responseStatus":{"response":"declined"}}]}""",
            _ when path.Contains("/messages?") => $$"""{"value":[{{Letter("a/b==", "Orçamento", "Ana", "2026-12-28T12:00:00Z")}},{{Letter("c", "Código", "Banco", "2026-12-27T12:00:00Z", "sua senha é 482913")}}]}""",
            _ when path.Contains("/me?") => """{"id":"eu","displayName":"Pessoa de Teste"}""",
            _ => "{}",
        });
    }
    private async Task<ToolResult> Say(string said, bool yes = false) { var call = new IntentRouter().Interpret(said, "pt"); Assert.NotNull(call); return await Run(call with { Said = said }, yes); }
    private Task<ToolResult> Run(ToolCall call, bool yes = false) => _executor.RunAsync(call, "pt", (_, _) => Task.FromResult(yes), default);
    private static ToolCall Call(string tool, params (string, object)[] a) => new(tool, a.ToDictionary(x => x.Item1, x => x.Item2));

    [Theory]
    [InlineData("tenho e-mail novo", "mail.list")] [InlineData("tem algum e-mail importante", "mail.list")] [InlineData("mostra meus e-mails de hoje", "mail.list")] [InlineData("lê o segundo e-mail", "mail.read")] [InlineData("resume o primeiro e-mail", "mail.read")]
    [InlineData("tem mensagem no teams", "chat.show")] [InlineData("conecta o outlook", "microsoft.connect")] [InlineData("conecta a conta da empresa", "microsoft.connect")] [InlineData("vincula o teams", "microsoft.connect")] [InlineData("desconecta a conta da empresa", "microsoft.disconnect")]
    [InlineData("conecta o gmail", "gmail.connect")] [InlineData("conecta a aura com meu gmail", "gmail.connect")] [InlineData("desconecta o gmail", "gmail.disconnect")]
    [InlineData("abre o teams", "programs.open")] [InlineData("abre o outlook", "programs.open")] [InlineData("conecta a agenda do outlook", "calendar.connect")]
    public void KnowsTheClearPhrases(string said, string tool) => Assert.Equal(tool, new IntentRouter().Interpret(said, "pt")?.Tool);

    [Fact]
    public async Task ListsWithoutChangingAnything()
    {
        var r = await Say("tenho e-mail novo"); Assert.True(r.Ok); Assert.StartsWith("12 e-mails não lidos. De Ana: Orçamento.", r.Speech); Assert.DoesNotContain("482913", r.Notes!); Assert.Contains("09:00", r.Notes!);
        Assert.All(_net.Seen.Where(s => s.Address.Host == MicrosoftAccount.Host), s => { Assert.Equal(HttpMethod.Get, s.Method); Assert.Equal("passe", s.Key); }); Assert.Equal("nova", _key!.Refresh); Assert.Equal(1, _tokens);
        Assert.Contains("isRead eq false", Uri.UnescapeDataString(_net.Seen.First(s => s.Address.AbsolutePath.EndsWith("/messages", StringComparison.Ordinal)).Address.Query));
    }

    [Fact]
    public async Task ReadsOneAsADocumentWithoutTheOldThread()
    {
        await Say("tenho e-mail novo"); await Say("lê o primeiro e-mail"); Assert.Contains("Preciso do orçamento até sexta.", _studied!.Text); Assert.Contains("De: Ana <ana@example.com>", _studied.Text); Assert.DoesNotContain("Conversa antiga", _studied.Text);
        Assert.Contains(_net.Seen, s => s.Address.AbsoluteUri.Contains("/messages/a%2Fb%3D%3D?", StringComparison.Ordinal)); Assert.Contains("só tem 2", (await Say("lê o quinto e-mail")).Speech);
    }

    [Fact]
    public async Task WhatIsSaidNeverBecomesAQueryCommand()
    {
        await Run(Call("mail.list", ("from", "Ana\" OR from:chefe"), ("about", "orçamento & $top=999"))); var asked = Uri.UnescapeDataString(_net.Seen.First(s => s.Address.Query.Contains("search")).Address.Query);
        Assert.Contains("$search=\"from:Ana from chefe AND orçamento top 999\"", asked);
    }

    [Fact]
    public async Task ShowsTeamsChats()
    {
        var r = await Say("tem mensagem no teams"); Assert.Contains("Time do Portal: Subi a correção.", r.Speech); Assert.Contains("Marina: A release sai hoje?", r.Speech);
        await Run(Call("chat.show", ("who", "Marina"))); Assert.Contains("19%3Ay", _net.Seen[^1].Address.AbsoluteUri); Assert.EndsWith("você: Bom dia\n[28/12 09:30] Marina: A release sai hoje?", _studied!.Text);
        _key = _key! with { Chats = false }; Assert.False((await Say("tem mensagem no teams")).Ok);
    }

    [Fact]
    public async Task TheCompanyCalendarJoinsTheOthers()
    {
        var all = await _account.ReadAsync(new(2026, 12, 28), new(2026, 12, 29), default); Assert.Equal(["Daily", "Recesso"], all.Select(m => m.Title)); Assert.Equal(new DateTime(2026, 12, 28, 10, 30, 0), all[0].Start); Assert.NotNull(all[0].Join); Assert.True(all[1].AllDay); Assert.Equal(new DateTime(2026, 12, 28), all[1].Start);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "O TI precisa aprovar")] [InlineData(HttpStatusCode.Unauthorized, "entrar de novo")] [InlineData(HttpStatusCode.TooManyRequests, "esperar um pouco")] [InlineData(HttpStatusCode.BadGateway, "não respondeu")]
    public async Task ExplainsWhatWentWrong(HttpStatusCode code, string says) { _net.Answer = (u, b) => u.Host == MicrosoftSignIn.Host ? Microsoft(u, b) : (code, "{}"); var r = await Say("tenho e-mail novo"); Assert.False(r.Ok); Assert.Contains(says, r.Speech); }

    [Fact]
    public async Task OnlyDisconnectsAfterYes() { await Say("desconecta a conta da empresa"); Assert.NotNull(_key); await Say("desconecta a conta da empresa", yes: true); Assert.Null(_key); Assert.Contains("Nenhum e-mail conectado", (await Say("tenho e-mail novo")).Speech); }

    private static Dictionary<string, string> Query(string s) => s.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));

    [Fact]
    public async Task SignsInOnTheOfficialPageAndIgnoresStrangers()
    {
        using var browser = new HttpClient(); Uri? page = null; var visit = Task.CompletedTask;
        var (access, key) = await _door.EnterAsync(Client, Tenant, false, u => { page = u; visit = Visit(Query(u.Query)); }, default); await visit;
        async Task Visit(Dictionary<string, string> q)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync($"{q["redirect_uri"]}?code=falso&state=outro")).StatusCode);
            Assert.Contains("Pode fechar", await browser.GetStringAsync($"{q["redirect_uri"]}?code=certo&state={q["state"]}"));
        }
        Assert.Equal("passe", access); Assert.Equal("nova", key.Refresh); Assert.Equal($"/{Tenant}/oauth2/v2.0/authorize", page!.AbsolutePath); Assert.Equal(MicrosoftSignIn.Host, page.Host); var asked = Query(page.Query); Assert.Equal("offline_access User.Read Mail.Read Calendars.Read", asked["scope"]);
        var sent = Query(_net.Seen.Single().Body); Assert.Equal("certo", sent["code"]); Assert.Equal(asked["code_challenge"], Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(Encoding.ASCII.GetBytes(sent["code_verifier"]))).TrimEnd('=').Replace('+', '-').Replace('/', '_'));
    }

    [Fact]
    public async Task TellsWhenTheCompanyMustApprove()
    {
        using var browser = new HttpClient(); var visit = Task.CompletedTask;
        var e = await Assert.ThrowsAsync<WorkException>(() => _door.EnterAsync(Client, Tenant, true, u => { var q = Query(u.Query); visit = browser.GetStringAsync($"{q["redirect_uri"]}?error=access_denied&error_description=AADSTS65004%3A%20empresa%20secreta&state={q["state"]}"); }, default)); await visit;
        Assert.Equal("aprovação AADSTS65004", e.Detail); Assert.Empty(_net.Seen); await Assert.ThrowsAsync<FormatException>(() => _door.EnterAsync("x", Tenant, true, _ => { }, default));
    }

    [Fact]
    public async Task NothingTodayLooksFurtherBack()
    {
        _net.Answer = (u, b) => { var q = Uri.UnescapeDataString(u.PathAndQuery); return q.Contains("$search") ? (HttpStatusCode.OK, $$"""{"value":[{{Letter("z", "Fatura", "Banco", "2026-12-20T12:00:00Z")}}]}""") : Microsoft(u, b); };
        var r = await Run(Call("mail.list", ("what", "today"), ("from", "banco"))); Assert.Equal("Hoje nenhum, mas achei outros. Um e-mail de banco. De Banco: Fatura.", r.Speech);
    }

    [Fact]
    public async Task SomeoneIsNotAName() { await Run(Call("mail.list", ("what", "unread"), ("from", "alguém"))); Assert.DoesNotContain(_net.Seen, s => s.Address.Query.Contains("search")); }

    private sealed class Pen(Letter? letter) : ILetterWriter { public LetterOrder? Order; public Task<Letter?> WriteAsync(LetterOrder o, CancellationToken c) { Order = o; return Task.FromResult(letter); } }
    private sealed class Board : Aura.Core.Documents.IClipboard { public string? Held; public string? Read() => Held; public void Write(string text) => Held = text; }
    private ToolExecutor Writing(Pen pen, Board board) => new([.. new MailTools([_account], _account, (_, r) => { _studied = r; return new(true, "lido") { Reading = r }; }, _opener, _choices, [], _clock, () => pen, board).Create()], new PermissionPolicy(), _db);
    private static Task<ToolResult> Do(ToolExecutor e, ToolCall call) => e.RunAsync(call, "pt", (_, _) => Task.FromResult(false), default);

    [Fact]
    public async Task WritesAReplyOnTheOfficialPageAndSendsNothing()
    {
        var pen = new Pen(new("", "Oi, Ana.\n\nMando até sexta.\n\nObrigado,")); var run = Writing(pen, new()); Assert.Contains("Responder qual", (await Do(run, Call("mail.write", ("reply", true)))).Speech); await Do(run, Call("mail.read", ("from", "Ana"))); var seen = _net.Seen.Count;
        var r = await Do(run, Call("mail.write", ("reply", true)) with { Said = "responde que mando até sexta" }); Assert.True(r.Ok); Assert.True(r.Private); Assert.Contains("sem enviar", r.Speech); Assert.Contains("Preciso do orçamento", pen.Order!.Answering!.Text); Assert.DoesNotContain("abc12345", pen.Order.Answering.Text);
        Assert.Equal("outlook.office.com", _opener.Page!.Host); var q = Query(_opener.Page.Query); Assert.Equal("ana@example.com", q["to"]); Assert.Equal("Re: Orçamento", q["subject"]); Assert.Equal("Oi, Ana.\r\n\r\nMando até sexta.\r\n\r\nObrigado,", q["body"]);
        Assert.Equal(seen, _net.Seen.Count); Assert.All(_net.Seen.Where(s => s.Address.Host == MicrosoftAccount.Host), s => Assert.Equal(HttpMethod.Get, s.Method));
    }

    [Fact]
    public async Task ANewMatterIsNotAReply()
    {
        var pen = new Pen(new("Reunião na quinta", "Oi, Ana.")); await Do(Writing(pen, new()), Call("mail.write", ("reply", true), ("to", "Ana"), ("position", 1d)) with { Said = "fala pra Ana por e-mail que a reunião mudou pra quinta" });
        Assert.Null(pen.Order!.Answering); var q = Query(_opener.Page!.Query); Assert.Equal("Reunião na quinta", q["subject"]); Assert.Equal("ana@example.com", q["to"]);
    }

    [Fact]
    public async Task ALongLetterGoesThroughTheClipboard()
    {
        var board = new Board(); var body = string.Concat(Enumerable.Repeat("Informação. ", 200)); var r = await Do(Writing(new(new("Ata", body)), board), Call("mail.write", ("to", "Ana")));
        Assert.Contains("é só colar", r.Speech); Assert.Equal(body, board.Held); Assert.Equal("", Query(_opener.Page!.Query)["body"]); Assert.True(_opener.Page.AbsoluteUri.Length <= Compose.Longest);
    }

    [Fact]
    public async Task AnUnknownRecipientIsLeftForThePerson()
    {
        _net.Answer = (u, b) => u.Host == MicrosoftSignIn.Host || u.Query.Contains("unreadItemCount") ? Microsoft(u, b) : (HttpStatusCode.OK, """{"value":[]}"""); var r = await Do(Writing(new(new("Oi", "Tudo bem?")), new()), Call("mail.write", ("to", "Zeca"))); Assert.Contains("Falta pôr o endereço", r.Speech); Assert.Equal("", Query(_opener.Page!.Query)["to"]);
        Assert.False((await Do(Writing(new(null), new()), Call("mail.write", ("to", "Zeca")))).Ok);
    }

    private sealed class Broken : IMailbox { public string Name => "Gmail"; public bool Connected => true; public Task<(int Unread, IReadOnlyList<MailItem> Items)> ListAsync(MailQuery q, CancellationToken ct) => throw new WorkException(WorkTrouble.Offline); public Task<string> ReadAsync(MailItem i, CancellationToken ct) => throw new WorkException(WorkTrouble.Offline); }

    [Fact]
    public async Task OneBoxDownDoesNotHideTheOther()
    {
        var both = new ToolExecutor([.. new MailTools([_account, new Broken()], _account, (_, _) => null!, _opener, _choices, [], _clock).Create()], new PermissionPolicy(), _db); var r = await both.RunAsync(Call("mail.list"), "pt", (_, _) => Task.FromResult(false), default);
        Assert.True(r.Ok); Assert.Contains("De Ana", r.Speech); Assert.EndsWith("O Gmail não respondeu agora.", r.Speech);
    }

    [Fact]
    public void OnlyTakesAnAppPassword()
    {
        Assert.Equal(new GmailKey("ana@gmail.com", "abcdefghijklmnop"), GmailKey.Of(" Ana@gmail.com ", "abcd efgh ijkl mnop")); Assert.Throws<FormatException>(() => GmailKey.Of("ana@gmail.com", "MinhaSenha123!")); Assert.Throws<FormatException>(() => GmailKey.Of("ana", "abcdefghijklmnop"));
    }

    [Fact]
    public void HtmlKeepsItsLines() => Assert.Equal("Oi, Ana.\nSenha: abc12345\n\nAté sexta & bom trabalho", MailText.FromHtml("<head><title>x</title></head><style>p{}</style><p>Oi, <b>Ana</b>.</p><div>Senha: abc12345<br><br></div><script>alert('</p>')</script>Até sexta &amp; bom trabalho"));

    /// <summary>Contra um servidor de verdade (Dovecot) neste computador: AURA_IMAP=porta. Sem ele, não há o que provar aqui.</summary>
    [Fact]
    public async Task ReadsARealImapServerWithoutMarkingAsRead()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("AURA_IMAP"), out var port)) return; var key = new GmailKey("ana@gmail.com", "abcdefghijklmnop"); var box = new GmailBox(() => key, TimeProvider.System) { Server = ("localhost", port, true) }; await box.CheckAsync(key, default);
        for (var again = 0; again < 2; again++)
        {
            var (unread, items) = await box.ListAsync(new(Unread: true), default); Assert.Equal(2, unread); Assert.Equal(["Reunião de sexta", "Orçamento"], items.Select(i => i.Subject)); Assert.Equal("José Ação", items[1].From); Assert.All(items, i => Assert.True(i.Unread)); Assert.StartsWith("Segue o orçamento", items[1].Preview);
            Assert.Contains("Segue o orçamento", await box.ReadAsync(items[1], default)); var html = await box.ReadAsync(items[0], default); Assert.Contains("Confirma às 15h?", html); Assert.DoesNotContain("<", html); Assert.DoesNotContain("alert", html);
        }
        Assert.Equal("Orçamento", Assert.Single((await box.ListAsync(new(From: "José"), default)).Items).Subject); Assert.Equal("Reunião de sexta", Assert.Single((await box.ListAsync(new(About: "reunião"), default)).Items).Subject);
        Assert.Equal(WorkTrouble.Denied, (await Assert.ThrowsAsync<WorkException>(() => box.CheckAsync(key with { Password = "errada" }, default))).Trouble); Assert.Equal(WorkTrouble.Missing, (await Assert.ThrowsAsync<WorkException>(() => box.ReadAsync((new MailItem("1:9999", "", "", "", default, true, false, "", null)), default))).Trouble);
        Assert.Equal(WorkTrouble.Offline, (await Assert.ThrowsAsync<WorkException>(() => new GmailBox(() => key, TimeProvider.System) { Server = ("localhost", port, false) }.CheckAsync(key, default))).Trouble);
    }

    [Fact]
    public void NeverAsksToWrite() => Assert.DoesNotMatch("Write|Send", MicrosoftSignIn.Scopes(true));
}
