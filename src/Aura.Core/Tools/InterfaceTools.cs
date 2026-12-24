using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Storage;

namespace Aura.Core.Tools;

/// <summary>Ferramenta definida por uma função; evita uma classe por comando simples.</summary>
public sealed class DelegateTool(ToolDefinition definition, Func<ToolContext, CancellationToken, Task<ToolResult>> run) : ITool
{
    public DelegateTool(ToolDefinition definition, Func<ToolContext, ToolResult> run) : this(definition, (c, _) => Task.FromResult(run(c))) { }
    public ToolDefinition Definition => definition;
    public Task<ToolResult> ExecuteAsync(ToolContext context, CancellationToken cancellation) => run(context, cancellation);
}

/// <summary>Comandos sobre a própria AURA: tela, conversa, relógio e vocabulário aprendido.</summary>
public static class InterfaceTools
{
    public static IEnumerable<ITool> Create(IDisplay display, IShell shell, IVocabulary vocabulary, IIntentInterpreter interpreter, TimeProvider clock)
    {
        static ToolResult Quiet() => new(true, "");

        yield return new DelegateTool(new("session.end", "encerrar a conversa", Risk.ReadOnly), _ => Quiet() with { EndsConversation = true });

        yield return new DelegateTool(new("ui.clear", "limpar a tela", Risk.Reversible), _ => { display.Send(new ClearMessage()); return Quiet(); });

        yield return new DelegateTool(new("ui.remove", "tirar um painel da tela", Risk.Reversible)
        { Parameters = [new("panel", "identificador do painel") { Required = true }] },
            c => { display.Send(new RemovePanelMessage(c.Text("panel")!)); return Quiet(); });

        yield return new DelegateTool(new("ui.mode", "mudar o tamanho da janela", Risk.Reversible)
        { Parameters = [new("mode", "modo") { Required = true, Allowed = ["full", "compact", "hidden"] }] },
            c =>
            {
                var mode = c.Text("mode")!;
                shell.SetMode(mode);
                if (mode != "hidden") display.Send(new ModeMessage(mode));
                return Quiet() with { EndsConversation = mode == "hidden" };
            });

        yield return new DelegateTool(new("ui.captions", "ligar ou desligar as legendas", Risk.Reversible)
        { Parameters = [new("on", "ligadas", ParameterKind.Flag) { Required = true }] },
            c => { display.Send(new CaptionsMessage(c.Flag("on"))); return new(true, c.Flag("on") ? c.Say("Legendas ligadas.", "Captions on.") : c.Say("Legendas desligadas.", "Captions off.")); });

        yield return new DelegateTool(new("clock.now", "dizer a hora e a data", Risk.ReadOnly), c =>
        {
            var now = clock.GetLocalNow(); var culture = Lang.Culture(c.Language);
            var date = now.ToString(c.Say("dddd, d 'de' MMMM", "dddd, MMMM d"), culture);
            return new(true, c.Say($"{(now.Hour == 1 ? "É" : "São")} {Spoken(now)}. Hoje é {date}.", $"It's {now.ToString("h:mm tt", culture)}. Today is {date}."))
            { Panel = new("clock", c.Say("Agora", "Now"), [new NumberBlock(now.ToString(c.Say("HH:mm", "h:mm tt"), culture), date)]) };
        });

        yield return new DelegateTool(new("vocabulary.learn", "aprender uma expressão", Risk.Reversible)
        { Parameters = [new("phrase", "expressão") { Required = true, MaxLength = 80 }, new("meaning", "significado") { Required = true }] },
            c =>
            {
                string phrase = c.Text("phrase")!, meaning = c.Text("meaning")!;
                if (interpreter.Interpret(meaning, c.Language) is not { } target || target.Tool.StartsWith("vocabulary.", StringComparison.Ordinal))
                    return new(false, c.Say($"Entendi a expressão, mas ainda não sei fazer: {meaning}.", $"I got the phrase, but I can't do this yet: {meaning}."));
                vocabulary.Learn(phrase, meaning);
                return new(true, c.Say($"Aprendido. Quando você disser {phrase}, eu entendo {meaning}.", $"Learned. When you say {phrase}, I'll understand {meaning}."));
            });

        yield return new DelegateTool(new("vocabulary.forget", "esquecer uma expressão", Risk.Reversible)
        { Parameters = [new("phrase", "expressão") { Required = true, MaxLength = 80 }] },
            c => vocabulary.Forget(c.Text("phrase")!) ? new(true, c.Say("Esquecido.", "Forgotten.")) : new(false, c.Say("Essa expressão eu não tinha aprendido.", "I hadn't learned that phrase.")));

        yield return new DelegateTool(new("aura.help", "dizer o que sabe fazer", Risk.ReadOnly), c =>
            new(true, c.Say("Hoje eu cuido do seu computador: temperatura, processos, erros, discos e diagnóstico. Também digo as horas, mudo a tela e aprendo expressões suas.",
                            "Right now I look after your computer: temperature, processes, errors, disks and diagnosis. I also tell the time, change the screen and learn your phrases."))
            {
                Panel = new("help", c.Say("Você pode pedir", "You can ask"), [new RowsBlock(c.Language == Lang.English
                    ? [new("“How is my computer?”"), new("“Run a full diagnosis”"), new("“What's the temperature?”"), new("“Which processes use the most memory?”"), new("“Any Windows errors?”"), new("“Clear the screen”")]
                    : [new("“Como está o computador?”"), new("“Faça um diagnóstico completo”"), new("“Como está a temperatura?”"), new("“Quais processos pesam mais?”"), new("“Houve algum erro no Windows?”"), new("“Limpa a tela”")])])
            });
    }

    // Lida em voz alta: "15 horas e 7 minutos" soa melhor que "15:07".
    private static string Spoken(DateTimeOffset t) =>
        (t.Hour == 1 ? "uma hora" : $"{t.Hour} horas") + (t.Minute == 0 ? "" : $" e {t.Minute} minuto{(t.Minute == 1 ? "" : "s")}");
}
