using System.Text.RegularExpressions;
using Aura.Core.Assistant;
using Aura.Core.Display;
using Aura.Core.Tools;

namespace Aura.Core.Learning;

/// <param name="About">O tema ou a situação, como "entrevista para gerente de projetos". Vazio: conversa livre.</param>
/// <param name="Level">basic, intermediate ou advanced. Vazio: ela descobre pelo jeito da pessoa falar.</param>
public sealed record Lesson(string About, string Level);
public sealed record Exchange(string Said, string Reply);
/// <summary>Um erro que vale corrigir: o trecho dito, o jeito certo e o porquê, em português.</summary>
public sealed record Slip(string Said, string Better, string Why);
public sealed record Coaching(string Reply, Slip? Slip);

/// <summary>Conduz a conversa. Nulo: o cérebro não está instalado ou não respondeu.</summary>
public interface ICoach { Task<Coaching?> CoachAsync(Lesson lesson, IReadOnlyList<Exchange> before, Utterance? heard, CancellationToken cancellation); }

/// <summary>Enquanto existe, a conversa é em inglês e nada do que é dito vira ação no computador.</summary>
public interface IPractice
{
    /// <summary>A próxima fala dela, em inglês. Sem <paramref name="heard"/>, ela abre a conversa.</summary>
    Task<ToolResult> AnswerAsync(Utterance? heard, CancellationToken cancellation);
    ToolResult Finish(string language);
}

/// <summary>
/// Treino de inglês falado: ela pergunta, a pessoa responde, e ela corrige um erro por vez sem parar a conversa.
/// O que foi dito fica só na memória, até o fim do treino; para guardar a revisão, a pessoa pede.
/// </summary>
public sealed partial class PracticeTools(ICoach coach, Func<bool> ready)
{
    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("english.practice", "começar um treino falado de inglês: você conversa em inglês com a pessoa e corrige os erros dela", Risk.Reversible)
        {
            Parameters = [new("about", "tema ou situação, como entrevista de emprego, reunião ou viagem") { MaxLength = 100 }, new("level", "nível, só se a pessoa disse") { Allowed = ["basic", "intermediate", "advanced"] }],
        }, c => !ready() ? new(false, c.Say("Para treinar inglês com você, eu preciso do meu cérebro local. Diga: baixa o cérebro.", "To practice with you, I need my local brain. Say: download the brain."))
            : new(true, c.Say("Vamos lá. Eu falo em inglês e corrijo uma coisa por vez. Se travar, fale em português que eu ajudo. Para parar, diga: encerra o treino.", "Let's go. I'll correct one thing at a time. To finish, say: stop the practice.")) { Practice = new Practice(coach, new(c.Text("about")?.Trim() ?? "", c.Text("level") ?? "")) });
        yield return new DelegateTool(new("english.stop", "encerrar o treino de inglês", Risk.ReadOnly), c => new(false, c.Say("Não há nenhum treino em andamento.", "There is no practice going on.")));
    }

    /// <summary>"Encerra o treino", "stop the practice", "chega por hoje". Falar de parar no meio de uma resposta não encerra.</summary>
    public static bool Ends(string said) => End().IsMatch(said);
    [GeneratedRegex(@"^\W*(?:(?:aura|ok|okay|então|pode|vamos|please|let'?s|we can|you can)\W+)*(?:(?:encerr|termin|finaliz|par|acab|cancel|stop|end|finish|quit)\w*\W+(?:(?:com|o|a|de|the|this|our|esse|essa|english|inglês|treinar)\W+)*(?:treino|treinar|prática|praticar|aula|conversa|inglês|english|practice|practicing|lesson|class|conversation|training)(?:\W+(?:de|do|em|in)\W+(?:inglês|english))?|chega(?:\W+(?:por hoje|de inglês|de treino))?|(?:that'?s (?:all|enough|it))(?:\W+for (?:today|now))?|stop|parar|para)(?:\W+(?:por hoje|agora|for today|now|please|por favor))*\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex End();

    internal sealed class Practice(ICoach coach, Lesson lesson) : IPractice
    {
        private const int Keeps = 6, Most = 10; private readonly List<Exchange> _talk = []; private readonly List<Slip> _slips = []; private int _answers;

        public async Task<ToolResult> AnswerAsync(Utterance? heard, CancellationToken cancellation)
        {
            if (await coach.CoachAsync(lesson, [.. _talk.TakeLast(Keeps)], heard, cancellation) is not { } turn) return new(false, "Sorry, I got stuck. Could you say that again?") { Panel = Board(null) };
            _talk.Add(new(heard?.Text ?? "", turn.Reply)); if (heard is not null) _answers++;
            if (turn.Slip is not { } slip) return new(true, turn.Reply) { Panel = Board(null) };
            if (_slips.All(s => !s.Better.Equals(slip.Better, StringComparison.OrdinalIgnoreCase))) _slips.Add(slip);
            return new(true, $"You can say: {slip.Better.TrimEnd('.', '!', '?', ' ')}. {turn.Reply}") { Panel = Board(slip) };
        }

        private Panel Board(Slip? now) => new("english", lesson.About.Length > 0 ? "Treino de inglês: " + lesson.About : "Treino de inglês",
            [new RowsBlock([.. now is null ? [] : new[] { new Row(now.Better, "melhor assim", now.Why) }, .. _talk.TakeLast(1).Select(t => new Row(t.Reply, "ela disse"))]), new TextBlock("Para terminar: “encerra o treino”.")]) { Source = "Nada disto é guardado" };

        public ToolResult Finish(string language)
        {
            string Say(string pt, string en) => Lang.Pick(language, pt, en);
            if (_answers == 0) return new(true, Say("Treino encerrado.", "Practice ended."));
            var rows = _slips.TakeLast(Most).Select(s => new Row(s.Better, "em vez de: " + s.Said, s.Why)).ToArray();
            var speech = Say($"Treino encerrado, com {_answers} {(_answers == 1 ? "resposta sua" : "respostas suas")}. ", $"Practice ended, with {_answers} of your answers. ")
                + (rows.Length == 0 ? Say("Não achei erro que valesse corrigir.", "I found nothing worth correcting.") : rows.Length == 1 ? Say("Deixei na tela o ponto para revisar.", "The one thing to review is on screen.") : Say($"Deixei na tela {rows.Length} pontos para revisar.", $"{rows.Length} things to review are on screen."));
            return new(true, speech) { Panel = rows.Length == 0 ? null : new("english", Say("Inglês: o que revisar", "English: what to review"), [new RowsBlock(rows)]) { Source = Say("Só o que foi dito neste treino", "Only from this practice") }, Recall = speech + string.Concat(_slips.Select(s => $"\n- {s.Better} (em vez de: {s.Said}): {s.Why}")) };
        }
    }
}
