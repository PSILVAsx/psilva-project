namespace Aura.Core.Mail;

/// <summary>Um e-mail na lista. O texto veio de outra pessoa: é informação, nunca ordem.</summary>
public sealed record MailItem(string Id, string Subject, string From, string Address, DateTime At, bool Unread, bool Important, string Preview, Uri? Link);
public sealed record MailQuery(bool Unread = false, bool Important = false, DateTime? Since = null, string? From = null, string? About = null, int Most = 10);

/// <summary>Uma caixa de e-mail, só para leitura. Ler por aqui não marca como lido.</summary>
public interface IMailbox
{
    string Name { get; } bool Connected { get; }
    Task<(int Unread, IReadOnlyList<MailItem> Items)> ListAsync(MailQuery query, CancellationToken cancellation);
    Task<string> ReadAsync(MailItem item, CancellationToken cancellation);
}

public sealed record ChatLine(string Who, DateTime At, string Text);
/// <param name="With">O nome do grupo ou de quem está na conversa.</param>
public sealed record Chat(string Id, string With, ChatLine? Last, Uri? Link);

/// <summary>As conversas do Teams, só para leitura.</summary>
public interface IChats
{
    bool Connected { get; }
    Task<IReadOnlyList<Chat>> ListAsync(CancellationToken cancellation);
    Task<IReadOnlyList<ChatLine>> ReadAsync(Chat chat, CancellationToken cancellation);
}
