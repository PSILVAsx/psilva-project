using System.Text.RegularExpressions;
using Aura.Core.Intents;

namespace Aura.Core.Work;

public enum Stage { ToDo, Doing, Done }
/// <summary>Um quadro do Trello ou um projeto do Jira.</summary>
/// <param name="Id">No Trello, o código do quadro; no Jira, a sigla do projeto.</param>
public sealed record WorkPlace(string Service, string Id, string Name);
public sealed record WorkColumn(string Id, string Name, Stage Stage);
/// <param name="Key">O código que a pessoa vê, como PORT-12.</param>
public sealed record WorkItem(string Id, string Key, string Title, WorkColumn Column, IReadOnlyList<string> Who, bool Mine, DateOnly? Due, DateTimeOffset? Changed, Uri? Link);
/// <param name="Complete">Falso: há mais itens do que os lidos, e isso é dito.</param>
public sealed record WorkPage(IReadOnlyList<WorkColumn> Columns, IReadOnlyList<WorkItem> Items, bool Complete);
public sealed record NewWork(string Title, string Detail = "", DateOnly? Due = null, bool Story = false);

/// <summary>O que a AURA sabe fazer em um quadro. De propósito não existe apagar, arquivar nem convidar.</summary>
public interface IWorkService
{
    string Id { get; }
    string Name { get; }
    bool Connected { get; }
    Task<IReadOnlyList<WorkPlace>> PlacesAsync(CancellationToken cancellation);
    /// <param name="sprint">Só a sprint aberta, com o que já foi concluído nela.</param>
    Task<WorkPage> ReadAsync(WorkPlace place, bool sprint, CancellationToken cancellation);
    /// <summary>Para onde este item pode ir. No Jira depende da regra de cada projeto.</summary>
    Task<IReadOnlyList<WorkColumn>> TargetsAsync(WorkPlace place, WorkItem item, CancellationToken cancellation);
    Task MoveAsync(WorkItem item, WorkColumn target, CancellationToken cancellation);
    /// <summary>Prepara a criação antes da pergunta: onde cai e com que tipo.</summary>
    Task<IWorkIntake> IntakeAsync(WorkPlace place, CancellationToken cancellation);
}
public interface IWorkIntake { string Where { get; } Task CreateAsync(NewWork work, CancellationToken cancellation); }

public enum WorkTrouble { Denied, Missing, Busy, Refused, Offline }
/// <summary>Só o motivo; nunca o endereço nem a chave, porque isto pode ir ao registro.</summary>
public sealed class WorkException(WorkTrouble trouble, string detail = "") : Exception(trouble + (detail.Length > 0 ? ": " + detail : "")) { public WorkTrouble Trouble => trouble; public string Detail => detail; }

/// <summary>Chaves não aparecem em texto nenhum: um registro escreveria o conteúdo inteiro.</summary>
public sealed partial record TrelloAccount(string Key, string Token)
{
    public bool Valid => KeyForm().IsMatch(Key) && TokenForm().IsMatch(Token);
    public override string ToString() => "conta do Trello";
    [GeneratedRegex("^[0-9a-f]{32}$")] private static partial Regex KeyForm();
    [GeneratedRegex("^[A-Za-z0-9]{40,200}$")] private static partial Regex TokenForm();
}
/// <param name="Cloud">Preenchido quando o token tem permissões limitadas: ele só funciona pela porta central da Atlassian.</param>
/// <param name="Me">Quem é a pessoa, para "minhas tarefas".</param>
public sealed partial record JiraAccount(string Site, string Email, string Token, string? Cloud = null, string? Me = null)
{
    public bool Valid => SiteForm().IsMatch(Site) && MailForm().IsMatch(Email) && Token.Length is >= 20 and <= 1000 && Token.All(c => c is > ' ' and < '\x7f') && (Cloud is null || CloudForm().IsMatch(Cloud));
    public override string ToString() => "conta do Jira";
    /// <summary>Aceita o endereço colado do navegador, ou só o nome. Fora de atlassian.net, nulo: a chave só pode ir para lá.</summary>
    public static string? SiteOf(string typed)
    {
        var s = typed.Trim().ToLowerInvariant(); if (s.StartsWith("https://", StringComparison.Ordinal)) s = s[8..]; s = s.Split('/', '?', '#')[0]; if (!s.Contains('.')) s += ".atlassian.net";
        return SiteForm().IsMatch(s) ? s : null;
    }
    [GeneratedRegex(@"^[a-z0-9](?:[a-z0-9-]{0,60}[a-z0-9])?\.atlassian\.net$")] private static partial Regex SiteForm();
    [GeneratedRegex(@"^[^\s:@]+@[^\s:@]+\.[^\s:@]+$")] private static partial Regex MailForm();
    [GeneratedRegex("^[0-9a-f-]{20,50}$")] internal static partial Regex CloudForm();
}

public static partial class Stages
{
    /// <summary>O Trello não diz o que cada lista significa; o nome costuma dizer.</summary>
    public static Stage Of(string name, int index)
    {
        var s = IntentRouter.Normalize(name);
        return Finished().IsMatch(s) ? Stage.Done : index == 0 || Waiting().IsMatch(s) ? Stage.ToDo : Stage.Doing;
    }
    [GeneratedRegex(@"\b(?:feit[oa]s?|concluid[oa]s?|pront[oa]s?|finalizad[oa]s?|entregues?|encerrad[oa]s?|publicad[oa]s?|no ar|live|done|complete[d]?|finished|closed|shipped|released)\b")] private static partial Regex Finished();
    [GeneratedRegex(@"\b(?:backlog|a fazer|para fazer|to ?do|ideias?|pendentes?|proxim[oa]s?|fila|ideas?|next|inbox|entrada)\b")] private static partial Regex Waiting();
}
