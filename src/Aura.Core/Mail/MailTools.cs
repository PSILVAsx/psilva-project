using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Documents;
using Aura.Core.Intents;
using Aura.Core.Storage;
using Aura.Core.Tools;
using Aura.Core.Work;
using Reading = Aura.Core.Documents.Reading;

namespace Aura.Core.Mail;

/// <summary>Uma conta que a pessoa liga e desliga por voz.</summary>
public sealed record MailAccount(string Service, Action Connect, Action Disconnect, Func<bool> Connected);

/// <summary>E-mails e conversas do Teams por voz. Nada é enviado nem apagado: uma mensagem escrita aqui abre pronta no navegador, e quem envia é a pessoa.</summary>
/// <param name="study">Entrega o texto ao cérebro como documento: ele responde sobre o que está escrito, e nada dali vira ação.</param>
public sealed partial class MailTools(IReadOnlyList<IMailbox> boxes, IChats chats, Func<ToolContext, Reading, ToolResult> study, IOpener opener, Choices choices, IReadOnlyList<MailAccount> accounts, TimeProvider clock, Func<ILetterWriter?>? writer = null, IClipboard? clipboard = null)
{
    private const int Shown = 8; private static readonly TimeSpan Keep = TimeSpan.FromMinutes(15); private static readonly string[] Hosts = [MicrosoftAccount.Host, MicrosoftSignIn.Host, GmailBox.Host];
    private readonly Lock _gate = new(); private (DateTimeOffset At, (IMailbox Box, MailItem Item)[] Items)? _last; private (DateTimeOffset At, IMailbox Box, MailItem Item, Reading Text)? _read;

    /// <summary>O cérebro só enxerga o que está ligado.</summary>
    public bool Offered(ToolDefinition d) => d.Name switch { "mail.list" or "mail.read" or "mail.write" => Mail, "chat.show" => Teams, _ when d.Name.EndsWith(".disconnect", StringComparison.Ordinal) && accounts.FirstOrDefault(a => d.Name == a.Service + ".disconnect") is { } a => a.Connected(), _ => true };
    public bool Mail => boxes.Any(b => b.Connected); public bool Teams => chats.Connected;

    public IEnumerable<ITool> Create()
    {
        ToolParameter From() => new("from", "quem mandou, só se a pessoa disser") { MaxLength = 80 }; ToolParameter About() => new("about", "assunto ou palavra, só se a pessoa disser") { MaxLength = 80 };
        yield return new DelegateTool(new("microsoft.connect", "conectar a conta da empresa na Microsoft: e-mails do Outlook, agenda e conversas do Teams; também quando pedem algo do Teams ou do e-mail do trabalho e não há outra ação para isso", Risk.Reversible), c =>
        { Connect("microsoft"); return new(true, c.Say("Abri uma janela para conectar a conta da empresa. Você entra pela página da Microsoft; eu não vejo a sua senha.", "I opened a window to connect your work account. You sign in on Microsoft's page; I never see your password.")); });
        yield return new ConfirmedTool(new("microsoft.disconnect", "desconectar a conta da empresa: Outlook e Teams", Risk.Sensitive), (c, _) => Task.FromResult(!Has("microsoft") ? Prepared.Done(new(true, c.Say("A conta da empresa já está desconectada.", "The work account is already disconnected.")))
            : Prepared.Ask(new(c.Say("Apago deste computador o acesso à conta da empresa? Nada muda nos seus e-mails.", "Delete access to the work account from this computer? Nothing changes in your mail."), _ => { Disconnect("microsoft"); return Task.FromResult(new ToolResult(true, c.Say("Conta da empresa desconectada.", "Work account disconnected."))); }))));
        yield return new DelegateTool(new("gmail.connect", "conectar o Gmail; também quando pedem para ver e-mails e não há outra ação para isso", Risk.Reversible), c =>
        { Connect("gmail"); return new(true, c.Say("Abri uma janela para conectar o Gmail. Os passos estão nela.", "I opened a window to connect Gmail. The steps are there.")); });
        yield return new ConfirmedTool(new("gmail.disconnect", "desconectar o Gmail", Risk.Sensitive), (c, _) => Task.FromResult(!Has("gmail") ? Prepared.Done(new(true, c.Say("O Gmail já está desconectado.", "Gmail is already disconnected.")))
            : Prepared.Ask(new(c.Say("Apago deste computador o acesso ao Gmail? Nada muda nos seus e-mails.", "Delete access to Gmail from this computer? Nothing changes in your mail."), _ => { Disconnect("gmail"); return Task.FromResult(new ToolResult(true, c.Say("Gmail desconectado. Para cancelar a chave de vez, apague a senha de app na sua conta do Google.", "Gmail disconnected. To cancel the key for good, delete the app password in your Google account."))); }))));

        yield return new DelegateTool(new("mail.list", "ver os e-mails da pessoa: os não lidos, os de hoje, os importantes, ou de alguém ou sobre um assunto", Risk.Network)
        { Parameters = [new("what", "quais") { Allowed = ["unread", "today", "important", "all"] }, From(), About()], Hosts = Hosts, Timeout = TimeSpan.FromSeconds(45) }, (c, ct) => Safe(c, ct, ListAsync));
        yield return new DelegateTool(new("mail.read", "abrir e ler um e-mail inteiro, para resumir, explicar ou dizer o que pedem", Risk.Network)
        { Parameters = [new("position", "posição na lista mostrada", ParameterKind.Number) { Min = 1, Max = 20 }, From(), About()], Hosts = Hosts, Timeout = TimeSpan.FromSeconds(45) }, (c, ct) => Safe(c, ct, ReadAsync));
        yield return new DelegateTool(new("mail.write", "escrever um e-mail ou a resposta de um e-mail e deixar aberto e preenchido, para a pessoa conferir e enviar; não envia", Risk.Network)
        { Parameters = [new("reply", "é resposta a um e-mail recebido", ParameterKind.Flag), new("to", "nome de quem vai receber, só se a pessoa disser") { MaxLength = 80 }, new("position", "posição na lista, se ela disse qual e-mail responder", ParameterKind.Number) { Min = 1, Max = 20 }], Hosts = Hosts, Timeout = TimeSpan.FromMinutes(3) }, (c, ct) => Safe(c, ct, WriteAsync));
        yield return new DelegateTool(new("chat.show", "ver as conversas do Teams: as mais recentes, ou o que foi dito com uma pessoa ou grupo", Risk.Network) { Parameters = [new("who", "pessoa ou grupo, só se for dito") { MaxLength = 80 }], Hosts = Hosts, Timeout = TimeSpan.FromSeconds(45) }, (c, ct) => Safe(c, ct, ChatAsync));
    }

    private void Connect(string service) => accounts.First(a => a.Service == service).Connect();
    private bool Has(string service) => accounts.First(a => a.Service == service).Connected();
    private void Disconnect(string service) { accounts.First(a => a.Service == service).Disconnect(); lock (_gate) (_last, _read) = (null, null); }

    private async Task<ToolResult> ListAsync(ToolContext c, CancellationToken ct)
    {
        if (!Mail) return Missing(c); string? from = Someone(c.Text("from")), about = c.Text("about"); var wider = ""; var what = c.Text("what") ?? (from is null && about is null ? "unread" : "all"); var today = clock.GetLocalNow().DateTime.Date;
        var (unread, all, lost) = await FetchAsync(new(what == "unread", what == "important", what == "today" ? today : null, from, about), ct);
        // "Chegou algo do banco?" virava "de hoje", e o de ontem sumia: sem nada, olha tudo de quem foi pedido e conta que não é de hoje.
        if (all.Length == 0 && lost is null && what != "all" && (from ?? about) is not null)
        {
            wider = what switch { "unread" => c.Say("Nenhum não lido, mas achei outros. ", "None unread, but I found others. "), "today" => c.Say("Hoje nenhum, mas achei outros. ", "None today, but I found others. "), _ => c.Say("Nenhum marcado como importante, mas achei outros. ", "None marked important, but I found others. ") };
            (unread, all, lost) = await FetchAsync(new(From: from, About: about), ct); if (all.Length > 0) what = "all"; else wider = "";
        }
        var sort = what switch { "unread" => c.Say("não lidos", "unread"), "today" => c.Say("de hoje", "from today"), "important" => c.Say("marcados como importantes", "marked important"), _ => "" };
        var of = (from is null ? "" : c.Say($" de {from}", $" from {from}")) + (about is null ? "" : c.Say($" sobre {about}", $" about {about}"));
        var gap = lost is null ? "" : c.Say($" O {lost} não respondeu agora.", $" {lost} didn't respond now."); if (all.Length == 0) return new(true, c.Say($"Nenhum e-mail{(sort.Length > 0 ? " " + sort.Replace("lidos", "lido").Replace("marcados", "marcado").Replace("importantes", "importante") : "")}{of}.", $"No {sort} e-mail{of}.") + gap);
        lock (_gate) _last = (clock.GetUtcNow(), all); choices.Offer([.. all.Select(m => new Choices.Item(m.Item.Subject, x => Open(x, m.Item)))]);
        var count = what == "unread" && of.Length == 0 ? unread : all.Length; var said = wider + c.Say($"{(count == 1 ? "Um e-mail" : $"{count} e-mails")} {(count == 1 ? sort.Replace("lidos", "lido").Replace("marcados", "marcado").Replace("importantes", "importante") : sort)}{of}".TrimEnd().Replace("  ", " ") + ". ", $"{count} {sort} {(count == 1 ? "e-mail" : "e-mails")}{of}. ")
            + string.Join(". ", all.Take(3).Select(m => c.Say($"De {m.Item.From}: {Title(c, m.Item)}", $"From {m.Item.From}: {Title(c, m.Item)}"))) + "." + (all.Length > 3 ? c.Say(" O resto está na tela.", " The rest is on screen.") : "") + gap;
        var notes = said + string.Concat(all.Select((m, i) => $"\n{i + 1}. De {m.Item.From}, {m.Item.At:dd/MM HH:mm}{(m.Item.Unread ? ", não lido" : "")}{(m.Item.Important ? ", importante" : "")}. Assunto: {Title(c, m.Item)}. {(Secrets.In(m.Item.Preview) ? "" : m.Item.Preview)}"));
        return new(true, said) { Private = true, Notes = notes.Length <= 3200 ? notes : notes[..3200], NotesFrom = c.Say("caixa de entrada da pessoa", "the person's inbox"), Panel = new("mail", c.Say("E-mails", "E-mail"), [new RowsBlock([.. all.Take(Shown).Select((m, i) => new Row($"{i + 1}. {Title(c, m.Item)}", When(c, m.Item.At, today), m.Item.From, m.Item.Important ? "warn" : null))])]) { Source = string.Join(", ", all.Select(m => m.Box.Name).Distinct()), Updated = clock.GetLocalNow().ToString("t", Lang.Culture(c.Language)) } };
    }

    private async Task<ToolResult> ReadAsync(ToolContext c, CancellationToken ct)
    {
        if (!Mail) return Missing(c); var (box, item, no) = await PickAsync(c, Someone(c.Text("from")), c.Text("about"), ct); if (no is not null) return no;
        return await OpenAsync(c, box!, item!, ct) is { } text ? study(c, text) : new(true, c.Say($"O e-mail de {item!.From}, {Title(c, item)}, não tem texto.", $"The e-mail from {item!.From}, {Title(c, item)}, has no text."));
    }

    /// <summary>Abre no navegador a mensagem escrita. O endereço vem da caixa de entrada, nunca do cérebro nem do texto recebido.</summary>
    private async Task<ToolResult> WriteAsync(ToolContext c, CancellationToken ct)
    {
        if (!Mail) return Missing(c); if (writer?.Invoke() is not { } pen) return new(false, c.Say("Para escrever eu preciso do meu cérebro local. Diga: baixa o cérebro.", "To write I need my local brain. Say: download the brain."));
        // "Fala pro fornecedor por e-mail que…" é mensagem nova, com assunto próprio.
        var to = Someone(c.Text("to")); var reply = (c.Flag("reply") || c.Number("position") is not null) && (to is null || c.Said.Length == 0 || Answering().IsMatch(c.Said)); IMailbox? box = null; MailItem? item = null; Reading? received = null;
        if (reply)
        {
            // "Responde esse e-mail": o último que ela leu. Com nome ou posição, o que foi dito.
            lock (_gate) if (_read is { } r && clock.GetUtcNow() - r.At < Keep && (to is null ? c.Number("position") is null : IntentRouter.Normalize(r.Item.From).Contains(IntentRouter.Normalize(to), StringComparison.Ordinal))) (box, item, received) = (r.Box, r.Item, r.Text);
            if (item is null) { if (to is null && c.Number("position") is null) return new(false, c.Say("Responder qual e-mail? Diga de quem é, ou peça para eu ler um primeiro.", "Reply to which e-mail? Tell me who it's from, or ask me to read one first.")); (box, item, var no) = await PickAsync(c, to, null, ct); if (no is not null) return no; received = await OpenAsync(c, box!, item!, ct); }
        }
        else if (to is not null && !to.Contains('@') && (await FetchAsync(new(From: to, Most: 1), ct)).Items is [var known, ..]) (box, item) = known;
        var letter = await pen.WriteAsync(new(c.Said, c.Language, item?.From ?? to, received), ct);
        if (letter is null) return new(false, c.Say("Não consegui escrever agora. Confira se o meu cérebro está baixado.", "I couldn't write it now. Check that my brain is downloaded."));
        if (reply) letter = letter with { Subject = item!.Subject.StartsWith("re:", StringComparison.OrdinalIgnoreCase) ? item.Subject : "Re: " + item.Subject }; else if (letter.Subject.Length == 0) letter = letter with { Subject = c.Say("Sem assunto", "No subject") };
        box ??= boxes.First(b => b.Connected); var address = item?.Address ?? (to?.Contains('@') == true ? to : ""); var (page, whole) = Compose.In(box.Name, address, letter);
        if (!whole) clipboard?.Write(letter.Body); opener.OpenPage(page);
        var who = item?.From ?? to; var speech = c.Say($"Escrevi {(reply ? "a resposta" : "o e-mail")}{(who is null ? "" : $" para {who}")} e abri no {box.Name}, sem enviar. ", $"I wrote the {(reply ? "reply" : "e-mail")}{(who is null ? "" : $" to {who}")} and opened it in {box.Name}, without sending. ")
            + (whole ? "" : c.Say("O texto é longo, então copiei: é só colar. ", "The text is long, so I copied it: just paste it. ")) + (address.Length == 0 ? c.Say("Falta pôr o endereço de quem recebe.", "You still need to add the recipient.") : c.Say("Confira e envie você.", "Check it and send it yourself."));
        return new(true, speech) { Private = true, Recall = speech + "\n" + letter.Body, Panel = new("letter", letter.Subject, [new TextBlock(letter.Body)]) { Source = address } };
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\b(?:respond|resposta|retorn|repl|answer|respuesta)", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)] private static partial System.Text.RegularExpressions.Regex Answering();

    private async Task<(IMailbox? Box, MailItem? Item, ToolResult? No)> PickAsync(ToolContext c, string? from, string? about, CancellationToken ct)
    {
        (IMailbox Box, MailItem Item)[] list; lock (_gate) list = _last is { } l && clock.GetUtcNow() - l.At < Keep ? l.Items : [];
        if (c.Number("position") is { } n && from is null && about is null && list.Length > 0 && n > list.Length) return (null, null, new(false, c.Say($"A lista só tem {list.Length}.", $"The list only has {list.Length}.")));
        if (from is not null || about is not null || list.Length == 0) { list = (await FetchAsync(new(From: from, About: about), ct)).Items; if (list.Length == 0) return (null, null, new(false, c.Say("Não achei esse e-mail.", "I couldn't find that e-mail."))); }
        var (box, item) = list[Math.Min((int)(c.Number("position") ?? 1), list.Length) - 1]; return (box, item, null);
    }

    /// <returns>O e-mail como documento, ou nulo se não tem texto.</returns>
    private async Task<Reading?> OpenAsync(ToolContext c, IMailbox box, MailItem item, CancellationToken ct)
    {
        string body; try { body = Clean(await box.ReadAsync(item, ct)); } catch (WorkException e) { throw new BoxException(box, e); }
        var text = $"De: {item.From} <{item.Address}>\nData: {item.At:dd/MM/yyyy HH:mm}\nAssunto: {item.Subject}\n\n{body}"; if (body.Length == 0) return null;
        var whole = text.Length <= DocumentReader.MostLetters; var reading = new Reading(c.Say($"o e-mail de {item.From}, {Title(c, item)}", $"the e-mail from {item.From}, {Title(c, item)}"), whole ? text : text[..DocumentReader.MostLetters], whole) { Private = true };
        reading = reading with { Text = string.Join('\n', reading.Text.Split('\n').Where(l => !Secrets.In(l))) }; lock (_gate) _read = (clock.GetUtcNow(), box, item, reading); return reading;
    }

    private async Task<ToolResult> ChatAsync(ToolContext c, CancellationToken ct)
    {
        if (!Teams) return new(false, c.Say("As conversas do Teams não estão conectadas. Diga: conecta o Teams.", "Teams chats aren't connected. Say: connect Teams.")); var today = clock.GetLocalNow().DateTime.Date; var all = await chats.ListAsync(ct);
        if (c.Text("who") is { } who)
        {
            // Quem fala a dois vem antes do grupo em que a pessoa também está.
            var ranked = NameMatcher.Rank(who, all, x => x.With); var near = ranked.Count > 0 ? ranked[0].Item : all.Where(x => IntentRouter.Normalize(x.With).Contains(IntentRouter.Normalize(who), StringComparison.Ordinal)).OrderBy(x => x.With.Length).FirstOrDefault();
            if (near is null) return new(false, c.Say($"Não achei conversa recente com {who} no Teams.", $"I found no recent Teams chat with {who}.")); var lines = await chats.ReadAsync(near, ct);
            return lines.Count == 0 ? new(true, c.Say($"A conversa com {near.With} não tem texto recente.", $"The chat with {near.With} has no recent text.")) : study(c, new(c.Say($"a conversa do Teams com {near.With}", $"the Teams chat with {near.With}"), string.Join('\n', lines.Select(l => $"[{l.At:dd/MM HH:mm}] {l.Who}: {l.Text}"))) { Private = true });
        }
        var talk = all.Where(x => x.Last is not null).Take(Shown).ToArray(); if (talk.Length == 0) return new(true, c.Say("Nenhuma conversa recente no Teams.", "No recent Teams chats."));
        choices.Offer([.. talk.Select(x => new Choices.Item(x.With, y => Page(y, x.Link)))]); string Cut(string s, int most) => s.Length <= most ? s : s[..most].TrimEnd() + "…"; string Text(Chat x) => Secrets.In(x.Last!.Text) ? c.Say("mensagem com senha ou código", "message with a password or code") : x.Last.Text;
        var said = c.Say("As últimas do Teams. ", "Latest on Teams. ") + string.Join(" ", talk.Take(3).Select(x => $"{x.With}: {Cut(Text(x), 90).TrimEnd('.', '…')}."));
        return new(true, said) { Private = true, Notes = said + string.Concat(talk.Select(x => $"\n- {x.With}, {x.Last!.At:dd/MM HH:mm}, {x.Last.Who}: {Cut(Text(x), 300)}")), NotesFrom = "Teams", Panel = new("teams", "Teams", [new RowsBlock([.. talk.Select((x, i) => new Row($"{i + 1}. {x.With}", When(c, x.Last!.At, today), $"{x.Last.Who}: {Cut(Text(x), 110)}"))])]) };
    }

    private sealed class BoxException(IMailbox box, WorkException why) : Exception(why.Message, why) { public IMailbox Box => box; public WorkException Why => why; }

    private async Task<(int Unread, (IMailbox Box, MailItem Item)[] Items, string? Lost)> FetchAsync(MailQuery q, CancellationToken ct)
    {
        // Uma caixa fora do ar não esconde a outra.
        var parts = await Task.WhenAll(boxes.Where(b => b.Connected).Select(async b => { try { return (Box: b, Read: await b.ListAsync(q, ct), Why: (WorkException?)null); } catch (WorkException e) { return (b, (0, []), e); } }));
        if (parts.All(p => p.Why is not null)) throw new BoxException(parts[0].Box, parts[0].Why!);
        return (parts.Sum(p => p.Read.Unread), [.. parts.SelectMany(p => p.Read.Items.Select(i => (p.Box, i))).OrderByDescending(m => m.i.At).Take(q.Most)], parts.FirstOrDefault(p => p.Why is not null).Box?.Name);
    }

    private async Task<ToolResult> Safe(ToolContext c, CancellationToken ct, Func<ToolContext, CancellationToken, Task<ToolResult>> run)
    {
        try { return await run(c, ct); }
        catch (BoxException e) when (e.Box is GmailBox) { return new(false, e.Why.Trouble switch
        {
            WorkTrouble.Denied => c.Say("O Google recusou a senha de app. Diga: conecta o Gmail.", "Google refused the app password. Say: connect Gmail."), WorkTrouble.Missing => c.Say("Esse e-mail não está mais lá.", "That e-mail isn't there anymore."),
            _ => c.Say("O Gmail não respondeu. Confira a internet e tente de novo.", "Gmail didn't respond. Check the internet and try again."),
        }); }
        catch (Exception raw) when (raw is WorkException or BoxException)
        {
            var e = raw as WorkException ?? ((BoxException)raw).Why;
            return new(false, e.Trouble switch
            {
                WorkTrouble.Denied when e.Detail == "403" => c.Say("A empresa não liberou esse acesso para mim. O TI precisa aprovar.", "Your company hasn't allowed me that access. IT needs to approve it."),
                WorkTrouble.Denied or WorkTrouble.Refused => c.Say("A Microsoft pediu para você entrar de novo. Diga: conecta a conta da empresa.", "Microsoft wants you to sign in again. Say: connect my work account."),
                WorkTrouble.Missing => c.Say("Isso não está mais lá.", "That's not there anymore."), WorkTrouble.Busy => c.Say("A Microsoft pediu para esperar um pouco. Tente daqui a um minuto.", "Microsoft asked me to wait. Try again in a minute."), _ => c.Say("A Microsoft não respondeu. Confira a internet e tente de novo.", "Microsoft didn't respond. Check the internet and try again."),
            });
        }
    }

    private ToolResult Open(ToolContext c, MailItem i) => Page(c, i.Link);
    private ToolResult Page(ToolContext c, Uri? link) { if (link is null) return new(false, c.Say("Esse item veio sem endereço.", "That item came without a link.")); opener.OpenPage(link); return new(true, c.Say("Abrindo no navegador.", "Opening in your browser.")); }
    private static ToolResult Missing(ToolContext c) => new(false, c.Say("Nenhum e-mail conectado ainda. Diga: conecta o Gmail, ou: conecta a conta da empresa.", "No e-mail connected yet. Say: connect Gmail, or: connect my work account."));
    /// <summary>"Alguém me respondeu?" não é pedir os e-mails de um tal Alguém.</summary>
    private static string? Someone(string? who) => who is null || IntentRouter.Normalize(who) is "alguem" or "ninguem" or "quem" or "todos" or "todo mundo" or "qualquer um" or "qualquer pessoa" or "someone" or "anyone" or "anybody" or "everyone" or "who" ? null : who;
    private static string Title(ToolContext c, MailItem i) => i.Subject.Length > 0 ? i.Subject.TrimEnd('.') : c.Say("sem assunto", "no subject");
    private static string When(ToolContext c, DateTime at, DateTime today) => at.Date == today ? at.ToString("t", Lang.Culture(c.Language)) : at.ToString("d MMM", Lang.Culture(c.Language));
    /// <summary>Tira linhas vazias repetidas e a conversa antiga citada embaixo.</summary>
    internal static string Clean(string body)
    {
        var lines = body.ReplaceLineEndings("\n").Split('\n').Select(l => l.TrimEnd()).ToList(); var old = lines.FindIndex(1 < lines.Count ? 1 : 0, l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^_{10,}$|^-{3,} ?(?:Mensagem original|Original Message|Forwarded message|Mensagem encaminhada)"));
        if (old > 0 && string.Concat(lines.Take(old)).Count(char.IsLetterOrDigit) >= 20) lines = lines[..old];
        return System.Text.RegularExpressions.Regex.Replace(string.Join('\n', lines), "\n{3,}", "\n\n").Trim();
    }
}
