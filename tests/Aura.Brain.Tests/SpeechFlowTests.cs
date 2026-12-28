using Aura.Core;
using Aura.Core.Assistant;

namespace Aura.Brain.Tests;

public class SpeechFlowTests
{
    private const string Whole = """{"tool":"answer","speech":"O \"MVP\" custa R$ 1.000 por mês. Serve para aprender cedo! Vale a pena\u00e9?","title":"MVP","points":[{"label":"a","detail":"b"}]}""";

    [Fact]
    public async Task SentencesComeOutInOrderNoMatterHowTheTextArrives()
    {
        foreach (var step in new[] { 1, 3, 7, Whole.Length })
        {
            var flow = new SpeechFlow(); var parts = new List<string>();
            for (var i = step; i < Whole.Length + step; i += step) { flow.Feed(Whole[..Math.Min(i, Whole.Length)]); if (flow.Started.IsCompleted && parts.Count == 0) parts.Add((await flow.NextAsync(default))!); }
            flow.Finish(null); while (await flow.NextAsync(default) is { } more) parts.Add(more);
            Assert.Equal("""O "MVP" custa R$ 1.000 por mês. Serve para aprender cedo! Vale a penaé?""", string.Join(" ", parts));
            if (step < 10) Assert.Equal("""O "MVP" custa R$ 1.000 por mês.""", parts[0]);
        }
    }

    [Theory, InlineData("""{"tool":"think"}"""), InlineData("""{"tool":"volume.set","percent":4}"""), InlineData("""{"tool":"answer","spee"""), InlineData("""{"tool":"answer","speech":"Ainda sem fim de frase"""), InlineData("lixo")]
    public void NothingIsSpokenBeforeThereIsASentence(string json) { var flow = new SpeechFlow(); flow.Feed(json); Assert.False(flow.Started.IsCompleted); }

    /// <summary>Escreve só o começo e espera, como o modelo no meio da resposta.</summary>
    private sealed class Slow(TaskCompletionSource go) : ILanguageModel
    {
        public bool Stopped;
        public async Task<string> CompleteAsync(ChatRequest r, Action<string>? partial, CancellationToken c)
        {
            partial!(Whole[..70]);
            try { await go.Task.WaitAsync(c); } catch (OperationCanceledException) { Stopped = true; throw; }
            partial(Whole); return Whole;
        }
    }
    private static Utterance Said => new("o que é um MVP", Lang.Portuguese);

    [Fact]
    public async Task TheMindReturnsWithTheFirstSentenceAndThePanelComesLater()
    {
        var go = new TaskCompletionSource(); var mind = new LocalMind(new Slow(go), () => [], TimeProvider.System);
        var flow = (await mind.ThinkAsync(Said, _ => { }, default)).Answer!.Flow!; Assert.StartsWith("O \"MVP\"", await flow.NextAsync(default)); Assert.False(flow.Panel.IsCompleted);
        go.SetResult(); Assert.Equal("MVP", (await flow.Panel)!.Title); Assert.StartsWith("Serve", await flow.NextAsync(default)); Assert.Null(await flow.NextAsync(default));
    }

    [Fact]
    public async Task InterruptingStopsTheModel()
    {
        var model = new Slow(new()); var mind = new LocalMind(model, () => [], TimeProvider.System);
        var flow = (await mind.ThinkAsync(Said, _ => { }, default)).Answer!.Flow!; flow.Cancel(); Assert.Null(await flow.Panel); Assert.True(model.Stopped);
    }

    [Fact]
    public async Task ALongAnswerStopsAtAWholeSentence()
    {
        var whole = string.Join(" ", Enumerable.Repeat("Esta frase tem começo, meio e fim.", 14)); var cut = whole + " Já esta aqui não se transfere para";
        Assert.Equal(whole, SpeechFlow.Whole(cut)); Assert.Equal("Sem ponto no fim", SpeechFlow.Whole("Sem ponto no fim")); Assert.Equal("Só ajuste a saída.", SpeechFlow.Whole("Só ajuste a saída.}"));
        var flow = new SpeechFlow(); flow.Feed("{\"tool\":\"answer\",\"speech\":\"" + whole); flow.Feed("{\"tool\":\"answer\",\"speech\":\"" + cut + "\""); flow.Finish(null);
        Assert.DoesNotContain("transfere", await flow.NextAsync(default));
    }
}
