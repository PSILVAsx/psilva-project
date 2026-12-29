using Aura.Core.Assistant;
using Aura.Core.Learning;

namespace Aura.Brain.Tests;

public class CoachTests
{
    private static string Turn(string said, string better) => $$"""{"said":"{{said}}","better":"{{better}}","why":"motivo","reply":"Nice. What next?"}""";

    [Theory]
    [InlineData("I have 30 years.", "I have 30 years", "I am 30 years old", true)] [InlineData("I'm working here since 2020", "I'm working here since", "I've worked here since", true)]
    [InlineData("I am staying near the lake", "I am staying", "I'm staying near the lake.", false)] [InlineData("I can't come", "I can't come", "I cannot come", false)] [InlineData("I'm agree with you", "I'm agree", "I agree with you", true)]
    [InlineData("I am 30 years old", "I have 30 years", "I am 30 years old", false)] [InlineData("i am fine", "i am fine", "I am fine.", false)] [InlineData("I am fine", "", "", false)]
    public void OnlyCorrectsWhatWasSaid(string heard, string said, string better, bool want) { var c = Coach.Read(Turn(said, better), new(heard, "en"))!; Assert.Equal("Nice. What next?", c.Reply); Assert.Equal(want, c.Slip is not null); }

    [Fact] public void PortugueseIsAskingForHelp() => Assert.Null(Coach.Read(Turn("como se diz", "how do you say"), new("como se diz prazo", "pt"))!.Slip);
    [Theory] [InlineData("quebrado")] [InlineData("""{"said":"","better":"","why":"","reply":""}""")] [InlineData("""{"reply":"oi"}""")]
    public void ABrokenTurnIsNoTurn(string text) => Assert.Null(Coach.Read(text, new("hi", "en")));

    private sealed class Model : ILanguageModel { public ChatRequest? Seen; public Task<string> CompleteAsync(ChatRequest r, Action<string>? p, CancellationToken c) { Seen = r; return Task.FromResult(Turn("", "")); } }
    [Fact]
    public async Task KeepsTheSituationThroughTheTalk()
    {
        var m = new Model(); var coach = new Coach(m); await coach.CoachAsync(new("job interview", "basic"), [], null, default);
        Assert.Contains("job interview", m.Seen!.Messages[^1].Content); Assert.Contains("Level: basic", m.Seen.Messages[^1].Content); Assert.True(m.Seen.Aside); Assert.Contains("reply", Grammar.From(m.Seen.Schema));
        await coach.CoachAsync(new("job interview", ""), [new("", "Hi! Tell me about you.")], new("como digo prazo", "pt"), default);
        Assert.Contains("job interview", m.Seen.Messages[1].Content); Assert.Equal("[In Portuguese] como digo prazo", m.Seen.Messages[^1].Content);
    }
}
