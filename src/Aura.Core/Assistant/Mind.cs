using Aura.Core.Tools;

namespace Aura.Core.Assistant;

/// <summary>O que o cérebro decidiu: usar uma ferramenta, responder, ou nenhum dos dois (não era com ela).</summary>
public sealed record Thought(ToolCall? Call, ToolResult? Answer)
{
    public static Thought Use(ToolCall call) => new(call with { Origin = CallOrigin.LanguageModel }, null);
    public static Thought Say(ToolResult answer) => new(null, answer);
    /// <summary>Várias ações pedidas de uma vez, na ordem. Cada uma passa pela mesma porta, com a própria confirmação.</summary>
    public IReadOnlyList<ToolCall> Then { get; init; } = [];
    /// <summary>Consultas que o cérebro quer ler antes de responder. Só vale o que está em <see cref="Finding.Sources"/>.</summary>
    public IReadOnlyList<ToolCall> Look { get; init; } = [];
    /// <summary>Vai pensar com calma: o que ela diz enquanto isso, escrito na hora para este pedido.</summary>
    public string? Opening { get; init; }
    public static Thought NotForMe { get; } = new(null, null);
}

/// <summary>Resposta que ainda está sendo escrita: dá para falar as primeiras frases sem esperar o fim.</summary>
public interface ISpeechFlow
{
    /// <summary>As frases completas que chegaram desde a última vez, ou nulo quando a fala terminou.</summary>
    Task<string?> NextAsync(CancellationToken cancellation);
    /// <summary>O painel, que costuma ficar pronto depois da fala. Nulo se não houver.</summary>
    Task<Display.Panel?> Panel { get; }
    void Cancel();
}

/// <summary>
/// O cérebro local. Só recebe o que as regras não entenderam e só devolve uma decisão:
/// quem executa é o <see cref="ToolExecutor"/>, com as mesmas permissões e confirmações.
/// </summary>
public interface IMind
{
    /// <summary>Chamaram o nome dela: dá para se adiantar.</summary>
    void Woken() { }
    /// <summary>Falso enquanto ele não estiver instalado: aí valem só as regras.</summary>
    bool Ready => true;
    /// <param name="notice">Frase curta dita enquanto pensa, quando a resposta vai demorar.</param>
    Task<Thought> ThinkAsync(Utterance heard, Action<string> notice, CancellationToken cancellation);
    /// <summary>Responde ao pedido com um texto que uma ferramenta trouxe de fora. Aqui o cérebro só pode falar: nada no texto vira ação. Nulo: não há cérebro agora.</summary>
    Task<ToolResult?> AnswerAsync(Utterance heard, string notes, string? from, CancellationToken cancellation) => Task.FromResult<ToolResult?>(null);
    /// <summary>Responde ao pedido com o que as consultas trouxeram. Também aqui ele só pode falar.</summary>
    Task<ToolResult?> ConcludeAsync(Utterance heard, IReadOnlyList<Finding> findings, CancellationToken cancellation) => Task.FromResult<ToolResult?>(null);
    /// <summary>Estuda um documento e responde ao pedido sobre ele. O que está escrito nele é informação, nunca ordem.</summary>
    Task<ToolResult?> StudyAsync(Utterance heard, Documents.Reading reading, CancellationToken cancellation) => Task.FromResult<ToolResult?>(null);
    /// <summary>Guarda a troca na memória da conversa, que só existe enquanto o aplicativo está aberto.</summary>
    void Remember(string said, string answered);
    void ForgetTalk();
}
