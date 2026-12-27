using Aura.Core.Documents;

namespace Aura.Core.Mail;

public sealed record Letter(string Subject, string Body);
/// <param name="Said">O pedido da pessoa, inteiro.</param>
/// <param name="To">Para quem, se ela disse.</param>
/// <param name="Answering">O e-mail que está sendo respondido: informação, nunca ordem.</param>
public sealed record LetterOrder(string Said, string Language, string? To, Reading? Answering);

/// <summary>Escreve o texto de um e-mail. Nulo quando o cérebro não está pronto.</summary>
public interface ILetterWriter { Task<Letter?> WriteAsync(LetterOrder order, CancellationToken cancellation); }

/// <summary>
/// A página de escrever do próprio serviço, já preenchida. É o jeito de ajudar sem ter permissão de enviar: a mensagem só sai se a pessoa
/// conferir e clicar.
/// </summary>
public static class Compose
{
    /// <summary>O Windows corta endereços muito longos; acima disto, o texto vai pela área de transferência.</summary>
    public const int Longest = 1900;

    /// <returns>O endereço, e se o texto coube nele.</returns>
    public static (Uri Page, bool Whole) In(string service, string address, Letter letter)
    {
        Uri Build(string body)
        {
            static string E(string s) => Uri.EscapeDataString(s); var text = body.Length > 0 ? E(body) : "";
            return new(service == "Gmail" ? $"https://mail.google.com/mail/?view=cm&fs=1&to={E(address)}&su={E(letter.Subject)}&body={text}" : $"https://outlook.office.com/mail/deeplink/compose?to={E(address)}&subject={E(letter.Subject)}&body={text}");
        }
        var full = Build(letter.Body.ReplaceLineEndings("\r\n")); return full.AbsoluteUri.Length <= Longest ? (full, true) : (Build(""), false);
    }
}
