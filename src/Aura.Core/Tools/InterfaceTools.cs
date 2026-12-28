using Aura.Core.Assistant;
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
    public static IEnumerable<ITool> Create(IDisplay display, IShell shell, IVocabulary vocabulary, IIntentInterpreter interpreter, IVoiceChoice voices, TimeProvider clock, Func<string, string?>? leaving = null, Func<bool>? thinks = null)
    {
        static ToolResult Quiet() => new(true, "");

        yield return new DelegateTool(new("session.end", "encerrar a conversa", Risk.ReadOnly), _ => Quiet() with { EndsConversation = true });

        yield return new DelegateTool(new("session.repeat", "repetir a última resposta", Risk.ReadOnly), _ => Quiet() with { Repeats = true });
        yield return new DelegateTool(new("mic.off", "desligar o microfone", Risk.Reversible), c =>
        { shell.MuteMicrophone(); return new(true, c.Say("Microfone desligado. Para eu voltar a ouvir, clique no botão do microfone.", "Microphone off. To let me hear again, click the microphone button.")) { EndsConversation = true }; });

        // Pergunta antes: depois disso ela não ouve mais o nome, e um engano da escuta não pode deixar a pessoa sem ela.
        yield return new ConfirmedTool(new("aura.off", "fechar a Aura por completo", Risk.Sensitive), (c, _) => Task.FromResult(Prepared.Ask(new(
            (leaving?.Invoke(c.Language) is { } warning ? warning + " " : "") + c.Say("Fecho por completo? Não vou mais ouvir meu nome. Para me chamar de volta, aperte Control, Alt e A.", "Shut down completely? I won't hear my name anymore. To bring me back, press Control, Alt and A."),
            _ => { shell.TurnOff(); return Task.FromResult(new ToolResult(true, c.Say("Até logo.", "See you soon.")) { EndsConversation = true }); }))));

        yield return new DelegateTool(new("ui.clear", "limpar os painéis da própria Aura", Risk.Reversible), _ => { display.Send(new ClearMessage()); return Quiet(); });

        yield return new DelegateTool(new("ui.remove", "tirar um painel da tela", Risk.Reversible)
        { Parameters = [new("panel", "identificador do painel") { Required = true }] },
            c => { display.Send(new RemovePanelMessage(c.Text("panel")!)); return Quiet(); });

        yield return new DelegateTool(new("ui.mode", "mudar o tamanho da janela", Risk.Reversible)
        { Parameters = [new("mode", "modo") { Required = true, Allowed = ["full", "window", "compact", "hidden", "show"] }] },
            c =>
            {
                var mode = c.Text("mode")!;
                shell.SetMode(mode);
                return Quiet() with { EndsConversation = mode == "hidden" };
            });

        yield return new DelegateTool(new("ui.captions", "ligar ou desligar as legendas", Risk.Reversible)
        { Parameters = [new("on", "ligadas", ParameterKind.Flag) { Required = true }] },
            c => { display.Send(new CaptionsMessage(c.Flag("on"))); return new(true, c.Flag("on") ? c.Say("Legendas ligadas.", "Captions on.") : c.Say("Legendas desligadas.", "Captions off.")); });

        yield return new DelegateTool(new("voice.choose", "trocar a voz da AURA", Risk.Reversible)
        { Parameters = [new("item", "número da voz; sem número, a seguinte", ParameterKind.Number) { Min = 0, Max = 20 }] }, c =>
        {
            var next = (voices.Current + 1) % voices.Count; while (!voices.Available(next)) next = (next + 1) % voices.Count;
            var item = (int)(c.Number("item") ?? next);
            if (item >= voices.Count) return new(false, c.Say($"Tenho as vozes de um a {voices.Count - 1}, e a original.", $"I have voices one to {voices.Count - 1}, and the original."));
            var name = voices.NameOf(item, c.Language);
            if (!voices.Available(item)) return new(false, c.Say($"A voz {name} ainda não foi ativada. Clique com o botão direito no meu ícone, ao lado do relógio, e escolha voz {name}.", $"The {name} voice isn't activated yet. Right-click my icon, next to the clock, and choose it."));
            voices.Choose(item);
            return new(true, item == 0 ? c.Say("Voltei para a voz original.", "Back to the original voice.") : c.Say($"Esta é a voz {item}, {name}. Se preferir outra, é só pedir.", $"This is voice {item}, {name}. If you prefer another, just ask."));
        });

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
                // Com o cérebro, o significado não precisa ser um comando conhecido: ele recebe a lição e interpreta.
                var target = interpreter.Interpret(meaning, c.Language); if (target is null ? thinks?.Invoke() != true : target.Tool.StartsWith("vocabulary.", StringComparison.Ordinal))
                    return new(false, c.Say($"Entendi a expressão, mas ainda não sei fazer: {meaning}.", $"I got the phrase, but I can't do this yet: {meaning}."));
                vocabulary.Learn(phrase, meaning);
                return new(true, c.Say($"Aprendido. Quando você disser {phrase}, eu entendo {meaning}.", $"Learned. When you say {phrase}, I'll understand {meaning}."));
            });

        yield return new DelegateTool(new("vocabulary.forget", "esquecer uma expressão", Risk.Reversible)
        { Parameters = [new("phrase", "expressão") { Required = true, MaxLength = 80 }] },
            c => vocabulary.Forget(c.Text("phrase")!) ? new(true, c.Say("Esquecido.", "Forgotten.")) : new(false, c.Say("Essa expressão eu não tinha aprendido.", "I hadn't learned that phrase.")));

        yield return new DelegateTool(new("aura.help", "dizer o que sabe fazer", Risk.ReadOnly), c =>
            new(true, c.Say("Eu cuido do seu computador, abro programas, controlo o som, a música e as janelas, procuro seus arquivos, mostro lugares no mapa, desenho diagramas, aviso você na hora marcada, faço a ata das suas reuniões, leio as notícias, resumo o seu dia, cuido do seu Trello e Jira, limpo o computador, instalo programas perguntando antes e lembro do que você mandar guardar.",
                            "I look after your computer, open programs, control sound, music and windows, find your files, show places on the map, draw diagrams, remind you on time, take minutes of your meetings, read the news, sum up your day, handle your Trello and Jira, clean up the PC, install programs after asking, and remember what you tell me to."))
            {
                Panel = new("help", c.Say("Você pode pedir", "You can ask"), [new RowsBlock(c.Language == Lang.English
                    ? [new("“How is my computer?”"), new("“Open Spotify”"), new("“Volume at forty”"), new("“Draw the flow of...”"), new("“Show the map”"), new("“Find my latest photos”"), new("“Install VLC”"), new("“Close Chrome”"), new("“Remind me at three...”"), new("“Start the minutes”"), new("“Focus mode for 25 minutes”"), new("“Remember that...”"), new("“Clear the screen”")]
                    : [new("“Como está o computador?”"), new("“Abre o Spotify”"), new("“Volume em quarenta”"), new("“Desenha o fluxo de...”"), new("“Monta o cronograma de...”"), new("“Olho de Deus”"), new("“Procura as fotos de ontem”"), new("“Instala o VLC”"), new("“Fecha o Chrome”"), new("“Me lembra às três de...”"), new("“Começa a ata”"), new("“Modo foco por 25 minutos”"), new("“Me avisa se a placa passar de 80 graus”"), new("“Lembra que...”"), new("“Cria o projeto...”"), new("“Limpa a tela”")])])
            });
    }

    // Lida em voz alta: "15 horas e 7 minutos" soa melhor que "15:07".
    private static string Spoken(DateTimeOffset t) =>
        (t.Hour == 1 ? "uma hora" : $"{t.Hour} horas") + (t.Minute == 0 ? "" : $" e {t.Minute} minuto{(t.Minute == 1 ? "" : "s")}");
}
