using System.Globalization;
using System.Net.Mail;
using System.Net.Sockets;
using Aura.Core.Work;
using Aura.Core.World;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;

namespace Aura.Core.Mail;

/// <summary>A senha de app: 16 letras que o Google cria só para um programa, e que a pessoa cancela quando quiser. Nunca a senha da conta.</summary>
public sealed record GmailKey(string Address, string Password)
{
    /// <summary>Confere o que foi colado. O Google mostra a senha de app em quatro grupos de quatro letras.</summary>
    public static GmailKey Of(string address, string password)
    {
        address = address.Trim().ToLowerInvariant(); password = string.Concat(password.Where(c => !char.IsWhiteSpace(c)));
        if (!MailAddress.TryCreate(address, out var a) || a.Address != address) throw new FormatException("Confira o endereço do e-mail.");
        return password.Length == 16 && password.All(char.IsAsciiLetter) ? new(address, password.ToLowerInvariant()) : throw new FormatException("A senha de app tem 16 letras, sem números. Não use a senha da sua conta.");
    }
}

/// <summary>
/// O Gmail pelo IMAP. A senha de app permitiria tudo na caixa; por isso a pasta é sempre aberta em modo de leitura, em que o próprio
/// servidor recusa apagar, mover ou marcar como lido. Liga só na hora do pedido e desliga em seguida.
/// </summary>
public sealed class GmailBox(Func<GmailKey?> load, TimeProvider clock) : IMailbox
{
    public const string Host = "imap.gmail.com"; private const int Scan = 30; private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);
    /// <summary>Só os testes trocam: outro servidor, com certificado de mentira.</summary>
    internal (string Host, int Port, bool AnyCertificate) Server { get; init; } = (Host, 993, false);
    public string Name => "Gmail"; public bool Connected => load() is not null;

    public Task<(int Unread, IReadOnlyList<MailItem> Items)> ListAsync(MailQuery q, CancellationToken cancellation) => WithAsync(load(), async (client, box, ct) =>
    {
        var google = client.Capabilities.HasFlag(ImapCapabilities.GMailExt1); SearchQuery ask = SearchQuery.DeliveredAfter((q.Since ?? clock.GetLocalNow().DateTime.AddDays(q.From is null && q.About is null ? -60 : -730)).Date.AddDays(-1));
        if (q.Unread) ask = ask.And(SearchQuery.NotSeen); if (q.Important) ask = ask.And(google ? SearchQuery.HasGMailLabel("\\Important") : SearchQuery.Flagged);
        if (q.From is { } f) ask = ask.And(SearchQuery.FromContains(f)); if (q.About is { } a) ask = ask.And(SearchQuery.SubjectContains(a).Or(SearchQuery.BodyContains(a)));
        var unread = (await box.SearchAsync(SearchQuery.NotSeen, ct)).Count; var found = await box.SearchAsync(ask, ct); if (found.Count == 0) return (unread, []);
        var parts = MessageSummaryItems.UniqueId | MessageSummaryItems.Envelope | MessageSummaryItems.Flags | MessageSummaryItems.InternalDate | MessageSummaryItems.PreviewText; if (google) parts |= MessageSummaryItems.GMailMessageId | MessageSummaryItems.GMailLabels;
        var read = await box.FetchAsync([.. found.OrderByDescending(u => u.Id).Take(Scan)], parts, ct);
        return (unread, (IReadOnlyList<MailItem>)[.. read.Select(m =>
        {
            var who = m.Envelope?.From.Mailboxes.FirstOrDefault(); var name = Clean(who?.Name, 60); var address = Clean(who?.Address, 120); var marked = google ? m.GMailLabels?.Contains("\\Important") == true : m.Flags?.HasFlag(MessageFlags.Flagged) == true;
            return new MailItem($"{box.UidValidity}:{m.UniqueId.Id}", Clean(m.Envelope?.Subject, 160), name.Length > 0 ? name : address, address, Local(m.InternalDate ?? m.Date), m.Flags?.HasFlag(MessageFlags.Seen) != true, marked, Clean(m.PreviewText, 200),
                m.GMailMessageId is { } id ? new Uri($"https://mail.google.com/mail/u/0/#all/{id.ToString("x", CultureInfo.InvariantCulture)}") : null);
        }).Where(m => q.Since is null || m.At >= q.Since).OrderByDescending(m => m.At).Take(q.Most)]);
    }, cancellation);

    public Task<string> ReadAsync(MailItem item, CancellationToken cancellation) => WithAsync(load(), async (_, box, ct) =>
    {
        // O número do e-mail só vale enquanto a caixa não for refeita.
        if (item.Id.Split(':') is not [var made, var number] || made != box.UidValidity.ToString(CultureInfo.InvariantCulture) || !uint.TryParse(number, out var n)) throw new WorkException(WorkTrouble.Missing);
        var uid = new UniqueId(box.UidValidity, n); if ((await box.FetchAsync([uid], MessageSummaryItems.UniqueId | MessageSummaryItems.BodyStructure, ct)).FirstOrDefault() is not { } m) throw new WorkException(WorkTrouble.Missing);
        // Só o texto é baixado; os anexos ficam lá.
        var plain = m.TextBody; if ((plain ?? m.HtmlBody) is not { } part || part.Octets > 4_000_000) return ""; var text = ((MimeKit.TextPart)await box.GetBodyPartAsync(uid, part, ct)).Text ?? "";
        return plain is not null ? text : MailText.FromHtml(text);
    }, cancellation);

    /// <summary>Confere a chave antes de guardar.</summary>
    public Task CheckAsync(GmailKey key, CancellationToken cancellation) => WithAsync(key, (_, _, _) => Task.FromResult(true), cancellation);

    private async Task<T> WithAsync<T>(GmailKey? key, Func<ImapClient, IMailFolder, CancellationToken, Task<T>> run, CancellationToken cancellation)
    {
        if (key is null) throw new WorkException(WorkTrouble.Denied); using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation); limit.CancelAfter(Patience); using var client = new ImapClient { Timeout = 20_000 };
        if (Server.AnyCertificate) client.ServerCertificateValidationCallback = (_, _, _, _) => true;
        try
        {
            await client.ConnectAsync(Server.Host, Server.Port, SecureSocketOptions.SslOnConnect, limit.Token); await client.AuthenticateAsync(key.Address, key.Password, limit.Token);
            var box = client.Inbox ?? throw new WorkException(WorkTrouble.Missing); await box.OpenAsync(FolderAccess.ReadOnly, limit.Token); var answer = await run(client, box, limit.Token);
            try { await client.DisconnectAsync(true, limit.Token); } catch (Exception e) when (e is IOException or ProtocolException or OperationCanceledException) { }
            return answer;
        }
        catch (AuthenticationException) { throw new WorkException(WorkTrouble.Denied); }
        catch (Exception e) when (e is SocketException or IOException or SslHandshakeException or ProtocolException or TimeoutException || e is OperationCanceledException && !cancellation.IsCancellationRequested) { throw new WorkException(WorkTrouble.Offline); }
        catch (Exception e) when (e is ImapCommandException or MessageNotFoundException or FormatException) { throw new WorkException(WorkTrouble.Refused); }
    }

    private DateTime Local(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, clock.LocalTimeZone).DateTime;
    private static string Clean(string? s, int most) => Rss.Plain(s, most);
}
