using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aura.Brain;

/// <summary>Uma credencial cadastrada. Aqui só o apelido: o segredo fica no cofre do Windows, com este identificador.</summary>
public sealed record Credential(string Id, string Label)
{
    /// <summary>A conta a que a chave pertence. É dela o limite de uso, por isso só chaves da mesma organização se revezam.</summary>
    public string Organization { get; init; } = "";
    public string Project { get; init; } = "";
    public bool Enabled { get; init; } = true;
    public DateTimeOffset Added { get; init; }
}

/// <summary>Como as chaves de uma mesma organização se revezam.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<KeyStrategy>))] public enum KeyStrategy { RoundRobin, LeastUsed, LowestLatency, Failover }

/// <summary>Como pedir a resposta no formato da AURA. Nem todo serviço garante o formato; o programa confere de novo sempre.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AnswerFormat>))] public enum AnswerFormat { Strict, Schema, Json }

/// <summary>Um serviço de IA na internet que fala o protocolo comum de conversa (chat/completions).</summary>
public sealed record Provider(string Id, string Name, string Address)
{
    public bool Enabled { get; init; }
    /// <summary>1 vem antes de 2. Só se passa ao número seguinte quando ninguém deste pode responder.</summary>
    public int Priority { get; init; } = 1;
    /// <summary>Entre os de mesma prioridade, a fatia de cada um: 3 recebe o triplo de 1.</summary>
    public int Weight { get; init; } = 1;
    /// <summary>Teto de perguntas por dia escolhido pela pessoa. Zero: só o limite do serviço.</summary>
    public int DailyLimit { get; init; }
    /// <summary>Do preferido para o último.</summary>
    public IReadOnlyList<string> Models { get; init; } = [];
    public IReadOnlyList<Credential> Keys { get; init; } = [];
    public KeyStrategy Strategy { get; init; }
    public AnswerFormat Format { get; init; } = AnswerFormat.Json;
    /// <summary>Aceita os ajustes de raciocínio do Groq.</summary>
    public bool Reasons { get; init; }
    /// <summary>O limite de pedidos que ele informa é por dia. Nos outros é por minuto, e quem cuida é a própria recusa (429).</summary>
    public bool DailyQuota { get; init; }
    /// <summary>Todo pedido é cobrado, sem plano gratuito.</summary>
    public bool Paid { get; init; }
    /// <summary>Quando só alguns modelos são de graça, o final do nome que diz isso.</summary>
    public string FreeSuffix { get; init; } = "";
    public bool Costs(string model) => Paid || FreeSuffix.Length > 0 && !model.EndsWith(FreeSuffix, StringComparison.Ordinal);
    /// <summary>Só trabalha bem com a temperatura dele e não conhece o pedido de esconder o raciocínio.</summary>
    public bool OwnPace { get; init; }
    public string KeysPage { get; init; } = "";
    /// <summary>O que o serviço faz com o texto, mostrado antes de a pessoa ligar.</summary>
    public string Notice { get; init; } = "Confira as regras e o uso dos dados na página do serviço antes de ligar.";

    /// <summary>Só endereço público com conexão segura: a chave e a pergunta não vão para a rede de casa nem em aberto.</summary>
    [JsonIgnore] public bool Safe => Uri.TryCreate(Address, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.IsDefaultPort && u.UserInfo.Length == 0 && u.Query.Length == 0 && u.Fragment.Length == 0
        && u.HostNameType == UriHostNameType.Dns && u.Host.Contains('.') && !IPAddress.TryParse(u.Host, out _) && !((string[])[".local", ".internal", ".lan", ".home", ".localhost"]).Any(e => u.Host.EndsWith(e, StringComparison.OrdinalIgnoreCase));
    internal Uri At(string path) => new(Address.TrimEnd('/') + "/" + path);
}

/// <summary>A configuração central: um arquivo só, sem nenhum segredo dentro.</summary>
public sealed record ProviderPlan
{
    /// <summary>Desligado: só o cérebro local, sem mexer no resto.</summary>
    public bool Enabled { get; init; } = true;
    /// <summary>A trava de custo: ligada, nenhum serviço ou modelo pago recebe pergunta, mesmo com chave cadastrada.</summary>
    public bool FreeOnly { get; init; } = true;
    public IReadOnlyList<Provider> Providers { get; init; } = Known;

    /// <summary>Os que já vêm no cadastro, desligados e sem chave. Um novo entra pela janela ou por uma linha aqui.</summary>
    public static IReadOnlyList<Provider> Known { get; } =
    [
        new("groq", "Groq", "https://api.groq.com/openai/v1") { Models = ["openai/gpt-oss-120b", "qwen/qwen3.8-27b", "openai/gpt-oss-20b"], Format = AnswerFormat.Strict, Reasons = true, DailyQuota = true, KeysPage = "https://console.groq.com/keys", Notice = "Por padrão não guarda as perguntas; pode registrar por até 30 dias para investigar falha ou abuso. O limite gratuito é por modelo e por conta, e as regras proíbem somar contas." },
        new("muse", "Meta Muse", "https://api.meta.ai/v1") { Paid = true, Priority = 2, DailyLimit = 100, Models = ["muse-ember-1.1"], Format = AnswerFormat.Schema, Reasons = true, OwnPace = true, KeysPage = "https://dev.meta.ai", Notice = "É pago pelo uso, com saldo ou cartão da sua conta da API da Meta; ela não bloqueia o gasto sozinha, por isso existe o teto por dia. O saldo da assinatura Muse Code não vale aqui. A Meta diz que não treina os modelos com o que passa pela API." },
        new("gemini", "Google Gemini", "https://generativelanguage.googleapis.com/v1beta/openai") { Priority = 2, Format = AnswerFormat.Schema, KeysPage = "https://aistudio.google.com/apikey", Notice = "No plano gratuito, o Google usa as perguntas para melhorar os produtos, e pessoas podem lê-las. Não use para assunto pessoal ou da empresa. O limite é por projeto, não por chave." },
        new("openrouter", "OpenRouter", "https://openrouter.ai/api/v1") { FreeSuffix = ":free", Priority = 3, KeysPage = "https://openrouter.ai/keys", Notice = "Repassa a pergunta a outras empresas, cada uma com a sua regra de dados. De graça, só os modelos terminados em :free, com 50 perguntas por dia." },
    ];

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip };
    public string Write() => JsonSerializer.Serialize(this, Json);
    /// <summary>Lê e arruma: valores fora da faixa voltam para ela, endereço inseguro sai, e um provedor de fábrica que faltar aparece desligado.</summary>
    public static ProviderPlan Read(string text)
    {
        ProviderPlan? p; try { p = JsonSerializer.Deserialize<ProviderPlan>(text, Json); } catch (JsonException) { p = null; }
        if (p?.Providers is null) return new();
        var kept = p.Providers.Where(x => x is { Id.Length: > 0, Name.Length: > 0, Address.Length: > 0 } && x.Safe).DistinctBy(x => x.Id)
            .Select(x => x with { Priority = Math.Clamp(x.Priority, 1, 9), Weight = Math.Clamp(x.Weight, 1, 100), DailyLimit = Math.Clamp(x.DailyLimit, 0, 100_000), Models = [.. (x.Models ?? []).Where(m => !string.IsNullOrWhiteSpace(m)).Distinct()], Keys = [.. (x.Keys ?? []).Where(k => k is { Id.Length: > 0 }).DistinctBy(k => k.Id)] }).ToList();
        // A chave de um serviço de fábrica só vai para o endereço de fábrica, mesmo que alguém mexa no arquivo.
        for (var i = 0; i < kept.Count; i++) if (Known.FirstOrDefault(k => k.Id == kept[i].Id) is { } factory) kept[i] = kept[i] with { Address = factory.Address, KeysPage = factory.KeysPage, Notice = factory.Notice, Format = factory.Format, Reasons = factory.Reasons, DailyQuota = factory.DailyQuota, OwnPace = factory.OwnPace, Paid = factory.Paid, FreeSuffix = factory.FreeSuffix };
        kept.AddRange(Known.Where(k => kept.All(x => x.Id != k.Id)));
        // Um serviço, um cadastro: o mesmo endereço duas vezes serviria para somar o limite de duas contas. Vale o de fábrica.
        return p with { Providers = [.. kept.OrderBy(x => Known.All(k => k.Id != x.Id)).DistinctBy(x => new Uri(x.Address).Host.ToLowerInvariant())] };
    }
    public ProviderPlan With(Provider changed) => this with { Providers = Providers.Any(p => p.Id == changed.Id) ? [.. Providers.Select(p => p.Id == changed.Id ? changed : p)] : [.. Providers, changed] };
}

/// <summary>O consumo de um provedor hoje. Só números: a pergunta e a resposta nunca entram aqui.</summary>
public sealed record Usage(string Day)
{
    public int Asked { get; init; }
    public int Answered { get; init; }
    public int Limited { get; init; }
    public int Failed { get; init; }
    public long TokensIn { get; init; }
    public long TokensOut { get; init; }
    public double Seconds { get; init; }
    public string LastTrouble { get; init; } = "";
    public DateTimeOffset? LastUsed { get; init; }
    [JsonIgnore] public double Latency => Answered == 0 ? 0 : Seconds / Answered;
    [JsonIgnore] public double Success => Answered + Failed == 0 ? 1 : (double)Answered / (Answered + Failed);
}

public enum ProviderState { Off, NoKey, NoModel, Ready, Limited, Resting, KeyRefused, OverBudget, Blocked }
/// <param name="Total">Desde o cadastro.</param>
/// <param name="Quota">O limite que o serviço informou na última resposta, por modelo.</param>
public sealed record CredentialStatus(Credential Key, string State, Usage Today, Usage Total, string Quota)
{
    /// <summary>Quando a vigilância conferiu esta chave pela última vez.</summary>
    public DateTimeOffset? Checked { get; init; }
}
/// <summary>Uma organização cadastrada: as chaves dela e o consumo somado.</summary>
/// <param name="Active">É a que está sendo usada. As outras são reserva, na ordem do cadastro.</param>
/// <param name="Full">Quanto do limite diário já foi, de 0 a 1, no modelo mais usado. Nulo: o serviço ainda não informou o limite.</param>
public sealed record OrganizationStatus(string Name, bool Active, int Keys, int Accepted, Usage Today, double? Full)
{
    public const double Near = .8;
    public string Describe() => !Active ? Accepted == 0 ? "sem chave aceita" : "reserva" : Full is not { } f ? "em uso" : f >= 1 ? "limite do dia esgotado" : f >= Near ? $"em uso, perto do limite: {f * 100:0}%" : $"em uso, {f * 100:0}% do limite";
}
/// <summary>Uma linha do histórico. Nunca traz a pergunta, a resposta nem a chave.</summary>
public sealed record Event(DateTimeOffset At, string Provider, string Key, string Model, string Result, double Seconds, long Tokens);
public sealed record ProviderStatus(Provider Provider, ProviderState State, TimeSpan Wait, Usage Today)
{
    public string Describe() => State switch
    {
        ProviderState.Off => "desligado", ProviderState.NoKey => "sem chave", ProviderState.NoModel => "sem modelo escolhido", ProviderState.Ready => "pronto",
        ProviderState.Limited => "limite do serviço, volta em " + Span(Wait), ProviderState.Resting => "fora do ar, tento em " + Span(Wait), ProviderState.KeyRefused => "chave recusada", ProviderState.Blocked => "é pago: bloqueado", _ => "teto do dia atingido",
    };
    internal static string Span(TimeSpan t) => t.TotalMinutes < 1 ? $"{Math.Max(1, t.TotalSeconds):0} s" : t.TotalHours < 1 ? $"{Math.Ceiling(t.TotalMinutes):0} min" : $"{Math.Ceiling(t.TotalHours):0} h";
}
