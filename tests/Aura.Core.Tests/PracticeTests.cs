using Aura.Core.Assistant;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Learning;
using Aura.Core.Tools;

namespace Aura.Core.Tests;

public class PracticeTests
{
    [Theory]
    [InlineData("vamos praticar inglês", "")] [InlineData("quero treinar meu inglês para uma entrevista de emprego", "entrevista de emprego")] [InlineData("me entrevista em inglês para gerente de projetos", "entrevista de emprego para gerente de projetos")] [InlineData("let's practice English about travel", "travel")]
    public void AsksForPractice(string said, string about)
    { var call = new IntentRouter().Interpret(said, "pt")!; Assert.Equal("english.practice", call.Tool); Assert.Equal(about, call.Arguments.GetValueOrDefault("about") as string ?? ""); }

    [Theory] [InlineData("fala inglês?")] [InlineData("como se fala prazo em inglês")] [InlineData("traduz isso para inglês")]
    public void AQuestionIsNotPractice(string said) => Assert.NotEqual("english.practice", new IntentRouter().Interpret(said, "pt") is { Sure: true } c ? c.Tool : "");

    [Theory]
    [InlineData("encerra o treino", true)] [InlineData("Aura, para o treino de inglês.", true)] [InlineData("Stop the practice, please.", true)] [InlineData("That's all for today.", true)] [InlineData("chega por hoje", true)] [InlineData("Let's stop practicing.", true)]
    [InlineData("I want to stop smoking", false)] [InlineData("We had to end the project early", false)] [InlineData("I finished my English class last year", false)] [InlineData("para mim é difícil", false)]
    public void KnowsWhenTheLessonIsOver(string said, bool over) => Assert.Equal(over, PracticeTools.Ends(said));

    private sealed class Coach(params Coaching?[] turns) : ICoach
    {
        private readonly Queue<Coaching?> _turns = new(turns); public List<(string? Said, int Before)> Asked { get; } = [];
        public Task<Coaching?> CoachAsync(Lesson lesson, IReadOnlyList<Exchange> before, Utterance? heard, CancellationToken c) { Asked.Add((heard?.Text, before.Count)); return Task.FromResult(_turns.TryDequeue(out var t) ? t : new("And then?", null)); }
    }
    private sealed class Voice : IVoice { public List<(string Text, string Language)> Said { get; } = []; public Task SpeakAsync(string t, string l, Action<TimeSpan> s, CancellationToken c) { Said.Add((t, l)); return Task.CompletedTask; } public void Play(Cue cue) { } }
    private sealed class Screen : IDisplay { public List<UiMessage> Sent { get; } = []; public void Send(UiMessage m) => Sent.Add(m); }
    private sealed class Room(params string?[] lines) : IEars
    {
        private readonly Queue<string?> _lines = new(lines); public string Language = "pt"; public List<string> Heard { get; } = [];
        public async Task<bool> WaitForWakeWordAsync(CancellationToken c) { await Task.Delay(-1, c); return true; }
        public void Expect(string language) => Language = language;
        public Task<Utterance?> ListenAsync(TimeSpan s, CancellationToken c) { Heard.Add(Language); return Task.FromResult(_lines.TryDequeue(out var t) && t is not null ? new Utterance(t, Language) : null); }
    }
    private static readonly SessionOptions Fast = new() { FirstSilence = TimeSpan.FromMilliseconds(20), FollowUpSilence = TimeSpan.FromMilliseconds(20), PracticeSilence = TimeSpan.FromMilliseconds(5) };

    private static async Task<(Voice, Screen, Room)> Teach(ICoach coach, bool ready, params string?[] lines)
    {
        var voice = new Voice(); var screen = new Screen(); var room = new Room(lines);
        // Durante o treino, "mute the computer" é conversa, e não um comando.
        var trap = new DelegateTool(new("volume.mute", "mudo", Risk.Reversible) { Parameters = [new("on", "x", ParameterKind.Flag)] }, _ => throw new InvalidOperationException("o treino virou comando"));
        await new AuraSession(room, voice, screen, new IntentRouter(), new ToolExecutor([trap, .. new PracticeTools(coach, () => ready).Create()], new PermissionPolicy(), new MemoryAudit()), Fast).ConverseAsync(true, default);
        return (voice, screen, room);
    }

    [Fact]
    public async Task TeachesOneThingAtATimeAndReviewsAtTheEnd()
    {
        var coach = new Coach(new("Hi! What do you do?", null), new("Great! What do you like about it?", new("I work here since", "I have worked here since 2020", "Começou no passado e continua: present perfect.")), new("I see. Why?", null));
        var (voice, screen, room) = await Teach(coach, true, "vamos praticar inglês", "I work here since 2020", "mute the volume", "encerra o treino");
        Assert.Equal([(null, 0), ("I work here since 2020", 1), ("mute the volume", 2)], coach.Asked);
        Assert.Contains(("Hi! What do you do?", "en"), voice.Said); Assert.Contains(("You can say: I have worked here since 2020. Great! What do you like about it?", "en"), voice.Said);
        Assert.Equal(("Treino encerrado, com 2 respostas suas. Deixei na tela o ponto para revisar.", "pt"), voice.Said[^1]);
        var last = screen.Sent.OfType<PanelMessage>().Last().Panel; Assert.Equal("Inglês: o que revisar", last.Title); Assert.Contains("present perfect", Assert.Single(last.Rows()).Detail);
        Assert.Equal(["pt", "en", "en", "en", "pt"], room.Heard);
    }

    [Fact] public async Task SilenceEndsTheLesson() { var (voice, _, room) = await Teach(new Coach(), true, "vamos praticar inglês"); Assert.Equal("Treino encerrado.", voice.Said[^1].Text); Assert.Single(voice.Said, s => s.Text.StartsWith("Take your time", StringComparison.Ordinal)); Assert.Equal("pt", room.Language); }
    [Fact] public async Task WithoutABrainItSaysSo() { var (voice, _, _) = await Teach(new Coach(), false, "vamos praticar inglês"); Assert.Contains("baixa o cérebro", Assert.Single(voice.Said).Text); }
    [Fact] public async Task AStumbleDoesNotEndTheLesson() { var (voice, _, _) = await Teach(new Coach(new("Hi!", null), null, new("Good.", null)), true, "vamos praticar inglês", "I am fine", "I am fine", "stop the practice"); Assert.Contains(voice.Said, s => s.Text.StartsWith("Sorry, I got stuck", StringComparison.Ordinal)); Assert.Contains(voice.Said, s => s.Text == "Good."); }
}
