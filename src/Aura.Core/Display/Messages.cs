using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aura.Core.Display;

/// <summary>Nível de atenção de um dado: ok, warn, critical (ou nulo, neutro).</summary>
public static class Level { public const string Ok = "ok", Warn = "warn", Critical = "critical"; }

public sealed record Panel(string Id, string Title, IReadOnlyList<Block> Blocks)
{
    /// <summary>De onde veio o dado. Todo painel com dado medido informa fonte e hora.</summary>
    public string? Source { get; init; }
    public string? Updated { get; init; }
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(NumberBlock), "number")]
[JsonDerivedType(typeof(GaugesBlock), "gauges")]
[JsonDerivedType(typeof(RowsBlock), "rows")]
[JsonDerivedType(typeof(SeriesBlock), "series")]
[JsonDerivedType(typeof(TextBlock), "text")]
[JsonDerivedType(typeof(WeekBlock), "week")]
[JsonDerivedType(typeof(AgendaBlock), "agenda")]
[JsonDerivedType(typeof(CountdownBlock), "countdown")]
[JsonDerivedType(typeof(LiveBlock), "live")]
public abstract record Block;
public sealed record NumberBlock(string Value, string? Caption = null, string? Level = null) : Block;
public sealed record GaugesBlock(IReadOnlyList<Gauge> Items) : Block;
public sealed record Gauge(string Label, double Percent, string Text, string? Level = null);
public sealed record RowsBlock(IReadOnlyList<Row> Items) : Block;
public sealed record Row(string Label, string? Value = null, string? Detail = null, string? Level = null);
public sealed record SeriesBlock(IReadOnlyList<Series> Series, string? Unit = null, IReadOnlyList<string>? Labels = null) : Block;
public sealed record Series(string Name, IReadOnlyList<double> Points);
public sealed record TextBlock(string Text) : Block;
/// <summary>Previsão: as faixas de temperatura dos dias na mesma escala.</summary>
public sealed record WeekBlock(IReadOnlyList<WeekDay> Items) : Block;
/// <param name="Sky">clear, cloud, rain, storm, fog ou snow: só escolhe o desenho.</param>
/// <param name="Detail">O mesmo em palavras, para quem lê e para o cérebro.</param>
public sealed record WeekDay(string Name, double Min, double Max, int Rain, string Sky, string Detail);
/// <summary>Um dia de zero a 24 horas, com um ponto em cada compromisso. Os nomes vêm nas linhas do painel.</summary>
/// <param name="Now">Hora de agora; nulo quando o dia não é hoje.</param>
public sealed record AgendaBlock(double? Now, IReadOnlyList<double> At) : Block;
/// <summary>Tempo correndo. A tela conta sozinha até <paramref name="Ends"/>, em milissegundos desde 1970.</summary>
public sealed record CountdownBlock(long Ends, double Minutes, string Caption) : Block;
/// <summary>Transmissão ao vivo do YouTube, no tocador oficial. A tela só aceita o identificador do vídeo, nunca um endereço.</summary>
public sealed record LiveBlock(string Id, string Name) : Block;

public static class Blocks
{
    /// <summary>O que o painel diz em linhas, seja qual for o desenho.</summary>
    public static IEnumerable<Row> Rows(this Panel panel) => panel.Blocks.SelectMany(b => b switch
    {
        RowsBlock r => r.Items,
        WeekBlock w => w.Items.Select(d => new Row(d.Name, $"{d.Min:0}° / {d.Max:0}°", d.Detail)),
        _ => [],
    });
}

/// <summary>Tudo o que o aplicativo pode mandar para a tela.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(StateMessage), "state")]
[JsonDerivedType(typeof(LevelMessage), "level")]
[JsonDerivedType(typeof(CaptionMessage), "caption")]
[JsonDerivedType(typeof(PanelMessage), "panel")]
[JsonDerivedType(typeof(RemovePanelMessage), "removePanel")]
[JsonDerivedType(typeof(ClearMessage), "clear")]
[JsonDerivedType(typeof(ModeMessage), "mode")]
[JsonDerivedType(typeof(CaptionsMessage), "captions")]
[JsonDerivedType(typeof(ControlsMessage), "controls")]
[JsonDerivedType(typeof(EarMessage), "ear")]
[JsonDerivedType(typeof(MapMessage), "map")]
[JsonDerivedType(typeof(DiagramMessage), "diagram")]
[JsonDerivedType(typeof(AskMessage), "ask")]
public abstract record UiMessage
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };
    public string ToJson() => JsonSerializer.Serialize(this, Options);
}
public sealed record StateMessage(Assistant.AssistantState State) : UiMessage;
public sealed record LevelMessage(double Value) : UiMessage;
/// <param name="Who">user, aura, ou notice: aviso que aparece mesmo com as legendas desligadas.</param>
public sealed record CaptionMessage(string Who, string Text, int? DurationMs = null) : UiMessage;
public sealed record PanelMessage(Panel Panel) : UiMessage;
/// <summary>Uma pergunta de sim ou não no centro da tela. A resposta continua sendo só por voz.</summary>
/// <param name="Question">Nulo: a pergunta acabou.</param>
/// <param name="Answer">O que ela entendeu; nulo quando ninguém respondeu.</param>
public sealed record AskMessage(string? Question, string? Yes = null, string? No = null, bool? Answer = null) : UiMessage;
public sealed record RemovePanelMessage(string Id) : UiMessage;
public sealed record ClearMessage : UiMessage;
public sealed record ModeMessage(string Mode) : UiMessage;
public sealed record CaptionsMessage(bool On) : UiMessage;
/// <summary>Ela já pode ouvir, e se o microfone está desligado. Os botões aparecem a partir daí.</summary>
public sealed record ControlsMessage(bool Muted) : UiMessage;
/// <summary>Volume do microfone em espera, para o anel do botão.</summary>
public sealed record EarMessage(double Value) : UiMessage;


/// <param name="Action">show ou close.</param>
public sealed record DiagramMessage(string Action) : UiMessage
{
    public string? Title { get; init; }
    public Diagrams.Scene? Scene { get; init; }
    /// <summary>Ainda está sendo escrito.</summary>
    public bool Draft { get; init; }
}

/// <param name="Action">show, view, zoom ou close.</param>
public sealed record MapMessage(string Action) : UiMessage
{
    /// <summary>Longitude, latitude.</summary>
    public double[]? Center { get; init; }
    /// <summary>Oeste, sul, leste, norte.</summary>
    public double[]? Bounds { get; init; }
    /// <summary>satellite ou streets; nulo: a tela escolhe pela distância.</summary>
    public string? View { get; init; }
    public double? By { get; init; }
    public IReadOnlyList<MapPin>? Pins { get; init; }
    public IReadOnlyList<double[]>? Route { get; init; }
    /// <summary>Longitude, latitude, magnitude.</summary>
    public IReadOnlyList<double[]>? Quakes { get; init; }
}
/// <param name="Number">0: ponto de referência, sem número.</param>
public sealed record MapPin(int Number, string Name, double Lon, double Lat);

public interface IDisplay { void Send(UiMessage message); }

/// <summary>Janela do aplicativo: tela cheia (full), janela comum (window), pop-up (compact), escondida (hidden) ou como estava antes (show).</summary>
public interface IShell
{
    void SetMode(string mode);
    /// <summary>Fecha o aplicativo por completo quando a conversa terminar.</summary>
    void TurnOff() { }
    /// <summary>Aviso do próprio Windows, que fica guardado se a pessoa não estiver por perto.</summary>
    void Notify(string title, string text) { }
    /// <summary>Abre a janela para colar a chave de um serviço ("trello" ou "jira").</summary>
    void Connect(string service) { }
    /// <summary>Solta o microfone de verdade. Só um clique religa: sem ouvir, não há como pedir por voz.</summary>
    void MuteMicrophone() { }
}
