namespace Aura.Core.Tools;

/// <summary>Risco declarado no código da ferramenta. Nem o usuário nem o modelo de linguagem mudam isso em tempo de execução.</summary>
public enum Risk
{
    /// <summary>Só consulta dados locais.</summary>
    ReadOnly,
    /// <summary>Muda algo que se desfaz com outro comando (tela, volume).</summary>
    Reversible,
    /// <summary>Consulta a internet, apenas nos hosts declarados.</summary>
    Network,
    /// <summary>Instala, move, fecha, envia. Sempre pede confirmação por voz.</summary>
    Sensitive,
    /// <summary>Nunca executa: operações financeiras, comandos livres, reparos destrutivos.</summary>
    Forbidden,
}

public enum ParameterKind { Text, Number, Flag }

public sealed record ToolParameter(string Name, string Description, ParameterKind Kind = ParameterKind.Text)
{
    public bool Required { get; init; }
    public double Min { get; init; } = double.MinValue;
    public double Max { get; init; } = double.MaxValue;
    public int MaxLength { get; init; } = 200;
    /// <summary>Quando preenchido, só estes valores são aceitos.</summary>
    public IReadOnlyList<string> Allowed { get; init; } = [];
}

public sealed record ToolDefinition(string Name, string Description, Risk Risk)
{
    public IReadOnlyList<ToolParameter> Parameters { get; init; } = [];
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(15);
    /// <summary>Hosts que a ferramenta pode acessar. Vazio: nenhum.</summary>
    public IReadOnlyList<string> Hosts { get; init; } = [];
}

/// <summary>Quem pediu a execução. A mesma ferramenta pode ser mais restrita conforme a origem.</summary>
public enum CallOrigin { Voice, LanguageModel, Proactive }

public sealed record ToolCall(string Tool, IReadOnlyDictionary<string, object> Arguments)
{
    public ToolCall(string tool) : this(tool, new Dictionary<string, object>()) { }
    public CallOrigin Origin { get; init; } = CallOrigin.Voice;
}

/// <summary>Argumentos já validados, mais o idioma da conversa.</summary>
public sealed record ToolContext(string Language, IReadOnlyDictionary<string, object> Arguments)
{
    public string? Text(string name) => Arguments.TryGetValue(name, out var v) ? v as string : null;
    public double? Number(string name) => Arguments.TryGetValue(name, out var v) && v is double d ? d : null;
    public bool Flag(string name, bool fallback = false) => Arguments.TryGetValue(name, out var v) && v is bool b ? b : fallback;
    public string Say(string pt, string en) => Lang.Pick(Language, pt, en);
}

public sealed record ToolResult(bool Ok, string Speech)
{
    public Display.Panel? Panel { get; init; }
    /// <summary>Encerra a conversa depois desta resposta (cancelar, esconder).</summary>
    public bool EndsConversation { get; init; }
}

public interface ITool
{
    ToolDefinition Definition { get; }
    Task<ToolResult> ExecuteAsync(ToolContext context, CancellationToken cancellation);

    /// <summary>Pergunta lida em voz alta antes de uma ação sensível. Deve dizer exatamente o que vai acontecer.</summary>
    string Confirmation(ToolContext context) => context.Say($"Confirma: {Definition.Description}?", $"Do you confirm: {Definition.Description}?");
}
