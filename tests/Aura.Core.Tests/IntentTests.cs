using Aura.Core.Tools;
using Aura.Core.Intents;
using Aura.Core.Storage;

namespace Aura.Core.Tests;

public class IntentTests
{
    private sealed class Words : IVocabulary
    {
        public Dictionary<string, string> Map { get; } = [];
        public IReadOnlyDictionary<string, string> All => Map;
        public void Learn(string phrase, string meaning) => Map[phrase] = meaning;
        public bool Forget(string phrase) => Map.Remove(phrase);
    }

    [Theory]
    // Frases da especificação
    [InlineData("AURA, faça um diagnóstico completo do computador.", "system.diagnose")]
    [InlineData("AURA, por que meu PC está travando?", "system.diagnose")]
    [InlineData("AURA, houve algum erro no Windows?", "system.incidents")]
    [InlineData("AURA, como está minha temperatura?", "system.temperature")]
    [InlineData("AURA, quais processos estão consumindo mais memória?", "system.processes")]
    [InlineData("AURA, verifique a saúde dos meus SSDs.", "system.disks")]
    // Variações do dia a dia
    [InlineData("como tá o computador", "system.overview")]
    [InlineData("quanto de memória eu tô usando", "system.overview")]
    [InlineData("uso da CPU", "system.overview")]
    [InlineData("meu pc tá esquentando?", "system.temperature")]
    [InlineData("quanto espaço livre eu tenho?", "system.disks")]
    [InlineData("Que horas são?", "clock.now")]
    [InlineData("limpa a tela, por favor", "ui.clear")]
    [InlineData("liga o modo rápido", "brain.mode")]
    [InlineData("se desativa", "aura.off")]
    [InlineData("desliga por completo", "aura.off")]
    [InlineData("fecha a Aura por completo", "aura.off")]
    [InlineData("fica em segundo plano", "ui.mode")]
    [InlineData("modo turbo", "brain.mode")]
    [InlineData("volta pro modo leve", "brain.mode")]
    [InlineData("desliga o modo rápido", "brain.mode")]
    [InlineData("deixa só o núcleo", "ui.clear")]
    [InlineData("deixa só o rosto", "ui.clear")]
    [InlineData("fecha tudo", "ui.clear")]
    [InlineData("Ora, limpe a tela.", "ui.clear")]
    // Como o reconhecedor às vezes escreve
    [InlineData("Aura? como esse computador?", "system.overview")]
    [InlineData("Oura, como está o computador?", "system.overview")]
    [InlineData("modo compacto", "ui.mode")]
    [InlineData("resumo do dia", "day.brief")]
    [InlineData("notícias do dia", "news.today")]
    [InlineData("como está o computador", "system.overview")]
    [InlineData("o que você sabe fazer?", "aura.help")]
    [InlineData("cancela", "session.end")]
    [InlineData("Cancela isso.", "session.end")]
    [InlineData("obrigado, Aura", "session.end")]
    // Inglês
    [InlineData("Aura, how is my computer?", "system.overview")]
    [InlineData("Why is my PC so slow?", "system.diagnose")]
    [InlineData("what's the temperature?", "system.temperature")]
    [InlineData("Which processes are using the most memory?", "system.processes")]
    [InlineData("any Windows errors?", "system.incidents")]
    [InlineData("clear the screen please", "ui.clear")]
    [InlineData("What time is it?", "clock.now")]
    [InlineData("never mind", "session.end")]
    public void Understands(string said, string tool) => Assert.Equal(tool, new IntentRouter().Interpret(said, "pt")?.Tool);

    [Theory]
    [InlineData("me conta uma piada")]
    [InlineData("formata o meu HD agora")]
    [InlineData("apaga todos os arquivos do disco")]
    [InlineData("remove os processos do Windows")]
    [InlineData("compra cem ações da Petrobras")]
    [InlineData("")]
    [InlineData("Aura.")]
    public void DoesNotActOnWhatItCannotDo(string said)
    {
        var call = new IntentRouter().Interpret(said, "pt");
        // Pode no máximo virar uma consulta; jamais algo que altere o computador.
        Assert.True(call is null || call.Tool.StartsWith("system.", StringComparison.Ordinal), call?.Tool);
    }

    [Theory]
    [InlineData("tira o painel de temperatura", "temperature")]
    [InlineData("fecha os processos", "processes")]
    [InlineData("remove o diagnóstico", "diagnosis")]
    [InlineData("close the disks panel", "disks")]
    public void RemovesTheNamedPanel(string said, string id)
    {
        var call = new IntentRouter().Interpret(said, "pt")!;
        Assert.Equal("ui.remove", call.Tool); Assert.Equal(id, call.Arguments["panel"]);
    }

    [Fact]
    public void LearnsANewExpression()
    {
        var words = new Words(); var router = new IntentRouter(words);
        Assert.Null(router.Interpret("raio x", "pt"));
        var learn = router.Interpret("Aura, quando eu disser raio-x, faça um diagnóstico completo", "pt")!;
        Assert.Equal("vocabulary.learn", learn.Tool);
        words.Learn((string)learn.Arguments["phrase"], (string)learn.Arguments["meaning"]);
        Assert.Equal("system.diagnose", router.Interpret("Aura, raio-X!", "pt")?.Tool);
    }

    [Theory]
    [InlineData("Sim.", true)] [InlineData("confirmo", true)] [InlineData("pode sim", true)] [InlineData("Yes, go ahead", true)]
    [InlineData("não", false)] [InlineData("sim, não, espera", false)] [InlineData("pode não", false)] [InlineData("cancela", false)] [InlineData("no", false)]
    [InlineData("talvez", null)] [InlineData("qual era mesmo?", null)] [InlineData("eu acho que sim", null)]
    public void ConfirmationMustBeClear(string said, bool? expected) => Assert.Equal(expected, IntentRouter.YesOrNo(said));

    [Theory, InlineData("ativa o modo rápido", "fast"), InlineData("modo leve", "light"), InlineData("sai do modo turbo", "auto"), InlineData("volta pro modo automático", "auto"), InlineData("switch to fast mode", "fast")]
    public void BrainModeFollowsWhatWasSaid(string said, string mode) => Assert.Equal(mode, new IntentRouter().Interpret(said, "pt")!.Arguments["mode"]);

    [Theory]
    [InlineData("o projeto está lento, o que eu faço")] [InlineData("tive um problema com o cliente hoje")] [InlineData("o time cometeu muitos erros nessa sprint, como eu melhoro")] [InlineData("qual a temperatura ideal para assar um bolo")]
    [InlineData("como está o desempenho do meu time no sistema novo")] [InlineData("quanto espaço tenho livre na agenda")] [InlineData("explica o que é um processo seletivo")] [InlineData("minha memória está ruim, o que eu posso comer")] [InlineData("abre uma exceção para esse cliente")]
    [InlineData("fecha o contrato ou espero mais um pouco")] [InlineData("o que é um disco rígido")] [InlineData("procura um jeito de dizer não ao cliente")] [InlineData("onde fica a responsabilidade do scrum master")] [InlineData("como chegar a um acordo com o time")]
    [InlineData("volta a falar daquele assunto")] [InlineData("abre o jogo comigo")] [InlineData("otimiza o processo de vendas")] [InlineData("minimiza os riscos do projeto")] [InlineData("vai esquentar a discussão amanhã")] [InlineData("instala uma cultura ágil na empresa como")]
    // Quem é "ele" está na conversa.
    [InlineData("então fecha ele")] [InlineData("fecha ele")] [InlineData("desinstala esse programa")] [InlineData("abre aquele")]
    // Quer o motivo ou uma opinião: o cérebro olha os números e conclui.
    [InlineData("AURA, por que meu PC está travando?")] [InlineData("Why is my PC so slow?")] [InlineData("será que meu disco está bom")]
    public void FreePhrasesAreLeftToTheBrain(string said) => Assert.DoesNotContain(new IntentRouter().InterpretAll(said, "pt"), c => c.Sure);

    [Theory]
    [InlineData("meu PC está travando")] [InlineData("quem está usando a memória")] [InlineData("mostra os erros do computador")] [InlineData("abre o Chrome e abaixa o volume para 30")] [InlineData("abre o Visual Studio Code")] [InlineData("fecha o Word")]
    [InlineData("quanto espaço livre eu tenho no disco")] [InlineData("limpa a tela")] [InlineData("fica em segundo plano")] [InlineData("onde fica o Cristo Redentor")] [InlineData("como chegar em Campinas")] [InlineData("procura a planilha de custos de ontem")] [InlineData("a temperatura do processador está boa?")]
    public void ObviousRequestsStayInstant(string said) => Assert.All(Assert.IsAssignableFrom<IReadOnlyCollection<ToolCall>>(new IntentRouter().InterpretAll(said, "pt")) is { Count: > 0 } calls ? calls : throw new InvalidOperationException("não entendeu"), c => Assert.True(c.Sure, c.Tool));

    [Theory]
    [InlineData("sai da tela cheia", "window")][InlineData("sair do modo tela cheia", "window")][InlineData("modo janela", "window")][InlineData("vira janela", "window")][InlineData("diminui a tela", "window")][InlineData("deixa a tela menor", "window")]
    [InlineData("vira pop-up", "compact")][InlineData("modo pop up", "compact")][InlineData("fica como um popup", "compact")][InlineData("fica pequena", "compact")]
    [InlineData("tela cheia", "full")][InlineData("aparece", "show")][InlineData("fica em segundo plano", "hidden")]
    public void ChangesTheWindowByVoice(string phrase, string mode) { var call = new IntentRouter().Interpret(phrase, "pt"); Assert.Equal("ui.mode", call?.Tool); Assert.Equal(mode, call!.Arguments["mode"]?.ToString()); }
}
