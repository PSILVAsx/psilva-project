using Aura.Core.Tools;

namespace Aura.Core.Assistant;

/// <summary>O que o cérebro decidiu: usar uma ferramenta, responder, ou nenhum dos dois (não era com ela).</summary>
public sealed record Thought(ToolCall? Call, ToolResult? Answer)
{
    public static Thought Use(ToolCall call) => new(call with { Origin = CallOrigin.LanguageModel }, null);
    public static Thought Say(ToolResult answer) => new(null, answer);
    public static Thought NotForMe { get; } = new(null, null);
}

/// <summary>
/// O cérebro local. Só recebe o que as regras não entenderam e só devolve uma decisão:
/// quem executa é o <see cref="ToolExecutor"/>, com as mesmas permissões e confirmações.
/// </summary>
public interface IMind
{
    /// <param name="notice">Frase curta dita enquanto pensa, quando a resposta vai demorar.</param>
    Task<Thought> ThinkAsync(Utterance heard, Action<string> notice, CancellationToken cancellation);
    /// <summary>Guarda a troca na memória da conversa, que só existe enquanto o aplicativo está aberto.</summary>
    void Remember(string said, string answered);
    void ForgetTalk();
}
