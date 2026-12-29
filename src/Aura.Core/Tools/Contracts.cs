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
    /// <summary>Prazo para descobrir o que vai ser confirmado.</summary>
    public TimeSpan PrepareTimeout { get; init; } = TimeSpan.FromSeconds(15);
    /// <summary>Hosts que a ferramenta pode acessar. Vazio: nenhum.</summary>
    public IReadOnlyList<string> Hosts { get; init; } = [];
}

/// <summary>Quem pediu a execução. A mesma ferramenta pode ser mais restrita conforme a origem.</summary>
public enum CallOrigin { Voice, LanguageModel, Proactive }

public sealed record ToolCall(string Tool, IReadOnlyDictionary<string, object> Arguments)
{
    public ToolCall(string tool) : this(tool, new Dictionary<string, object>()) { }
    public CallOrigin Origin { get; init; } = CallOrigin.Voice;
    /// <summary>A frase inteira, como foi ouvida.</summary>
    public string Said { get; init; } = "";
    /// <summary>Falso: uma regra serviu, mas a frase pode querer dizer outra coisa. Com o cérebro pronto, é ele quem decide.</summary>
    public bool Sure { get; init; } = true;
}

/// <summary>Argumentos já validados, mais o idioma da conversa.</summary>
public sealed record ToolContext(string Language, IReadOnlyDictionary<string, object> Arguments)
{
    public string Said { get; init; } = "";
    /// <summary>Veio direto da fala, por uma regra; falso quando o cérebro já escolheu esta ferramenta.</summary>
    public bool Heard { get; init; } = true;
    public string? Text(string name) => Arguments.TryGetValue(name, out var v) ? v as string : null;
    public double? Number(string name) => Arguments.TryGetValue(name, out var v) && v is double d ? d : null;
    public bool Flag(string name, bool fallback = false) => Arguments.TryGetValue(name, out var v) && v is bool b ? b : fallback;
    public string Say(string pt, string en) => Lang.Pick(Language, pt, en);
}

public sealed record ToolResult(bool Ok, string Speech)
{
    public Display.Panel? Panel { get; init; }
    /// <summary>A fala chega aos poucos; <see cref="Speech"/> fica vazio.</summary>
    public Assistant.ISpeechFlow? Flow { get; init; }
    /// <summary>Texto que a ferramenta leu, para o cérebro responder a pergunta com ele. Vazio: procurou e não achou. Sem cérebro, vale <see cref="Speech"/>.</summary>
    public string? Notes { get; init; }
    /// <summary>O que vale olhar em seguida, quando os números apontam um culpado: memória cheia pede a lista de quem a usa. Só serve para o cérebro investigar.</summary>
    public IReadOnlyList<ToolCall> Leads { get; init; } = [];
    /// <summary>A partir daqui, tudo o que for dito vira anotação, até a pessoa encerrar.</summary>
    public Meetings.IDictation? Dictation { get; init; }
    /// <summary>A partir daqui a conversa é um treino de inglês, até a pessoa encerrar.</summary>
    public Learning.IPractice? Practice { get; init; }
    /// <summary>O que fica na lembrança da conversa, quando a fala é só um resumo do que foi feito.</summary>
    public string? Recall { get; init; }
    /// <summary>De onde veio <see cref="Notes"/>. Nulo: Wikipédia.</summary>
    public string? NotesFrom { get; init; }
    /// <summary>Um documento lido, para o cérebro estudar e responder. Sem cérebro, vale <see cref="Speech"/>.</summary>
    public Documents.Reading? Reading { get; init; }
    /// <summary>Traz e-mail, conversa ou agenda da pessoa: a voz da internet não recebe esse texto.</summary>
    public bool Private { get => field || Reading?.Private == true; init; }
    /// <summary>Recebe a última resposta inteira, fala e painel, e devolve o que dizer.</summary>
    public Func<string, ToolResult>? WithLast { get; init; }
    /// <summary>Em vez de falar, toca o som de concluído. Falar por cima da música só atrapalha.</summary>
    public bool Chime { get; init; }
    /// <summary>A conversa recente é esquecida junto: algo foi apagado e não pode voltar pela lembrança do que acabou de ser dito.</summary>
    public bool ForgetsTalk { get; init; }
    /// <summary>Nada guardado sobre o assunto: o cérebro pode responder com o que sabe do mundo.</summary>
    public bool AskMind { get; init; }
    /// <summary>Fala de novo a última resposta.</summary>
    public bool Repeats { get; init; }
    /// <summary>Encerra a conversa depois desta resposta (cancelar, esconder).</summary>
    public bool EndsConversation { get; init; }
}

/// <summary>
/// Uma ação sensível já resolvida: qual janela, qual pacote, de onde vem. A pergunta descreve exatamente
/// o que <paramref name="Run"/> fará; nada é procurado de novo depois do "sim".
/// </summary>
public sealed record Proposal(string Question, Func<CancellationToken, Task<ToolResult>> Run)
{
    /// <summary>Detalhes na tela enquanto pergunta.</summary>
    public Display.Panel? Panel { get; init; }
    /// <summary>Dita logo depois do "sim", quando a tarefa demora.</summary>
    public string? Started { get; init; }
}

/// <summary>Ou há algo a confirmar, ou já há uma resposta ("não achei essa janela") e nada roda.</summary>
public sealed record Prepared(ToolResult? Answer, Proposal? Proposal)
{
    public static Prepared Ask(Proposal proposal) => new(null, proposal);
    public static Prepared Done(ToolResult answer) => new(answer, null);
}

public interface ITool
{
    ToolDefinition Definition { get; }
    Task<ToolResult> ExecuteAsync(ToolContext context, CancellationToken cancellation);

    /// <summary>Chamado no lugar de <see cref="ExecuteAsync"/> quando a permissão exige confirmação. Só consulta; não muda nada.</summary>
    Task<Prepared> PrepareAsync(ToolContext context, CancellationToken cancellation) =>
        Task.FromResult(Prepared.Ask(new(context.Say($"Confirma: {Definition.Description}?", $"Do you confirm: {Definition.Description}?"), c => ExecuteAsync(context, c))));
}

/// <summary>Ferramenta que sempre pergunta antes. Sem confirmação não existe caminho para executar.</summary>
public sealed class ConfirmedTool(ToolDefinition definition, Func<ToolContext, CancellationToken, Task<Prepared>> prepare) : ITool
{
    public ToolDefinition Definition { get; } = definition.Risk == Risk.Sensitive ? definition : throw new ArgumentException("Só para ferramentas sensíveis.", nameof(definition));
    public Task<ToolResult> ExecuteAsync(ToolContext context, CancellationToken cancellation) => throw new InvalidOperationException("Esta ferramenta só roda depois de confirmada.");
    public Task<Prepared> PrepareAsync(ToolContext context, CancellationToken cancellation) => prepare(context, cancellation);
}
